using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RunState { Ready, Running, Paused, Won, Lost }

[Serializable]
public class BuildingDef
{
    public string name;       // "Hasenbau"
    public string unitName;   // "Weiße Hasen"
    public string blurb;      // one-line description for the build menu
    public int cost = 80;
    public float spawnInterval = 12f;
    public int unitsPerSpawn = 1;
    public Color iconColor = Palette.Gold;
    public Building template;
    public Unit unitTemplate;
}

// The one owner of run state. Shell, feel, audio, AI and save hang off its events.
// Goal: destroy the enemy castle. Pressure: the red bot builds and sends troops.
public class GameLoop : MonoBehaviour
{
    public static GameLoop Instance { get; private set; }

    [Header("Economy")]
    public int startGold = 160;
    public float passiveGoldPerSecond = 0f; // gold only for last hits
    [Tooltip("Last-hit bounty: base + per max HP of the unit.")]
    public float lastHitBase = 8f;
    public float lastHitPerHp = 0.1f;
    public int structureBounty = 40;
    public int killReward = 4;
    public int maxUnitsPerTeam = 30;

    [Header("Buildings (one choice per plot)")]
    public BuildingDef[] buildings;

    [Header("Scene references")]
    public Castle playerCastle;
    public Castle enemyCastle;
    public Hero hero;

    public RunState State { get; private set; } = RunState.Ready;
    public int Gold { get; private set; }
    public float RunTime { get; private set; }
    public int Kills { get; private set; }
    public int BuildingsBuilt { get; private set; }

    public event Action<RunState> StateChanged;
    public event Action<int> GoldChanged;

    float goldAccumulator;
    RunState stateBeforePause;

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f; // a restart from pause must not inherit timeScale 0
        Gold = startGold;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        playerCastle.Health.Died += _ => Lose();
        enemyCastle.Health.Died += _ => Win();
        StateChanged?.Invoke(State);
    }

    void Update()
    {
        if (State != RunState.Running) return;
        RunTime += Time.deltaTime;
        goldAccumulator += passiveGoldPerSecond * Time.deltaTime;
        if (goldAccumulator >= 1f)
        {
            int whole = Mathf.FloorToInt(goldAccumulator);
            goldAccumulator -= whole;
            AddGold(whole);
        }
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
        if (u.Team == Team.Enemy)
        {
            Kills++; // the gold comes only from the hero's last hit (OnHeroLastHit)
        }
        else
        {
            EnemyAI.Instance?.AddGold(killReward);
        }
    }

    public void OnHeroLastHit(Health h)
    {
        if (h == null || (enemyCastle && h == enemyCastle.Health)) return;
        int g = h.isStructure ? structureBounty : Mathf.RoundToInt(lastHitBase + h.max * lastHitPerHp);
        AddGold(g);
        Hud.Instance?.FloatText(h.transform.position + Vector3.up * 1.8f, "+" + g, Palette.Gold);
        Hud.Instance?.PopGold();
        Sfx.Play("blip", 0.6f, 0.05f);
    }

    // ---- Economy ----
    public void AddGold(int amount)
    {
        Gold += amount;
        GoldChanged?.Invoke(Gold);
    }

    public bool TrySpend(int amount)
    {
        if (Gold < amount) return false;
        Gold -= amount;
        GoldChanged?.Invoke(Gold);
        return true;
    }

    public void OnPlayerBuilt() => BuildingsBuilt++;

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
