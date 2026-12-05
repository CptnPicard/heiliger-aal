using System.Collections.Generic;
using UnityEngine;

public enum Stance { Gather, Attack }

// how an army stands on its Sammelplatz
public enum Formation { Spearhead, Rows, Chaos }

// The army of each side, on one of two orders (the player's toggles "Sammeln"
// and "Angriff!", the bot decides for itself):
//   Sammeln: every unit takes its place in a formation on the Sammelplatz in
//   front of its Haupthaus, faces the enemy and defends the spot. Knights and
//   riders stand in the front rows, hares and prophets in the middle, monks and
//   catapults at the back. Three formations: Speerspitze (a wedge, knights at
//   the tip), Reihen (each group starts a row of its own) and Chaos (everybody
//   anywhere on the sand, looking anywhere).
//   Angriff!: first the army clears its own half: while enemy units are on it,
//   everybody goes for the nearest of them, at full speed. Then it sets off on
//   the enemy Haupthaus together, at the pace of the slowest, and fights
//   whatever stands in the way.
// New units join whatever their side is doing. Units once sent off to attack
// stay on the attack when the order goes back to Sammeln: only those still at
// home (and new ones) gather. Sits next to the GameLoop.
public class Army : MonoBehaviour
{
    public static Army Instance { get; private set; }

    public float spacing = 2.6f;  // between neighbours in a row
    public int columns = 7;       // per row
    public float rowGap = 2.2f;   // between rows

    readonly Stance[] stance = { Stance.Gather, Stance.Gather };
    readonly Formation[] formation = { Formation.Rows, Formation.Rows };
    readonly float[] pace = { float.MaxValue, float.MaxValue };
    readonly Dictionary<Unit, int> order = new Dictionary<Unit, int>(); // who joined when
    readonly List<Unit> ranks = new List<Unit>();
    readonly List<Unit> intruders = new List<Unit>();
    readonly bool[] clearing = new bool[2]; // Angriff!, but enemies are still in our half
    int joined;
    float tick;

    public event System.Action<Team, Stance> Changed;

    void Awake() => Instance = this;
    void OnDestroy() { if (Instance == this) Instance = null; }

    public Stance Of(Team t) => stance[(int)t];
    public Formation FormationOf(Team t) => formation[(int)t];

    public void SetFormation(Team t, Formation f)
    {
        if (formation[(int)t] == f) return;
        formation[(int)t] = f;
        if (stance[(int)t] == Stance.Gather) Muster(t, recall: false);
    }

    // online, on the guest's side: only what the host says the orders are
    public void Show(Team t, Stance s, Formation f)
    {
        stance[(int)t] = s;
        formation[(int)t] = f;
    }

    // the walking speed of an army on the march: its slowest marcher's
    public float Pace(Team t) => pace[(int)t];

    public void Set(Team t, Stance s)
    {
        if (stance[(int)t] == s) return;
        stance[(int)t] = s;
        if (s == Stance.Attack)
        {
            clearing[(int)t] = false;
            foreach (var u in Unit.All)
                if (u && u.Team == t && !u.Health.IsDead) u.March();
            Advance((int)t);
        }
        else Muster(t, recall: true);
        Changed?.Invoke(t, s);
    }

