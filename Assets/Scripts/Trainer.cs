using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Trains units one after another (up to five queued, paid when queued).
// New units walk to the rally point. Sits on production buildings and on the
// Haupthaus (Knechte).
public class Trainer : MonoBehaviour
{
    public const int MaxQueue = 5;

    public UnitDef[] options;
    public Transform door;

    public Health Health { get; private set; }
    public Vector3? Rally { get; private set; }
    public Component RallyTarget { get; private set; } // a mine, deposit, tree or enemy, or null for a spot
    public IReadOnlyList<UnitDef> Queue => queue;
    public float Progress => queue.Count > 0 ? Mathf.Clamp01(time / Mathf.Max(0.1f, queue[0].trainTime)) : 0f;
    public bool Blocked { get; private set; } // unit cap reached

    readonly List<UnitDef> queue = new List<UnitDef>();
    Building building;
    float time;

    void Awake()
    {
        Health = GetComponent<Health>();
        building = GetComponent<Building>();
    }

    public bool Ready => !Health.IsDead && (building == null || building.Ready);
    public Team Team => Health.team;

    // Pays and queues; returns null on success, else the reason.
    public string Enqueue(UnitDef def)
    {
        var loop = GameLoop.Instance;
        if (loop == null || def == null) return "—";
        if (!Ready) return "Noch im Bau";
        if (queue.Count >= MaxQueue) return "Warteschlange voll";
        string why = loop.Shortfall(Team, def.gold, def.wood);
        if (why != null) return why;
        loop.TrySpend(Team, def.gold, def.wood);
        queue.Add(def);
        return null;
    }

    public void CancelLast()
    {
        if (queue.Count == 0) return;
        var def = queue[queue.Count - 1];
        queue.RemoveAt(queue.Count - 1);
        if (queue.Count == 0) time = 0f;
        GameLoop.Instance?.Add(Team, def.gold, def.wood);
    }

    public void SetRally(Vector3 p, Component target = null)
    {
        Rally = p;
        RallyTarget = target;
    }

    // Where the rally flag stands: on its target while that still exists.
    public Vector3? RallyPoint
    {
        get
        {
            if (!Rally.HasValue) return null;
            if (RallyTarget is WoodTree t && t && !t.Felled) return t.transform.position;
            if (RallyTarget is Health h && h && !h.IsDead) return h.transform.position;
            return Rally;
        }
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running || !Ready || queue.Count == 0) return;
        Blocked = loop.UnitCount(Team) >= loop.maxUnitsPerTeam;
        if (Blocked) return;
        time += Time.deltaTime;
        if (time < queue[0].trainTime) return;
        var def = queue[0];
        queue.RemoveAt(0);
        time = 0f;
        Spawn(def);
    }

    void Spawn(UnitDef def)
    {
        Vector3 pos = door ? door.position : transform.position + transform.forward * 3f;
        if (!NavMesh.SamplePosition(pos, out var hit, 4f, NavMesh.AllAreas)) return;
        Vector3 look = (Rally.HasValue ? Rally.Value - hit.position : transform.forward).Flat();
        if (look.sqrMagnitude < 0.01f) look = transform.forward;
        var u = Instantiate(def.template, hit.position, Quaternion.LookRotation(look));
        u.gameObject.SetActive(true);
        u.Def = def;
        u.Init(Team);
        Fx.Instance?.Dust(hit.position, 0.5f);
        if (building) building.DoorPop();
        if (Team == Team.Ally) Sfx.PlayAt("blip", hit.position, 0.5f, 0.05f);
        if (Rally.HasValue) GoToRally(u);
        else u.CommandMove(hit.position + look.normalized * 2.5f + Random.insideUnitSphere.Flat() * 1.2f);
    }

    // Warcraft-style: Knechte sent to a mine dig gold, to a tree chop wood;
    // soldiers sent at an enemy attack it, everyone else walks to the flag.
    void GoToRally(Unit u)
    {
        var p = Rally.Value;
        if (u is Peasant worker)
        {
            Building mine = RallyTarget as Building;
            if (RallyTarget is GoldDeposit dep) mine = dep.Mine;
            if (mine && mine.IsMine && mine.Ready && mine.Team == Team) { worker.OrderGold(mine); return; }
            if (RallyTarget is WoodTree tree)
            {
                if (!tree || tree.Felled) tree = WoodTree.Nearest(p, 12f);
                if (tree) { worker.OrderWood(tree); return; }
            }
        }
        if (RallyTarget is Health foe && foe && !foe.IsDead && foe.team != Team && !(u is Peasant)) { u.CommandAttack(foe); return; }
        if (RallyTarget is Health target && target && !target.IsDead) p = target.transform.position;
        if (u is Peasant) u.CommandMove(p + Random.insideUnitSphere.Flat() * 0.8f);
        else u.CommandAttackMove(p + Random.insideUnitSphere.Flat() * 0.8f);
    }
}
