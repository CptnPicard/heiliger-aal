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

    public void SetRally(Vector3 p) => Rally = p;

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
        if (Rally.HasValue) u.CommandMove(Rally.Value + Random.insideUnitSphere.Flat() * 0.8f);
        else u.CommandMove(hit.position + look.normalized * 2.5f + Random.insideUnitSphere.Flat() * 1.2f);
    }
}
