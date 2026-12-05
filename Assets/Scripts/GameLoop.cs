using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RunState { Ready, Running, Paused, Won, Lost }

public enum BuildingKind { Production, Mine, Tower, Wall, Gate }

// A unit a production building sends out, for free, every `trainTime` seconds.
[Serializable]
public class UnitDef
{
    public string name;       // "Weißer Hase"
    public string blurb;      // one line for the tooltip
    public int gold = 50;
    public int wood;
    public float trainTime = 12f;
    public Color iconColor = Palette.Gold;
    public Sprite icon;
    public Unit template;
}

// A building the player puts on the chessboard.
[Serializable]
public class BuildingDef
{
    public string name;       // "Hasenbau"
    public string blurb;
    public int gold = 100;
    public int wood;
    public float buildTime = 20f;
    public BuildingKind kind;
    public float radius = 2.8f;
    public Color iconColor = Palette.Gold;
    public Sprite icon;
    public Building template;
    [Tooltip("Index into GameLoop.units; -1 = trains nothing.")]
    public int trains = -1;
    [Tooltip("Footprint in chessboard cells (n x n).")]
    public int cells = 2;
}

// Which side this player is on. The English (Team.Ally) always hold the left
// castle, in blue, the French (Team.Enemy) the right one, in red; who is who
// is drawn by lot at the start (online by the server, against the bot here).
public static class Side
{
    public static Team Me = Team.Ally;
    public static Team Foe => GameLoop.Opponent(Me);
    public static string Name(Team t) => t == Team.Ally ? "Engländer" : "Franzosen";
}

// The one owner of run state and of both teams' stock of gold and wood.
// Goal: destroy the enemy Haupthaus. Shell, audio, AI and save hang off its events.
public class GameLoop : MonoBehaviour
{
    public static GameLoop Instance { get; private set; }

    [Header("Economy")]
    public int startGold = 400;
    public int startWood = 0;
    [Tooltip("Units of one side on the field at once (they fill its Sammelplatz); production waits while it is full.")]
    public int maxUnitsPerTeam = 20;
    [Tooltip("Seconds between pay-outs.")]
    public float incomeInterval = 2f;
    [Tooltip("Gold the Haupthaus brings in per pay-out.")]
    public int castleIncome = 4;
    [Tooltip("Gold each finished Goldmine brings per pay-out; on a gold vein twice as much, until it runs dry.")]
    public int mineIncome = 10;

    [Header("Map")]
    [Tooltip("Half size of the buildable meadow (x, z).")]
    public Vector2 mapHalf = new Vector2(73.5f, 32.5f);

    [Header("Content")]
    public UnitDef[] units;         // sent out by the production buildings
    public BuildingDef[] buildings; // what can be built

    [Header("Scene references")]
    public Castle playerCastle;     // the Haupthaus of each side
    public Castle enemyCastle;

    public RunState State { get; private set; } = RunState.Ready;
    public float RunTime { get; private set; }
    public int Kills { get; private set; }
    public int BuildingsBuilt { get; private set; }

    public event Action<RunState> StateChanged;

    readonly int[] gold = new int[2];
    readonly int[] wood = new int[2];
    RunState stateBeforePause;
    float incomeTimer;

    void Awake()
    {
        Instance = this;
        if (!GetComponent<Army>()) gameObject.AddComponent<Army>(); // the two armies' orders
        Time.timeScale = 1f; // a restart from pause must not inherit timeScale 0
        for (int i = 0; i < 2; i++) { gold[i] = startGold; wood[i] = startWood; }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        playerCastle.Health.Died += _ => { if (Side.Me == Team.Ally) Lose(); else Win(); };
        enemyCastle.Health.Died += _ => { if (Side.Me == Team.Enemy) Lose(); else Win(); };
        StateChanged?.Invoke(State);
    }

    void Update()
    {
        if (State != RunState.Running) return;
        RunTime += Time.deltaTime;
        if (NetClient.Puppet) return; // the host pays out and sends us our gold
        incomeTimer += Time.deltaTime;
        if (incomeTimer < incomeInterval) return;
        incomeTimer -= incomeInterval;
        PayOut(Team.Ally);
        PayOut(Team.Enemy);
    }

