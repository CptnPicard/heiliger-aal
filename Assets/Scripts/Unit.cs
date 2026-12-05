using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum UnitKind { Rabbit, BlackKnight, Rider, Monk, Catapult, Prophet, Peasant }

public enum OrderType { Idle, Move, AttackMove, Attack }

// Base for every unit. Nobody steers them one by one: their side's Army either
// stands them in formation on the Sammelplatz (Rally) or sends them on the
// enemy Haupthaus (March), where they fight everything on the way
// (AttackMove). When walls leave no way through, a marcher breaks down the
// nearest enemy structure. Subclasses change the attack and the motion.
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
public class Unit : MonoBehaviour
{
    public static readonly List<Unit> All = new List<Unit>();

    public UnitKind kind;
    public string displayName = "Einheit";
    [Header("Combat")]
    public float damage = 8f;
    public float structureDamageMultiplier = 1f;
    public float attackInterval = 1f;
    public float attackRange = 1.1f;
    public float aggroRange = 6f;
    [Tooltip("How far an idle unit chases before it gives up and walks back.")]
    public float leash = 9f;

    [Header("Rig")]
    public Transform body;
    public TeamTint tint;
    public float bodyBaseY = 0.5f;

    [Header("Voice")]
    [Tooltip("Lines the unit sometimes says when it attacks.")]
    public string[] attackLines;
    [Range(0f, 1f)] public float lineChance = 0.33f;

    public Health Health { get; private set; }
    public NavMeshAgent Agent { get; private set; }
    public Team Team => Health.team;
    public OrderType Order { get; private set; }
    public Health OrderTarget => orderTarget;
    public Vector3 OrderPoint => orderPoint;
    public UnitDef Def { get; set; }
    public Health Target => target;
    public bool Marching { get; private set; }
    // its own walking speed; on the march the agent keeps to the army's pace
    public float Speed { get; protected set; }

