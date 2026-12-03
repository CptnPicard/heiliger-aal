using System.Collections.Generic;
using UnityEngine;

// The French bot. Plays by the same rules as the player: trains Knechte, builds
// a Goldmine on the nearest vein and a Holzhütte at the forest, keeps its
// workers busy, adds production buildings over time, trains troops and sends
// them in growing waves at the English Haupthaus. Defends its own base.
public class EnemyAI : MonoBehaviour
{
    public static EnemyAI Instance { get; private set; }

    public Team team = Team.Enemy;
    public float thinkInterval = 1f;
    public int targetWorkers = 11;
    public int goldWorkers = 6;
    public float firstWaveAt = 200f;
    public float waveEvery = 75f;
    public float buildingEvery = 90f;
    public int reserveGold = 40;

    float timer = 2f;
    float nextWaveAt;
    int wave;
    readonly List<Peasant> peasants = new List<Peasant>();
    readonly List<Unit> army = new List<Unit>();
    readonly List<Building> buildings = new List<Building>();

    void Awake()
    {
        Instance = this;
        nextWaveAt = firstWaveAt;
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
        Survey();

        // ---- workers ----
        var hall = castle.GetComponent<Trainer>();
        int queued = hall ? hall.Queue.Count : 0;
        if (hall && peasants.Count + queued < targetWorkers && queued < 2 && loop.CanAfford(team, loop.worker.gold, loop.worker.wood))
            hall.Enqueue(loop.worker);

        // ---- economy buildings ----
        var mineDef = Def(loop, BuildingKind.Mine);
        var hutDef = Def(loop, BuildingKind.LumberHut);
        Building mine = Find(BuildingKind.Mine);
        Building hut = Find(BuildingKind.LumberHut);
        if (mine == null && mineDef != null && !Pending(BuildingKind.Mine) && loop.CanAfford(team, mineDef.gold, mineDef.wood))
        {
            var dep = NearestFreeDeposit(castle.transform.position);
            if (dep) OrderBuild(loop, mineDef, dep.transform.position);
        }
        if (hut == null && hutDef != null && !Pending(BuildingKind.LumberHut) && loop.RunTime > 8f && loop.CanAfford(team, hutDef.gold, hutDef.wood))
        {
            if (HutSpot(hutDef, castle.transform.position, out var spot)) OrderBuild(loop, hutDef, spot);
        }

        // ---- keep everyone busy ----
        int onGold = 0;
        foreach (var p in peasants) if (p.CurrentJob == Peasant.Job.Gold) onGold++;
        foreach (var p in peasants)
        {
            if (!p.IsIdleWorker) continue;
            if (mine && mine.Ready && (onGold < goldWorkers || hut == null || !hut.Ready)) { p.OrderGold(mine); onGold++; }
            else if (hut && hut.Ready)
            {
                var tree = WoodTree.Nearest(hut.transform.position, 20f) ?? WoodTree.Nearest(p.transform.position, 40f);
                if (tree) p.OrderWood(tree);
            }
            else if (mine && mine.Ready) p.OrderGold(mine);
        }

        // ---- production buildings, one more every buildingEvery seconds ----
        int production = 0;
        foreach (var b in buildings) if (b.Def.kind == BuildingKind.Production) production++;
        int wanted = Mathf.Min(6, 1 + Mathf.FloorToInt(Mathf.Max(0f, loop.RunTime - 30f) / buildingEvery));
        if (mine && hut && production < wanted && !Pending(BuildingKind.Production))
        {
            var def = PickProduction(loop, production);
            if (def != null && loop.CanAfford(team, def.gold, def.wood) && BaseSpot(def, castle, mine, out var spot))
                OrderBuild(loop, def, spot);
        }

        // ---- towers guarding the front of the base ----
        int towers = 0;
        foreach (var bd in buildings) if (bd.Def.kind == BuildingKind.Tower) towers++;
        var towerDef = Def(loop, BuildingKind.Tower);
        int wantTowers = Mathf.Min(3, Mathf.FloorToInt(loop.RunTime / 150f));
        if (towerDef != null && production >= 2 && towers < wantTowers && !Pending(BuildingKind.Tower) && loop.CanAfford(team, towerDef.gold + 40, towerDef.wood))
        {
            Vector3 front = castle.transform.position + castle.transform.forward * 13f;
            for (int k = 0; k < 24; k++)
            {
                var p = front + Quaternion.Euler(0f, k * 47f, 0f) * Vector3.forward * (3f + k * 0.6f);
                if (Placement.Check(towerDef, p, out var spot, out _, out _)) { OrderBuild(loop, towerDef, spot); break; }
            }
        }

        // ---- troops ----
        Vector3 home = castle.transform.position + castle.transform.forward * 10f;
        foreach (var b in buildings)
        {
            var tr = b.Trainer;
            if (tr == null || !b.Ready || tr.options == null || tr.options.Length == 0) continue;
            if (!tr.Rally.HasValue) tr.SetRally(home);
            var u = tr.options[0];
            if (tr.Queue.Count == 0 && loop.Gold(team) - u.gold >= reserveGold && loop.CanAfford(team, u.gold, u.wood))
                tr.Enqueue(u);
        }

        // ---- defend the base ----
        var intruder = Health.Nearest(castle.transform.position, GameLoop.Opponent(team), 24f, structures: false);
        if (intruder != null)
        {
            foreach (var u in army)
                if (u.Order != OrderType.Attack && (u.transform.position - castle.transform.position).Flat().magnitude < 45f)
                    u.CommandAttackMove(intruder.transform.position);
            return;
        }

        // ---- attack in waves ----
        var target = loop.CastleOf(GameLoop.Opponent(team));
        if (target == null || target.Health.IsDead) return;
        int idle = 0;
        foreach (var u in army) if (u.Order == OrderType.Idle) idle++;
        int threshold = Mathf.Min(4 + wave * 2, 16);
        if (loop.RunTime >= nextWaveAt && idle >= threshold)
        {
            wave++;
            nextWaveAt = loop.RunTime + waveEvery;
            foreach (var u in army) if (u.Order == OrderType.Idle) u.CommandAttackMove(target.transform.position);
            Hud.Instance?.Notice("Die Franzosen greifen an!", Palette.Enemy);
            Sfx.Play("horn", 0.6f, 0f);
        }
        else if (wave > 0)
        {
            // stragglers of a running wave finish the job
            foreach (var u in army)
                if (u.Order == OrderType.Idle && (u.transform.position - castle.transform.position).Flat().magnitude > 30f)
                    u.CommandAttackMove(target.transform.position);
        }
    }

