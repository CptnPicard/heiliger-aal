using UnityEngine;
using UnityEngine.AI;

// Sends out a unit every `trainTime` seconds, for free, as long as the side is
// under its unit cap. New units join their side's Army: they line up on the
// Sammelplatz or march on the enemy Haupthaus with the rest. Sits on the
// production buildings.
public class Trainer : MonoBehaviour
{
    public UnitDef[] options;
    public Transform door;

    public Health Health { get; private set; }
    public UnitDef Unit => options != null && options.Length > 0 ? options[0] : null;
    public float Interval => Unit != null ? Unit.trainTime : 0f;
    public float Progress => Interval > 0f ? Mathf.Clamp01(time / Interval) : 0f;
    public float SecondsLeft => Mathf.Max(0f, Interval - time);
    public bool Blocked { get; private set; } // unit cap reached

    Building building;
    float time;

    void Awake()
    {
        Health = GetComponent<Health>();
        building = GetComponent<Building>();
    }

    public bool Ready => !Health.IsDead && (building == null || building.Ready);
    public Team Team => Health.team;

    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running || !Ready || Unit == null || NetClient.Puppet) return;
        Blocked = loop.UnitCount(Team) >= loop.maxUnitsPerTeam;
        if (Blocked) return;
        time += Time.deltaTime;
        if (time < Interval) return;
        time = 0f;
        Spawn(Unit);
    }

    // online, on the guest's side: as far as the host's
    public void NetProgress(float p) => time = p * Interval;

    void Spawn(UnitDef def)
    {
        Vector3 pos = door ? door.position : transform.position + transform.forward * 3f;
        if (!NavMesh.SamplePosition(pos, out var hit, 4f, NavMesh.AllAreas)) return;
        var foe = GameLoop.Instance.CastleOf(GameLoop.Opponent(Team));
        Vector3 look = ((foe ? foe.transform.position : transform.position + transform.forward) - hit.position).Flat();
        if (look.sqrMagnitude < 0.01f) look = transform.forward;
        var u = Instantiate(def.template, hit.position, Quaternion.LookRotation(look));
        u.gameObject.SetActive(true);
        u.Def = def;
        u.Init(Team);
        if (Army.Instance) Army.Instance.Enlist(u);
        else u.March();
        Fx.Instance?.Dust(hit.position, 0.5f);
        if (building) building.DoorPop();
        if (Team == Side.Me) Sfx.PlayAt("blip", hit.position, 0.4f, 0.05f);
    }
}
