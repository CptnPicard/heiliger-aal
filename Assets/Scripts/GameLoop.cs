using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public enum RunState { Ready, Running, Paused, Won, Lost }

// The one owner of run state. Shell, feel, audio and save hang off its events.
// Goal: survive every wave. Pressure: minion waves that grow. Lose: base destroyed.
public class GameLoop : MonoBehaviour
{
    public static GameLoop Instance { get; private set; }

    [Header("Goal & pressure")]
    public int wavesToWin = 8;
    public float firstWaveDelay = 15f;
    public float waveInterval = 24f;
    public int baseMinionsPerWave = 3;
    public float minionHealthGrowth = 0.15f;
    public float spawnSpacing = 0.9f;

    [Header("Economy")]
    public int startGold = 60;
    public int towerCost = 50;
    public float passiveGoldPerSecond = 1f;
    public int killReward = 5;

    [Header("Scene references")]
    public BaseCore playerBase;
    public Transform enemySpawn;
    public Minion minionTemplate;
    public Hero hero;

    public RunState State { get; private set; } = RunState.Ready;
    public int Gold { get; private set; }
    public int Wave { get; private set; }
    public float NextWaveIn { get; private set; }
    public int Kills { get; private set; }
    public int TowersBuilt { get; private set; }
    public bool AllWavesSpawned => Wave >= wavesToWin && !spawning;
    public IReadOnlyList<Minion> Minions => minions;

    public event Action<RunState> StateChanged;
    public event Action<int> GoldChanged;
    public event Action<int> WaveStarted;

    readonly List<Minion> minions = new List<Minion>();
    float goldAccumulator;
    bool spawning;
    RunState stateBeforePause;

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f; // a restart from pause must not inherit timeScale 0
        Gold = startGold;
        NextWaveIn = firstWaveDelay;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        playerBase.Health.Died += _ => Lose();
        StateChanged?.Invoke(State);
    }

    void Update()
    {
        if (State != RunState.Running) return;

        goldAccumulator += passiveGoldPerSecond * Time.deltaTime;
        if (goldAccumulator >= 1f)
        {
            int whole = Mathf.FloorToInt(goldAccumulator);
            goldAccumulator -= whole;
            AddGold(whole);
        }

        if (Wave < wavesToWin && !spawning)
        {
            NextWaveIn -= Time.deltaTime;
            if (NextWaveIn <= 0f) StartCoroutine(SpawnWave());
        }

        minions.RemoveAll(m => m == null);
        if (AllWavesSpawned && minions.Count == 0) Win();
    }

    IEnumerator SpawnWave()
    {
        spawning = true;
        Wave++;
        WaveStarted?.Invoke(Wave);
        int count = baseMinionsPerWave + Wave;
        float hpScale = 1f + minionHealthGrowth * (Wave - 1);
        for (int i = 0; i < count; i++)
        {
            while (State == RunState.Paused) yield return null;
            if (State != RunState.Running) break;
            SpawnMinion(hpScale, i);
            yield return new WaitForSeconds(spawnSpacing);
        }
        NextWaveIn = waveInterval;
        spawning = false;
    }

    void SpawnMinion(float hpScale, int index)
    {
        Vector3 offset = new Vector3(0f, 0f, (index % 3 - 1) * 1.2f);
        Vector3 pos = enemySpawn.position + offset;
        if (NavMesh.SamplePosition(pos, out var hit, 3f, NavMesh.AllAreas)) pos = hit.position;
        var m = Instantiate(minionTemplate, pos, Quaternion.LookRotation(Vector3.left));
        m.gameObject.SetActive(true);
        m.Init(hpScale);
        minions.Add(m);
        Fx.Instance?.Burst(pos + Vector3.up, Palette.Enemy, 8, 2.5f);
    }

    public void OnMinionKilled(Minion m)
    {
        minions.Remove(m);
        Kills++;
        AddGold(killReward);
        Hud.Instance?.FloatText(m.transform.position + Vector3.up * 1.5f, "+" + killReward, Palette.Gold);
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

    public void OnTowerBuilt() => TowersBuilt++;

    // ---- Transitions ----
    public void StartRun()
    {
        if (State == RunState.Ready) Set(RunState.Running);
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