    // ------------------------------------------------------------------ helpers
    void Survey()
    {
        peasants.Clear();
        army.Clear();
        buildings.Clear();
        foreach (var u in Unit.All)
        {
            if (u.Team != team || u.Health.IsDead) continue;
            if (u is Peasant p) peasants.Add(p); else army.Add(u);
        }
        foreach (var h in Health.All)
        {
            if (!h.isStructure || h.team != team || h.IsDead) continue;
            var b = h.GetComponent<Building>();
            if (b && b.Def != null) buildings.Add(b);
        }
    }

    static BuildingDef Def(GameLoop loop, BuildingKind kind)
    {
        foreach (var d in loop.buildings) if (d.kind == kind) return d;
        return null;
    }

    Building Find(BuildingKind kind)
    {
        foreach (var b in buildings)
            if (b.Def.kind == kind && (kind != BuildingKind.Mine || (b.Deposit && !b.Deposit.Empty))) return b;
        return null;
    }

    bool Pending(BuildingKind kind)
    {
        foreach (var p in peasants)
            if (p.PendingBuild != null && p.PendingBuild.kind == kind) return true;
        foreach (var b in buildings)
            if (b.Def.kind == kind && b.UnderConstruction) return true;
        return false;
    }

    BuildingDef PickProduction(GameLoop loop, int have)
    {
        var list = new List<BuildingDef>();
        foreach (var d in loop.buildings) if (d.kind == BuildingKind.Production) list.Add(d);
        if (list.Count == 0) return null;
        // the first two are the cheap ones, then anything
        if (have < 2) return list[Mathf.Min(have, list.Count - 1)];
        return list[Random.Range(0, list.Count)];
    }

    void OrderBuild(GameLoop loop, BuildingDef def, Vector3 at)
    {
        Peasant best = null;
        float bestScore = float.MaxValue;
        foreach (var p in peasants)
        {
            if (p.PendingBuild != null || p.CurrentJob == Peasant.Job.Build) continue;
            float score = (p.transform.position - at).sqrMagnitude;
            if (p.CurrentJob == Peasant.Job.Gold) score += 400f; // keep the miners mining
            if (score < bestScore) { bestScore = score; best = p; }
        }
        if (best == null || !loop.TrySpend(team, def.gold, def.wood)) return;
        best.OrderBuild(def, at, resume: true);
    }

    GoldDeposit NearestFreeDeposit(Vector3 from)
    {
        GoldDeposit best = null;
        float bestD = float.MaxValue;
        foreach (var d in GoldDeposit.All)
        {
            if (!d.Free) continue;
            float dist = (d.transform.position - from).sqrMagnitude;
            if (dist < bestD) { bestD = dist; best = d; }
        }
        return best;
    }

    // Nearest spot to the Haupthaus (and its mine) that the rules accept for a Holzhütte.
    bool HutSpot(BuildingDef def, Vector3 castle, out Vector3 spot)
    {
        spot = default;
        var mine = Find(BuildingKind.Mine);
        Vector3 anchor = mine ? Vector3.Lerp(castle, mine.transform.position, 0.5f) : castle;
        for (float r = 6f; r <= 48f; r += 2.5f)
        {
            float bestD = float.MaxValue;
            for (float a = 0f; a < 360f; a += 12f)
            {
                var p = anchor + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
                if (!Placement.Check(def, p, out var s, out _, out _)) continue;
                float d = (s - castle).sqrMagnitude;
                if (d < bestD) { bestD = d; spot = s; }
            }
            if (bestD < float.MaxValue) return true;
        }
        return false;
    }

    // Rings around the Haupthaus, nearest first, keeping clear of the mine path.
    bool BaseSpot(BuildingDef def, Castle castle, Building mine, out Vector3 spot)
    {
        Vector3 c = castle.transform.position;
        Vector3 m = mine.transform.position;
        for (float r = 10f; r <= 28f; r += 3f)
            for (float a = 0f; a < 360f; a += 24f)
            {
                var p = c + Quaternion.Euler(0f, a + r * 7f, 0f) * Vector3.forward * r;
                if (DistanceToSegment(p, c, m) < def.radius + 2.5f) continue;
                if (Placement.Check(def, p, out spot, out _, out _)) return true;
            }
        spot = default;
        return false;
    }

    static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = (b - a).Flat(), ap = (p - a).Flat();
        float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
        return (ap - ab * t).magnitude;
    }
}