    protected Health target;
    protected float cooldown;
    protected float phase;
    protected bool busy;   // a scripted attack (monk ritual, prophet prayer) is running
    Health orderTarget;
    Vector3 orderPoint, anchor;
    float retarget, repath;
    Vector3 lastDest;
    float lastSpoke = -99f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    protected virtual void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        Health = GetComponent<Health>();
        Speed = Agent.speed;
        Health.Died += _ => Die();
        Health.TeamChanged += _ => OnTeamChanged();
        phase = Random.value * 10f;
    }

    protected virtual void OnEnable() => All.Add(this);
    protected virtual void OnDisable() => All.Remove(this);

    public virtual void Init(Team team)
    {
        Health.team = team;
        if (tint) tint.Apply(team);
        cooldown = Random.Range(0f, attackInterval);
        anchor = transform.position;
        Order = OrderType.Idle;
    }

    protected virtual void OnTeamChanged()
    {
        if (tint) tint.Apply(Team);
        CommandStop();
    }

    // ------------------------------------------------------------------ orders
    public virtual void CommandMove(Vector3 point)
    {
        if (Health.IsDead) return;
        OnNewOrder();
        Order = OrderType.Move;
        orderPoint = point;
        target = null;
        SetDestination(point, force: true);
    }

    public virtual void CommandAttackMove(Vector3 point)
    {
        if (Health.IsDead) return;
        OnNewOrder();
        Order = OrderType.AttackMove;
        orderPoint = point;
        target = null;
        retarget = 0f;
        SetDestination(point, force: true);
    }

    public virtual void CommandAttack(Health t)
    {
        if (Health.IsDead || t == null || t.IsDead || t.team == Team) return;
        OnNewOrder();
        Order = OrderType.Attack;
        orderTarget = t;
        target = t;
        repath = 0f;
    }

    // Off to the enemy Haupthaus, for good.
    public void March()
    {
        Marching = true;
        var foe = GameLoop.Instance ? GameLoop.Instance.CastleOf(GameLoop.Opponent(Team)) : null;
        if (foe) CommandAttackMove(foe.transform.position);
    }

    // On the march, but first after an enemy in our own half (Army): it goes
    // where that enemy is and fights whatever it meets there.
    public void Hunt(Vector3 point)
    {
        Marching = true;
        CommandAttackMove(point);
    }

    // To its place in the formation on the Sammelplatz, and stay there.
    public void Rally(Vector3 slot)
    {
        Marching = false;
        CommandMove(slot);
    }

    // stand looking that way (in formation: towards the enemy)
    public void FaceTo(Vector3 dir)
    {
        dir = dir.Flat();
        if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir);
    }

    public virtual void CommandStop()
    {
        OnNewOrder();
        GoIdle();
    }

    // A subclass drops its own job (gathering, building) when a new order comes.
    protected virtual void OnNewOrder() { }

    protected void GoIdle()
    {
        Order = OrderType.Idle;
        orderTarget = null;
        target = null;
        anchor = transform.position;
        if (Agent && Agent.isOnNavMesh) Agent.ResetPath();
    }

    // ------------------------------------------------------------------ update
    // ------------------------------------------------------------------ puppet
    // Online, on the guest's side, a unit only goes where the host says.
    bool puppet;
    Vector3 netPos;
    float netYaw;

    public void MakePuppet()
    {
        puppet = true;
        Agent.enabled = false;
        netPos = transform.position;
        netYaw = transform.eulerAngles.y;
    }

    public void PuppetTo(Vector3 p, float yaw)
    {
        netPos = p;
        netYaw = yaw;
    }

    void PuppetStep()
    {
        float dt = Time.deltaTime;
        Vector3 from = transform.position;
        Vector3 to = (netPos - from).sqrMagnitude > 64f ? netPos : Vector3.Lerp(from, netPos, 1f - Mathf.Exp(-dt * 10f));
        transform.position = to;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, netYaw, 0f), 1f - Mathf.Exp(-dt * 10f));
        float v = dt > 0f ? (to - from).Flat().magnitude / dt : 0f;
        Animate(Mathf.Clamp01(v / Mathf.Max(0.5f, Speed)));
    }

    protected virtual void Update()
    {
        if (puppet) { PuppetStep(); return; }
        var loop = GameLoop.Instance;
        bool running = loop != null && loop.State == RunState.Running;
        if (!running || !Agent.isOnNavMesh || Health.IsDead || busy)
        {
            if (Agent.isOnNavMesh) Agent.isStopped = true;
            Animate(0f);
            return;
        }
        cooldown -= Time.deltaTime;
        // marching in step: nobody runs ahead of the slowest, but a fight is at full speed
        bool inStep = Marching && Order == OrderType.AttackMove && target == null && Army.Instance != null;
        Agent.speed = inStep ? Mathf.Min(Speed, Army.Instance.Pace(Team)) : Speed;
        if (!UpdateJob()) UpdateOrder();
        Animate(Agent.velocity.magnitude / Mathf.Max(0.01f, Agent.speed));
    }

    // Peasants gather and build here; return true while a job runs.
    protected virtual bool UpdateJob() => false;

    void UpdateOrder()
    {
        switch (Order)
        {
            case OrderType.Move:
                Agent.isStopped = false;
                if (Arrived(orderPoint)) GoIdle();
                break;

            case OrderType.Attack:
                if (orderTarget == null || orderTarget.IsDead || orderTarget.team == Team || !orderTarget.isActiveAndEnabled) { GoIdle(); break; }
                Engage(orderTarget);
                break;

            case OrderType.AttackMove:
                Acquire();
                if (target != null) Engage(target);
                else
                {
                    Agent.isStopped = false;
                    SetDestination(orderPoint);
                    if (Marching && Blocked()) { var wall = BlockingStructure(); if (wall) { CommandAttack(wall); break; } }
                    if (Arrived(orderPoint)) GoIdle();
                }
                break;

            default: // Idle: defend the spot (marching units march on)
                if (Marching) { March(); break; }
                Acquire();
                if (target != null && (transform.position - anchor).Flat().magnitude > leash)
                    target = null; // gave up the chase
                if (target != null) Engage(target);
                else if ((transform.position - anchor).Flat().magnitude > 0.8f)
                {
                    Agent.isStopped = false;
                    SetDestination(anchor);
                }
                else Agent.isStopped = true;
                break;
        }
    }

    // No way through to the target (walls): the path ends short of it.
    float blockedFor;
    bool Blocked()
    {
        if (Agent.pathPending) return false;
        // a path to a building ends at its edge (the building is an obstacle):
        // only blocked when it ends well short of it
        bool partial = Agent.pathStatus != NavMeshPathStatus.PathComplete
                       && (Agent.pathEndPosition - orderPoint).Flat().magnitude > 9f;
        bool stuck = Agent.hasPath && Agent.velocity.sqrMagnitude < 0.04f && Agent.remainingDistance < 1.5f
                     && (transform.position - orderPoint).Flat().magnitude > 4f;
        blockedFor = partial || stuck ? blockedFor + Time.deltaTime : 0f;
        return blockedFor > 0.6f;
    }

    Health BlockingStructure()
    {
        blockedFor = 0f;
        // what is in the way: a wall or gate, failing that whatever stands there
        var team = GameLoop.Opponent(Team);
        return Health.Nearest(transform.position, team, 14f, structures: true, barriers: true)
            ?? Health.Nearest(transform.position, team, 14f, structures: true);
    }

    void Acquire()
    {
        retarget -= Time.deltaTime;
        if (retarget > 0f && target != null && !target.IsDead && target.team != Team) return;
        retarget = 0.35f;
        target = PickTarget();
    }

    // Nearest enemy unit within aggro range, else a building in range: towers,
    // production and the Haupthaus. Walls and gates only when they block the
    // way (UpdateOrder: Blocked); otherwise the unit walks round them.
    protected virtual Health PickTarget()
    {
        if (aggroRange <= 0f) return null;
        var enemyTeam = GameLoop.Opponent(Team);
        var t = Health.Nearest(transform.position, enemyTeam, aggroRange, structures: false);
        if (t != null) return t;
        return Health.Nearest(transform.position, enemyTeam, aggroRange, structures: true, barriers: false);
    }

    protected void Engage(Health t)
    {
        float dist = t.EdgeDistance(transform.position);
        if (dist <= attackRange)
        {
            Agent.isStopped = true;
            Face(t.transform.position);
            if (cooldown <= 0f)
            {
                cooldown = attackInterval;
                Attack(t);
            }
        }
        else
        {
            Agent.isStopped = false;
            repath -= Time.deltaTime;
            if (repath <= 0f || !Agent.hasPath)
            {
                repath = 0.3f;
                MoveToward(t, attackRange * 0.6f);
            }
        }
    }

    protected bool Arrived(Vector3 point)
    {
        if (Agent.pathPending) return false;
        float d = (transform.position - point).Flat().magnitude;
        return d < 0.5f || Agent.remainingDistance <= Agent.stoppingDistance + 0.3f || (d < 2.5f && Agent.velocity.sqrMagnitude < 0.01f && Agent.remainingDistance < 2.5f);
    }

    // Walk to just outside t's footprint, on the side facing us.
    protected void MoveToward(Health t, float extra)
    {
        Vector3 toMe = (transform.position - t.transform.position).Flat();
        if (toMe.sqrMagnitude < 0.01f) toMe = Vector3.right;
        Vector3 dest = t.transform.position + toMe.normalized * (t.radius + extra);
        SetDestination(dest, force: true);
    }

    protected void SetDestination(Vector3 point, bool force = false)
    {
        if (!Agent.isOnNavMesh) return;
        if (!force && (point - lastDest).sqrMagnitude < 0.04f && (Agent.hasPath || Agent.pathPending)) return;
        if (NavMesh.SamplePosition(point, out var hit, 4f, NavMesh.AllAreas)) point = hit.position;
        lastDest = point;
        Agent.isStopped = false;
        Agent.SetDestination(point);
    }

    protected void Face(Vector3 point)
    {
        Vector3 look = (point - transform.position).Flat();
        if (look.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), Time.deltaTime * 10f);
    }

    protected float DamageAgainst(Health t) => t.isStructure ? damage * structureDamageMultiplier : damage;

    protected virtual void Attack(Health t)
    {
        t.TakeDamage(DamageAgainst(t));
        Sfx.PlayAt("clank", transform.position, 0.45f);
        Say(attackLines);
        StartCoroutine(Lunge());
    }

    protected IEnumerator Lunge()
    {
        if (!body) yield break;
        yield return Ease.Tween(0.2f, k =>
        {
            if (body) body.localPosition += Vector3.forward * Mathf.Sin(k * Mathf.PI) * 0.05f;
        }, Ease.OutCubic, unscaled: false);
    }

    protected virtual void Animate(float speedN)
    {
        if (!body) return;
        phase += Time.deltaTime * Mathf.Lerp(1.2f, 3f, speedN);
        float s = Mathf.Sin(phase * 2f * Mathf.PI);
        body.localPosition = new Vector3(0f, bodyBaseY + Mathf.Abs(s) * 0.08f * speedN + Mathf.Sin(Time.time * 2.6f + phase) * 0.012f, 0f);
        body.localRotation = Quaternion.Euler(5f * speedN, 0f, s * 5f * speedN);
    }

    // Speak sparingly: only `chance` of the time and never twice within 4 s.
    public void Say(string[] lines, float? chance = null, bool force = false)
    {
        if (lines == null || lines.Length == 0) return;
        if (!force && (Time.time - lastSpoke < 4f || Random.value > (chance ?? lineChance))) return;
        lastSpoke = Time.time;
        Hud.Instance?.Say(transform, lines[Random.Range(0, lines.Length)], Palette.TeamColor(Team));
    }

    public void SayLine(string line)
    {
        lastSpoke = Time.time;
        Hud.Instance?.Say(transform, line, Palette.TeamColor(Team));
    }

    // Selected by the player: some units answer now and then.
    public virtual void OnSelected() { }

    protected virtual void Die()
    {
        Fx.Instance?.Burst(transform.position + Vector3.up * 0.6f, Palette.TeamColor(Team), 12, 3.5f);
        Fx.Instance?.Dust(transform.position, 0.6f);
        Sfx.PlayAt("pop", transform.position, 0.5f);
        GameLoop.Instance?.OnUnitKilled(this);
        Destroy(gameObject);
    }
}