    // The Haupthaus brings a little, every finished Goldmine more (twice on a vein).
    void PayOut(Team t)
    {
        var castle = CastleOf(t);
        if (castle == null || castle.Health.IsDead) return;
        int sum = castleIncome;
        foreach (var mine in Building.All)
        {
            if (!mine.IsMine || mine.Team != t || !mine.Ready || mine.Health.IsDead) continue;
            int got = mine.Deposit && !mine.Deposit.Empty ? mine.Deposit.Take(mineIncome * 2) : mineIncome;
            sum += got;
            if (got > 0 && t == Side.Me) Hud.Instance?.FloatText(mine.transform.position + Vector3.up * 2.5f, "+" + got, Palette.Gold);
        }
        gold[(int)t] += sum;
    }

    // Gold per second right now: Haupthaus plus working mines.
    public float Income(Team t)
    {
        int sum = castleIncome;
        foreach (var mine in Building.All)
            if (mine.IsMine && mine.Team == t && mine.Ready && !mine.Health.IsDead)
                sum += mine.Deposit && !mine.Deposit.Empty ? mineIncome * 2 : mineIncome;
        return sum / incomeInterval;
    }

    public Castle CastleOf(Team t) => t == Team.Ally ? playerCastle : enemyCastle;
    public static Team Opponent(Team t) => t == Team.Ally ? Team.Enemy : Team.Ally;

    public int UnitCount(Team t)
    {
        int n = 0;
        foreach (var u in Unit.All) if (u.Team == t && !u.Health.IsDead) n++;
        return n;
    }

    public void OnUnitKilled(Unit u)
    {
        if (u.Team == Side.Foe) Kills++;
    }

    // ---- Economy ----
    public int Gold(Team t) => gold[(int)t];
    public int Wood(Team t) => wood[(int)t];

    public bool CanAfford(Team t, int g, int w) => gold[(int)t] >= g && wood[(int)t] >= w;

    public bool TrySpend(Team t, int g, int w)
    {
        if (!CanAfford(t, g, w)) return false;
        gold[(int)t] -= g;
        wood[(int)t] -= w;
        return true;
    }

    // the stock as the host has it (online, on the guest's side)
    public void SetStock(Team t, int g, int w)
    {
        gold[(int)t] = g;
        wood[(int)t] = w;
    }

    public void Add(Team t, int g, int w)
    {
        gold[(int)t] += g;
        wood[(int)t] += w;
    }

    // Why something can't be paid for, in the HUD's words; null when it can.
    public string Shortfall(Team t, int g, int w)
    {
        if (gold[(int)t] < g) return "Zu wenig Gold";
        if (wood[(int)t] < w) return "Zu wenig Holz";
        return null;
    }

    public void OnBuilt(Team t)
    {
        if (t == Side.Me) BuildingsBuilt++;
    }

    // ---- Transitions ----
    public void StartRun()
    {
        if (State != RunState.Ready) return;
        Set(RunState.Running);
        if (EnemyAI.Instance) EnemyAI.Instance.team = Side.Foe;
        NetGame.Begin(NetClient.Mode);
        var home = CastleOf(Side.Me);
        if (home) RtsCamera.Instance?.JumpTo(home.transform.position + new Vector3(BuildGrid.Ahead(home.transform.position) * 22f, 0f, 4f));
        Hud.Instance?.PlayOpeningDialog();
    }

    public void TogglePause()
    {
        if (NetClient.Online) return; // the other player's battle can't wait
        if (State == RunState.Running)
        {
            stateBeforePause = State;
            Time.timeScale = 0f;
            Set(RunState.Paused);
        }
        else if (State == RunState.Paused)
        {
            Time.timeScale = 1f;
            Set(stateBeforePause);
        }
    }

    public void Win()
    {
        if (State == RunState.Running) Set(RunState.Won);
    }

    public void Lose()
    {
        if (State == RunState.Running) Set(RunState.Lost);
    }

    // back to the title and lobby (online: leaves the match)
    public void Restart()
    {
        NetClient.Instance.Leave();
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void Set(RunState s)
    {
        State = s;
        StateChanged?.Invoke(s);
    }
}
