using System.Collections.Generic;
using UnityEngine;

// The French bot. Plays by the same rules as the player: builds on the
// chessboard of its own half, puts Goldminen on the veins there, adds production
// buildings and now and then a Wachturm in front. Keeps the road free and saves
// up for the next thing on its list. Its army gathers on the Sammelplatz until
// it is big enough, then attacks; each wave a little bigger than the last.
public class EnemyAI : MonoBehaviour
{
    public static EnemyAI Instance { get; private set; }

    public Team team = Team.Enemy;
    public float thinkInterval = 1.5f;
    [Tooltip("Seconds before the bot builds anything at all.")]
    public float startDelay = 6f;
    [Tooltip("Units on the Sammelplatz before the first attack; each wave needs `waveGrowth` more.")]
    public int firstWave = 6;
    public int waveGrowth = 2;
    public int maxWave = 16;
    [Tooltip("Back to the Sammelplatz when no more than this many are left.")]
    public int regroupAt = 2;

    float timer;
    int step;
    int wave;
    BuildingDef next;

    // the opening, then production at random with a tower every few buildings
    static readonly string[] Opening = { "Hasenbau", "Goldmine", "Stall", "Hasenbau", "Goldmine", "Ritterhalle", "Kapelle", "Wachturm", "Werkstatt", "Goldmine", "Sternenstall" };
    static readonly string[] Later = { "Hasenbau", "Stall", "Ritterhalle", "Ritterhalle", "Kapelle", "Werkstatt", "Sternenstall", "Stall" };

    void Awake()
    {
        Instance = this;
        timer = startDelay;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running) return;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = thinkInterval;
        Think(loop);
    }

    void Think(GameLoop loop)
    {
        var castle = loop.CastleOf(team);
        if (castle == null || castle.Health.IsDead) return;
        Command(loop);
        next ??= Pick(loop);
        if (next == null) return;
        if (!loop.CanAfford(team, next.gold, next.wood)) return;
        if (TryBuild(loop, next, castle.transform.position)) { next = null; step++; }
        else { next = null; step++; } // no room for it: go on with the list
    }

    void Command(GameLoop loop)
    {
        var army = Army.Instance;
        if (army == null) return;
        int n = loop.UnitCount(team);
        if (army.Of(team) == Stance.Gather)
        {
            if (n < Mathf.Min(maxWave, firstWave + wave * waveGrowth)) return;
            wave++;
            army.Set(team, Stance.Attack);
            Hud.Instance?.Notice($"Die {Side.Name(team)} greifen an!", Palette.Enemy);
        }
        else if (n <= regroupAt)
        {
            army.Set(team, Stance.Gather);
            army.SetFormation(team, (Formation)Random.Range(0, 3)); // a new idea for the next wave
        }
    }

    BuildingDef Pick(GameLoop loop)
    {
        string name;
        if (step < Opening.Length) name = Opening[step];
        else if (step % 5 == 4) name = "Wachturm";
        else if (step % 7 == 3) name = "Goldmine";
        else name = Later[Random.Range(0, Later.Length)];
        var def = System.Array.Find(loop.buildings, d => d.name == name);
        return def;
    }

    GoldDeposit FreeVein()
    {
        var castle = GameLoop.Instance.CastleOf(team);
        GoldDeposit best = null;
        float bestD = float.MaxValue;
        foreach (var d in GoldDeposit.All)
        {
            if (!d.Free || !BuildGrid.InHalf(team, BuildGrid.CellOf(d.transform.position))) continue;
            float dist = (d.transform.position - castle.transform.position).sqrMagnitude;
            if (dist < bestD) { bestD = dist; best = d; }
        }
        return best;
    }

    static float RoadZ(float x) => 2.6f * Mathf.Sin(x * 0.05f + 0.4f);

    bool TryBuild(GameLoop loop, BuildingDef def, Vector3 home)
    {
        if (def.kind == BuildingKind.Mine)
        {
            var vein = FreeVein();
            if (vein && Place(def, vein.transform.position)) return true;
        }
        // production close behind the castle yard, towers further out by the road
        float side = Mathf.Sign(home.x);
        Vector3 aim = def.kind == BuildingKind.Tower
            ? new Vector3(home.x - side * Random.Range(24f, 40f), 0f, Random.value < 0.5f ? 7f : -7f)
            : new Vector3(home.x - side * 18f, 0f, 0f);
        var spots = new List<(float score, Vector3 p)>();
        int n = Mathf.Max(1, def.cells);
        for (int x = 0; x < BuildGrid.W; x++)
            for (int z = 0; z < BuildGrid.H; z++)
            {
                var min = new Vector2Int(x, z);
                var c = BuildGrid.BlockCenter(min, n);
                if (!BuildGrid.InHalf(team, min)) continue;
                if (Mathf.Abs(c.z - RoadZ(c.x)) < 4.2f + n * BuildGrid.Cell * 0.5f) continue; // keep the road open
                float score = (c - aim).Flat().magnitude + Random.Range(0f, 6f);
                spots.Add((score, c));
            }
        spots.Sort((a, b) => a.score.CompareTo(b.score));
        for (int i = 0; i < spots.Count && i < 80; i++)
            if (Place(def, spots[i].p)) return true;
        return false;
    }

    bool Place(BuildingDef def, Vector3 p)
    {
        if (!Placement.Check(def, team, p, out var spot, out _)) return false;
        // leave a free square round production buildings so the board doesn't seal up
        if (def.kind == BuildingKind.Production)
            for (int x = -1; x <= spot.cells; x++)
                for (int y = -1; y <= spot.cells; y++)
                    if (BuildGrid.At(new Vector2Int(spot.min.x + x, spot.min.y + y)) != null) return false;
        return Building.Construct(def, team, spot) != null;
    }
}
