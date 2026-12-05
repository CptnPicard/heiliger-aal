using System.Collections.Generic;
using UnityEngine;

public enum Stance { Gather, Attack }

// The army of each side, on one of two orders (the player's toggles "Sammeln"
// and "Angriff!", the bot decides for itself):
//   Sammeln: every unit takes its place in a formation on the Sammelplatz in
//   front of its Haupthaus, faces the enemy and defends the spot. Fast fighters
//   stand in front, catapults at the back.
//   Angriff!: everybody sets off on the enemy Haupthaus together, at the pace
//   of the slowest, and fights whatever stands in the way.
// New units join whatever their side is doing. Sits next to the GameLoop.
public class Army : MonoBehaviour
{
    public static Army Instance { get; private set; }

    public float spacing = 1.6f;  // between neighbours in a row
    public int columns = 7;       // per row: 20 units (the cap) stand in three rows
    public float rowGap = 1.8f;   // between rows

    readonly Stance[] stance = { Stance.Gather, Stance.Gather };
    readonly float[] pace = { float.MaxValue, float.MaxValue };
    readonly Dictionary<Unit, int> order = new Dictionary<Unit, int>(); // who joined when
    readonly List<Unit> ranks = new List<Unit>();
    int joined;
    float tick;

    public event System.Action<Team, Stance> Changed;

    void Awake() => Instance = this;
    void OnDestroy() { if (Instance == this) Instance = null; }

    public Stance Of(Team t) => stance[(int)t];

    // the walking speed of an army on the march: its slowest marcher's
    public float Pace(Team t) => pace[(int)t];

    public void Set(Team t, Stance s)
    {
        if (stance[(int)t] == s) return;
        stance[(int)t] = s;
        if (s == Stance.Attack)
        {
            Pace((int)t);
            foreach (var u in Unit.All)
                if (u && u.Team == t && !u.Health.IsDead) u.March();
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
        if (loop == null || loop.State != RunState.Running) return;
        tick -= Time.deltaTime;
        if (tick > 0f) return;
        tick = 0.4f;
        for (int t = 0; t < 2; t++)
        {
            if (stance[t] == Stance.Gather) Muster((Team)t, recall: false);
            else Pace(t);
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
            case UnitKind.Rider: return 0;
            case UnitKind.BlackKnight: return 1;
            case UnitKind.Rabbit: return 2;
            case UnitKind.Monk: return 3;
            case UnitKind.Prophet: return 4;
            case UnitKind.Catapult: return 5;
            default: return 3;
        }
    }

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
            if (u && u.Team == t && !u.Health.IsDead) ranks.Add(u);
        ranks.Sort((a, b) =>
        {
            int r = Rank(a).CompareTo(Rank(b));
            return r != 0 ? r : Joined(a).CompareTo(Joined(b));
        });
        Vector3 home = castle.transform.position;
        float ahead = BuildGrid.Ahead(home);
        Vector3 front = new Vector3(ahead, 0f, 0f);
        int cols = Mathf.Clamp(columns, 1, Mathf.FloorToInt((2f * BuildGrid.RallyHalf - 1.5f) / spacing) + 1);
        for (int k = 0; k < ranks.Count; k++)
        {
            var u = ranks[k];
            int row = k / cols, col = k % cols;
            int inRow = Mathf.Min(cols, ranks.Count - row * cols);
            float along = BuildGrid.RallyFar - 1.2f - row * rowGap;
            var slot = new Vector3(home.x + ahead * along, 0f, home.z + (col - (inRow - 1) * 0.5f) * spacing);

            if (u.Order == OrderType.Move && (u.OrderPoint - slot).Flat().magnitude < 0.6f) continue; // on its way
            bool there = (u.transform.position - slot).Flat().magnitude < 1.2f;
            bool free = u.Order == OrderType.Idle && u.Target == null;
            if (recall || u.Marching || (free && !there) || u.Order == OrderType.AttackMove)
                u.Rally(slot);
            else if (free && there && u.Agent.velocity.sqrMagnitude < 0.05f)
                u.FaceTo(front);
        }
    }

    int Joined(Unit u) => order.TryGetValue(u, out int i) ? i : int.MaxValue;
}
