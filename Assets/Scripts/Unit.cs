using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum UnitKind { Rabbit, BlackKnight, Rider, Monk, Catapult, Prophet }

// Base for every troop: walks the lane toward the enemy castle, fights enemy
// units on the way, then enemy buildings. Subclasses change the attack and motion.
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

    protected Health target;
    protected float cooldown;
    protected float phase;
    protected bool busy;   // a scripted attack (monk ritual, prophet prayer) is running
    float retarget;
    float lastSpoke = -99f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    protected virtual void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        Health = GetComponent<Health>();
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
    }

    protected virtual void OnTeamChanged()
    {
        if (tint) tint.Apply(Team);
        target = null;
        retarget = 0f;
        if (Agent.isOnNavMesh) Agent.ResetPath();
    }

    protected virtual void Update()
    {
        var loop = GameLoop.Instance;
        bool running = loop != null && loop.State == RunState.Running;
        if (!running || !Agent.isOnNavMesh || Health.IsDead)
        {
            if (Agent.isOnNavMesh) Agent.isStopped = true;
            Animate(0f);
            return;
        }
        if (busy)
        {
            Agent.isStopped = true;
            Animate(0f);
            return;
        }

        retarget -= Time.deltaTime;
        bool repath = false;
        if (retarget <= 0f || target == null || target.IsDead || target.team == Team)
        {
            retarget = 0.35f;
            var newTarget = PickTarget();
            repath = newTarget != target;
            target = newTarget;
        }
        if (target == null) { Agent.isStopped = true; Animate(0f); return; }

        float dist = target.EdgeDistance(transform.position);
        cooldown -= Time.deltaTime;
        if (dist <= attackRange)
        {
            Agent.isStopped = true;
            Face(target.transform.position);
            if (cooldown <= 0f)
            {
                cooldown = attackInterval;
                Attack(target);
            }
        }
        else
        {
            Agent.isStopped = false;
            if (repath || (!Agent.hasPath && !Agent.pathPending)) MoveToward(target);
        }
        Animate(Agent.velocity.magnitude / Mathf.Max(0.01f, Agent.speed));
    }

    protected virtual Health PickTarget()
    {
        var enemyTeam = GameLoop.Opponent(Team);
        var t = Health.Nearest(transform.position, enemyTeam, aggroRange, structures: false);
        if (t != null) return t;
        // nearest enemy structure within reach, else march on the enemy castle
        t = Health.Nearest(transform.position, enemyTeam, aggroRange * 1.5f, structures: true);
        if (t != null) return t;
        var castle = GameLoop.Instance.CastleOf(enemyTeam);
        return castle ? castle.Health : null;
    }

    protected void MoveToward(Health t)
    {
        Vector3 toMe = transform.position - t.transform.position;
        toMe.y = 0f;
        if (toMe.sqrMagnitude < 0.01f) toMe = Vector3.right;
        Vector3 dest = t.transform.position + toMe.normalized * (t.radius + attackRange * 0.6f);
        if (NavMesh.SamplePosition(dest, out var hit, 3f, NavMesh.AllAreas)) dest = hit.position;
        Agent.SetDestination(dest);
    }

    protected void Face(Vector3 point)
    {
        Vector3 look = point - transform.position;
        look.y = 0f;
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

    protected virtual void Die()
    {
        Fx.Instance?.Burst(transform.position + Vector3.up * 0.6f, Palette.TeamColor(Team), 12, 3.5f);
        Fx.Instance?.Dust(transform.position, 0.6f);
        Sfx.PlayAt("pop", transform.position, 0.5f);
        GameLoop.Instance?.OnUnitKilled(this);
        Destroy(gameObject);
    }
}
