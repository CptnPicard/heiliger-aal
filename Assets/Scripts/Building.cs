using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// A building put up by Knechte. Starts as a construction site that grows (and
// gains hit points) while Knechte work on it; then it trains units (Trainer),
// is a Goldmine on a vein, or a Holzhütte where wood is delivered.
[RequireComponent(typeof(Health))]
public class Building : MonoBehaviour
{
    public Transform door;
    public Transform visualRoot;
    public TeamTint tint;

    public Health Health { get; private set; }
    public BuildingDef Def { get; private set; }
    public Team Team => Health.team;
    public Trainer Trainer { get; private set; }
    public GoldDeposit Deposit { get; private set; }
    public bool UnderConstruction { get; private set; }
    public float Progress { get; private set; }
    public bool IsMine => Def != null && Def.kind == BuildingKind.Mine;
    public bool IsLumberHut => Def != null && Def.kind == BuildingKind.LumberHut;
    public bool Ready => !UnderConstruction && !Health.IsDead;

    const float StartFraction = 0.1f;
    float lastWork = -99f;

    void Awake()
    {
        Health = GetComponent<Health>();
        Trainer = GetComponent<Trainer>();
        Health.Died += _ => StartCoroutine(Collapse());
    }

    // A new construction site (constructed = false) or a finished building.
    public void Init(Team team, BuildingDef def, GoldDeposit deposit, bool constructed)
    {
        Health.team = team;
        if (tint) tint.Apply(team);
        Def = def;
        Deposit = deposit;
        if (deposit) deposit.Attach(this);
        UnderConstruction = !constructed;
        Progress = constructed ? 1f : 0f;
        if (!constructed) Health.SetCurrent(Health.max * StartFraction);
        ApplyVisual();
        PushUnitsOut();
        Fx.Instance?.Dust(transform.position, 2f);
        Sfx.PlayAt("build", transform.position, 0.6f);
    }

    // One Knecht working for dt seconds.
    public void Work(float dt)
    {
        if (!UnderConstruction || Health.IsDead) return;
        float step = dt / Mathf.Max(1f, Def.buildTime);
        Progress = Mathf.Min(1f, Progress + step);
        Health.Heal(Health.max * (1f - StartFraction) * step);
        ApplyVisual();
        if (Time.time - lastWork > 0.6f)
        {
            lastWork = Time.time;
            Sfx.PlayAt("thunk", transform.position, 0.25f, 0.2f);
            Fx.Instance?.Dust(transform.position + Random.insideUnitSphere.Flat() * Def.radius * 0.6f, 0.4f);
        }
        if (Progress >= 1f) Complete();
    }

    void Complete()
    {
        UnderConstruction = false;
        ApplyVisual();
        Fx.Instance?.Burst(transform.position + Vector3.up * 2f, Palette.TeamColor(Team), 18, 4f);
        Fx.Instance?.GoldRing(transform.position);
        Sfx.PlayAt("fanfare", transform.position, Team == Team.Ally ? 0.35f : 0.15f, 0f);
        GameLoop.Instance?.OnBuilt(Team);
        if (Team == Team.Ally) Hud.Instance?.Notice($"{Def.name} ist fertig", Palette.Gold);
        StartCoroutine(Pop());
    }

    // Cancelled while still a site: 75 % back, the site disappears.
    public void CancelConstruction()
    {
        if (!UnderConstruction || Health.IsDead) return;
        GameLoop.Instance?.Add(Team, Mathf.RoundToInt(Def.gold * 0.75f), Mathf.RoundToInt(Def.wood * 0.75f));
        Health.TakeDamage(Health.Current + 1f, siege: true);
    }

    void ApplyVisual()
    {
        if (!visualRoot) return;
        float k = UnderConstruction ? Mathf.Lerp(0.12f, 0.95f, Progress) : 1f;
        float w = UnderConstruction ? Mathf.Lerp(0.8f, 0.97f, Progress) : 1f;
        visualRoot.localScale = new Vector3(w, k, w);
    }

    // Units standing where the walls go are moved to the nearest free spot.
    void PushUnitsOut()
    {
        float r = Health.radius + 0.6f;
        foreach (var u in Unit.All)
        {
            if (!u || u.Health.IsDead) continue;
            Vector3 d = (u.transform.position - transform.position).Flat();
            if (d.magnitude >= r) continue;
            if (d.sqrMagnitude < 0.01f) d = Vector3.forward;
            Vector3 p = transform.position + d.normalized * (r + 0.4f);
            if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) u.Agent.Warp(hit.position);
        }
    }

    IEnumerator Pop()
    {
        if (!visualRoot) yield break;
        yield return Ease.Tween(0.25f, k =>
        {
            if (visualRoot) visualRoot.localScale = new Vector3(1f + 0.05f * Mathf.Sin(k * Mathf.PI), 1f - 0.06f * Mathf.Sin(k * Mathf.PI), 1f + 0.05f * Mathf.Sin(k * Mathf.PI));
        }, x => x, unscaled: false);
        if (visualRoot) visualRoot.localScale = Vector3.one;
    }

    public void DoorPop() => StartCoroutine(Pop());

    // Where Knechte and new units come out.
    public Vector3 DoorPosition => door ? door.position : transform.position + transform.forward * (Health.radius + 0.6f);

    IEnumerator Collapse()
    {
        if (Deposit) Deposit.Attach(null);
        Fx.Instance?.Dust(transform.position, 3f);
        Fx.Instance?.Burst(transform.position + Vector3.up * 2f, Palette.Stone, 30, 5f, 0.4f);
        Fx.Instance?.Shake(UnderConstruction ? 0.4f : 1.2f);
        Sfx.PlayAt("collapse", transform.position, 0.9f);
        foreach (var c in GetComponents<Collider>()) c.enabled = false;
        var obstacle = GetComponent<NavMeshObstacle>();
        if (obstacle) obstacle.enabled = false;
        if (visualRoot)
        {
            Vector3 p0 = visualRoot.localPosition;
            Quaternion r0 = visualRoot.localRotation;
            Quaternion r1 = Quaternion.Euler(Random.Range(-8f, 8f), 0f, Random.Range(-8f, 8f));
            yield return Ease.Tween(0.9f, k =>
            {
                if (!visualRoot) return;
                visualRoot.localPosition = p0 + Vector3.down * 3.2f * k;
                visualRoot.localRotation = Quaternion.Slerp(r0, r1, k);
            }, x => x * x, unscaled: false);
        }
        Destroy(gameObject);
    }
}