    // a new unit, just out of its building
    public void Enlist(Unit u)
    {
        order[u] = joined++;
        if (Of(u.Team) == Stance.Attack) u.March();
        else Muster(u.Team, recall: false);
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running || NetClient.Puppet) return;
        tick -= Time.deltaTime;
        if (tick > 0f) return;
        tick = 0.4f;
        for (int t = 0; t < 2; t++)
        {
            if (stance[t] == Stance.Gather) { Muster((Team)t, recall: false); Pace(t); }
            else Advance(t);
        }
    }

    // Angriff!: clear our own half first, then on to the enemy Haupthaus.
    void Advance(int t)
    {
        var team = (Team)t;
        var foe = GameLoop.Opponent(team);
        intruders.Clear();
        foreach (var u in Unit.All)
            if (u && u.Team == foe && !u.Health.IsDead && BuildGrid.InHalf(team, BuildGrid.CellOf(u.transform.position)))
                intruders.Add(u);
        if (intruders.Count == 0)
        {
            // the half is clear: everybody (still) after an intruder goes on to
            // the enemy Haupthaus, also those who were fighting when it cleared
            clearing[t] = false;
            var castle = GameLoop.Instance ? GameLoop.Instance.CastleOf(foe) : null;
            if (castle)
                foreach (var u in Unit.All)
                    if (u && u.Team == team && u.Marching && !u.Health.IsDead && u.Order == OrderType.AttackMove
                        && (u.OrderPoint - castle.transform.position).Flat().magnitude > 1f)
                        u.March();
            Pace(t);
            return;
        }
        clearing[t] = true;
        pace[t] = float.MaxValue; // to the rescue at full speed
        foreach (var u in Unit.All)
        {
            if (!u || u.Team != team || u.Health.IsDead || !u.Marching || u.Target != null || u.Order == OrderType.Attack) continue;
            Unit near = null;
            float best = float.MaxValue;
            foreach (var e in intruders)
            {
                float d = (e.transform.position - u.transform.position).sqrMagnitude;
                if (d < best) { best = d; near = e; }
            }
            var p = near.transform.position;
            if (u.Order != OrderType.AttackMove || (u.OrderPoint - p).Flat().magnitude > 2f) u.Hunt(p);
        }
    }

    void Pace(int t)
    {
        float slowest = float.MaxValue;
        foreach (var u in Unit.All)
            if (u && (int)u.Team == t && u.Marching && !u.Health.IsDead) slowest = Mathf.Min(slowest, u.Speed);
        pace[t] = slowest;
    }

    // front to back: who stands where in the formation
    static int Rank(Unit u)
    {
        switch (u.kind)
        {
            case UnitKind.BlackKnight: return 0;
            case UnitKind.Rider: return 1;
            case UnitKind.Rabbit: return 2;
            case UnitKind.Prophet: return 3;
            case UnitKind.Monk: return 4;
            case UnitKind.Catapult: return 5;
            default: return 2;
        }
    }

    // the groups that each start a row of their own: front, middle, back
    static int Group(Unit u) => Rank(u) / 2;

    // Sends everyone to their place on the Sammelplatz. `recall`: also those
    // still out fighting (the order has just changed); otherwise only the ones
    // standing idle somewhere else, and new ones.
    void Muster(Team t, bool recall)
    {
        var loop = GameLoop.Instance;
        var castle = loop ? loop.CastleOf(t) : null;
        if (castle == null) return;
        ranks.Clear();
        foreach (var u in Unit.All)
            if (u && u.Team == t && !u.Health.IsDead && !u.Marching) ranks.Add(u); // the ones out attacking stay out
        ranks.Sort((a, b) =>
        {
            int r = Rank(a).CompareTo(Rank(b));
            return r != 0 ? r : Joined(a).CompareTo(Joined(b));
        });
        Vector3 home = castle.transform.position;
        float ahead = BuildGrid.Ahead(home);
        Vector3 front = new Vector3(ahead, 0f, 0f);
        Layout(formation[(int)t]);
        for (int k = 0; k < ranks.Count; k++)
        {
            var u = ranks[k];
            var slot = new Vector3(home.x + ahead * slots[k].x, 0f, home.z + slots[k].y);
            if (u.Order == OrderType.Move && (u.OrderPoint - slot).Flat().magnitude < 0.6f) continue; // on its way
            bool there = (u.transform.position - slot).Flat().magnitude < 1.2f;
            bool free = u.Order == OrderType.Idle && u.Target == null;
            // Move: still on its way to an old place (the formation changed)
            if (recall || (free && !there) || u.Order == OrderType.AttackMove || u.Order == OrderType.Move)
                u.Rally(slot);
            else if (free && there && u.Agent.velocity.sqrMagnitude < 0.05f)
                u.FaceTo(formation[(int)t] == Formation.Chaos ? Quaternion.Euler(0f, (Noise(Joined(u), 3) - 0.5f) * 220f, 0f) * front : front);
        }
    }

    // Each unit's place, in `slots`, in the order of `ranks` (front to back):
    // x = how far in front of the castle, y = to the side.
    readonly List<Vector2> slots = new List<Vector2>();
    void Layout(Formation f)
    {
        slots.Clear();
        int n = ranks.Count;
        float mid = (BuildGrid.RallyNear + BuildGrid.RallyFar) * 0.5f, depth = BuildGrid.RallyFar - BuildGrid.RallyNear - 2f;
        if (f == Formation.Chaos)
        {
            // anywhere on the sand, the same spot for the same unit
            foreach (var u in ranks)
            {
                int id = Joined(u);
                slots.Add(new Vector2(mid + (Noise(id, 1) - 0.5f) * depth, (Noise(id, 2) - 0.5f) * (2f * BuildGrid.RallyHalf - 2.5f)));
            }
            return;
        }
        var rowOf = new int[n];
        var colOf = new int[n];
        var rowSize = new List<int>();
        if (f == Formation.Spearhead)
        {
            // a wedge: one at the tip, two behind, three behind them...
            for (int k = 0; k < n; k++)
            {
                if (rowSize.Count == 0 || rowSize[rowSize.Count - 1] == rowSize.Count) rowSize.Add(0);
                rowOf[k] = rowSize.Count - 1;
                colOf[k] = rowSize[rowOf[k]]++;
            }
        }
        else
        {
            // rows of `columns`; each group starts a row of its own
            int cols = Mathf.Clamp(columns, 1, Mathf.FloorToInt((2f * BuildGrid.RallyHalf - 1.5f) / spacing) + 1);
            for (int k = 0, start = 0; k < n; k++)
            {
                if (k > 0 && Group(ranks[k]) != Group(ranks[k - 1])) start = k;
                int i = k - start;
                if (i % cols == 0) rowSize.Add(0);
                rowOf[k] = rowSize.Count - 1;
                colOf[k] = i % cols;
                rowSize[rowOf[k]]++;
            }
        }
        // the block stands in the middle of the sand, front row towards the enemy
        int rows = rowSize.Count;
        float gap = Mathf.Min(rowGap, rows > 1 ? depth / (rows - 1) : rowGap);
        float side = f == Formation.Spearhead ? spacing * 0.75f : spacing; // the wedge's rows are staggered
        float firstRow = mid + (rows - 1) * 0.5f * gap;
        for (int k = 0; k < n; k++)
            slots.Add(new Vector2(firstRow - rowOf[k] * gap, (colOf[k] - (rowSize[rowOf[k]] - 1) * 0.5f) * side * (f == Formation.Spearhead ? 2f : 1f)));
    }

    // a steady pseudo-random 0..1 per unit and purpose
    static float Noise(int id, int salt) => Mathf.Repeat(Mathf.Sin(id * 12.9898f + salt * 78.233f) * 43758.5453f, 1f);

    int Joined(Unit u) => order.TryGetValue(u, out int i) ? i : int.MaxValue;
}
