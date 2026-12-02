using UnityEngine;

// The red bot: earns gold and fills its four plots one by one, each with a
// random building it can afford soon, and then saves up for it.
public class EnemyAI : MonoBehaviour
{
    public static EnemyAI Instance { get; private set; }

    public Plot[] plots;
    public int startGold = 160;
    public float goldPerSecond = 3.3f;
    public float firstBuildDelay = 4f;
    public float thinkInterval = 2f;

    public int Gold => Mathf.FloorToInt(gold);

    float gold;
    float timer;
    BuildingDef plan;

    void Awake()
    {
        Instance = this;
        gold = startGold;
        timer = firstBuildDelay;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void AddGold(int amount) => gold += amount;

    // Something affordable soon (within ~12 s of income), chosen at random; else the cheapest.
    BuildingDef Pick(BuildingDef[] defs)
    {
        var options = new System.Collections.Generic.List<BuildingDef>();
        BuildingDef cheapest = null;
        foreach (var d in defs)
        {
            if (cheapest == null || d.cost < cheapest.cost) cheapest = d;
            if (d.cost <= gold + goldPerSecond * 12f) options.Add(d);
        }
        return options.Count > 0 ? options[Random.Range(0, options.Count)] : cheapest;
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running) return;
        gold += goldPerSecond * Time.deltaTime;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = thinkInterval;

        Plot free = null;
        foreach (var p in plots) if (p && p.CanBuild) { free = p; break; }
        if (free == null) return;

        plan ??= Pick(loop.buildings);
        if (gold < plan.cost) return;
        if (free.Build(plan))
        {
            gold -= plan.cost;
            Hud.Instance?.Notice($"Die Franzosen bauen: {plan.name}", Palette.Enemy);
            plan = null;
        }
    }
}
