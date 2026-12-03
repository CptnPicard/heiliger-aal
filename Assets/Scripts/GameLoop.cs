using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RunState { Ready, Running, Paused, Won, Lost }

public enum BuildingKind { Production, Mine, LumberHut, Tower }

// A unit that a building (or the Haupthaus) can train.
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

// A building a Knecht can put up.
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
}

// The one owner of run state and of both teams' stock of gold and wood.
// Goal: destroy the enemy Haupthaus. Shell, audio, AI and save hang off its events.
public class GameLoop : MonoBehaviour
{
    public static GameLoop Instance { get; private set; }

    [Header("Economy")]
    public int startGold = 350;
    public int startWood = 60;
    public int maxUnitsPerTeam = 50;
    public int startWorkers = 5;
    public int goldPerTrip = 10;
    public int woodPerTrip = 10;

    [Header("Map")]
    [Tooltip("Half size of the buildable meadow (x, z).")]
    public Vector2 mapHalf = new Vector2(73.5f, 32.5f);

    [Header("Content")]
    public UnitDef worker;          // trained in the Haupthaus
    public UnitDef[] units;         // trained in the production buildings
    public BuildingDef[] buildings; // what a Knecht can build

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

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f; // a restart from pause must not inherit timeScale 0
        for (int i = 0; i < 2; i++) { gold[i] = startGold; wood[i] = startWood; }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        playerCastle.Health.Died += _ => Lose();
        enemyCastle.Health.Died += _ => Win();
        SpawnWorkers(playerCastle);
        SpawnWorkers(enemyCastle);
        StateChanged?.Invoke(State);
    }

    // Each side starts with a handful of Knechte in front of its Haupthaus.
    void SpawnWorkers(Castle castle)
    {
        if (castle == null || worker == null || worker.template == null) return;
        var t = castle.transform;
        var tr = castle.GetComponent<Trainer>();
        Vector3 door = tr && tr.door ? tr.door.position : t.position + t.forward * 7f;
        for (int i = 0; i < startWorkers; i++)
        {
            Vector3 p = door + t.forward * (1.2f + (i % 2) * 1.2f) + t.right * (i - (startWorkers - 1) * 0.5f) * 1.3f;
            if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) continue;
            var u = Instantiate(worker.template, hit.position, Quaternion.LookRotation(t.forward));
            u.gameObject.SetActive(true);
            u.Def = worker;
            u.Init(castle.Health.team);
        }
    }

    void Update()
    {
        if (State == RunState.Running) RunTime += Time.deltaTime;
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
        if (u.Team == Team.Enemy) Kills++;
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
        if (t == Team.Ally) BuildingsBuilt++;
    }

    // ---- Transitions ----
    public void StartRun()
    {
        if (State != RunState.Ready) return;
        Set(RunState.Running);
        Hud.Instance?.PlayOpeningDialog();
    }

    public void TogglePause()
    {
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

    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void Set(RunState s)
    {
        State = s;
        StateChanged?.Invoke(s);
    }
}
