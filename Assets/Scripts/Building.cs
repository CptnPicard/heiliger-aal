using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// A building on the chessboard. Starts as a construction site that grows (and
// gains hit points) by itself; then it sends out units (Trainer), digs gold
// (Goldmine on a vein), shoots (Wachturm) or just stands in the way (Mauer, Tor).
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

    public static readonly System.Collections.Generic.List<Building> All = new System.Collections.Generic.List<Building>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetAll() => All.Clear();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);
    public bool IsWall => Def != null && Def.kind == BuildingKind.Wall;
    public bool Ready => !UnderConstruction && !Health.IsDead;

    const float StartFraction = 0.1f;
    float lastWork = -99f;

    void Awake()
    {
        Health = GetComponent<Health>();
        Trainer = GetComponent<Trainer>();
        Health.Died += _ => StartCoroutine(Collapse());
    }

    // Pays, clears a wall piece a gate or tower goes into, and puts up the site.
    public static Building Construct(BuildingDef def, Team team, Placement.Spot spot)
    {
        var loop = GameLoop.Instance;
        if (loop == null || !loop.TrySpend(team, def.gold, def.wood)) return null;
        return Spawn(def, team, spot);
    }

    // A site, already paid for (online, the guest's copy of the host's).
    public static Building Spawn(BuildingDef def, Team team, Placement.Spot spot)
    {
        if (spot.replaces)
        {
            BuildGrid.Release(spot.replaces);
            Destroy(spot.replaces.gameObject);
        }
        bool joined = def.kind == BuildingKind.Wall || def.kind == BuildingKind.Gate; // WallPiece lines these up itself
        var b = Instantiate(def.template, spot.center, joined ? Quaternion.identity : FacingAt(spot.center));
        b.gameObject.SetActive(true);
        b.Init(team, def, spot.deposit, constructed: false);
        BuildGrid.Occupy(b, spot.min, spot.cells);
        return b;
    }

    // Doors face the road.
    public static Quaternion FacingAt(Vector3 p)
    {
        if (Mathf.Abs(p.z) > 3f) return Quaternion.LookRotation(new Vector3(0f, 0f, -Mathf.Sign(p.z)));
        return Quaternion.LookRotation(new Vector3(-Mathf.Sign(p.x == 0f ? 1f : p.x), 0f, 0f));
    }

    void Update()
    {
        if (UnderConstruction && !NetClient.Puppet && GameLoop.Instance && GameLoop.Instance.State == RunState.Running) Work(Time.deltaTime);
    }

    // online, on the guest's side: as far as the host has it
    public void NetProgress(float p)
    {
        if (!UnderConstruction || Health.IsDead || p <= Progress) return;
        Progress = Mathf.Min(1f, p);
        ApplyVisual();
        if (Progress >= 1f) Complete();
    }

    // Torn down by its owner: half the price back (three quarters while still a site).
    public void Demolish()
    {
        if (Health.IsDead) return;
        float back = UnderConstruction ? 0.75f : 0.5f;
        GameLoop.Instance?.Add(Team, Mathf.RoundToInt(Def.gold * back), Mathf.RoundToInt(Def.wood * back));
        Health.TakeDamage(Health.Current + 1f, siege: true);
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

    // Construction going on for dt seconds.
    public void Work(float dt)
    {
        if (!UnderConstruction || Health.IsDead) return;
        float step = dt / Mathf.Max(1f, Def.buildTime);
        Progress = Mathf.Min(1f, Progress + step);
        Health.Heal(Health.max * (1f - StartFraction) * step);
        ApplyVisual();
        if (Time.time - lastWork > 0.9f && Def.kind != BuildingKind.Wall)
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
        Sfx.PlayAt("fanfare", transform.position, Team == Side.Me ? 0.35f : 0.15f, 0f);
        GameLoop.Instance?.OnBuilt(Team);
        if (Team == Side.Me && Def.kind != BuildingKind.Wall) Hud.Instance?.Notice($"{Def.name} ist fertig", Palette.Gold);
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
            if (!u || u.Health.IsDead || !u.Agent.enabled) continue;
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

    // Where new units come out.
    public Vector3 DoorPosition => door ? door.position : transform.position + transform.forward * (Health.radius + 0.6f);

    IEnumerator Collapse()
    {
        if (Deposit) Deposit.Attach(null);
        BuildGrid.Release(this);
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
