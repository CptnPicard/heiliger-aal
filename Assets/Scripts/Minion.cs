using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// A bot minion: walks the lane toward your base and attacks whatever ally is
// closest on the way (hero, tower), otherwise the base itself.
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
public class Minion : MonoBehaviour
{
    public float damage = 6f;
    public float attackInterval = 1f;
    public float attackReach = 1.2f;
    public float aggroRange = 4.5f;

    [Header("Rig")]
    public Transform body;
    public Transform hornL, hornR;

    NavMeshAgent agent;
    Health health;
    Health target;
    float cooldown;
    float retarget;
    float phase;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<Health>();
        health.Died += OnDied;
        phase = Random.value * 10f;
    }

    public void Init(float hpScale)
    {
        health.max *= hpScale;
        health.ResetHealth();
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running || !agent.isOnNavMesh)
        {
            if (agent.isOnNavMesh) agent.isStopped = true;
            Animate(0f);
            return;
        }

        retarget -= Time.deltaTime;
        bool repath = false;
        if (retarget <= 0f || target == null || target.IsDead)
        {
            retarget = 0.3f;
            target = Health.Nearest(transform.position, Team.Ally, aggroRange);
            if (target == null && loop.playerBase) target = loop.playerBase.Health;
            repath = true;
        }
        if (target == null) { agent.isStopped = true; Animate(0f); return; }

        float dist = target.EdgeDistance(transform.position);
        if (dist <= attackReach)
        {
            agent.isStopped = true;
            Vector3 look = target.transform.position - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), Time.deltaTime * 10f);
            cooldown -= Time.deltaTime;
            if (cooldown <= 0f)
            {
                cooldown = attackInterval;
                StartCoroutine(Lunge());
                target.TakeDamage(damage);
            }
        }
        else
        {
            agent.isStopped = false;
            // Path only on retarget, never every frame: repathing each frame stalls the agent.
            if (repath || (!agent.hasPath && !agent.pathPending))
            {
                // Aim at the target's near edge, not its center (the base center is inside its obstacle).
                Vector3 toMe = transform.position - target.transform.position;
                toMe.y = 0f;
                Vector3 dest = target.transform.position + toMe.normalized * (target.radius + 0.6f);
                if (NavMesh.SamplePosition(dest, out var hit, 2f, NavMesh.AllAreas)) dest = hit.position;
                agent.SetDestination(dest);
            }
        }
        Animate(agent.velocity.magnitude / Mathf.Max(0.01f, agent.speed));
    }

    void Animate(float speedN)
    {
        if (!body) return;
        phase += Time.deltaTime * Mathf.Lerp(1.2f, 3.4f, speedN);
        float s = Mathf.Sin(phase * 2f * Mathf.PI);
        body.localPosition = new Vector3(0f, 0.55f + Mathf.Abs(s) * 0.12f * speedN + Mathf.Sin(Time.time * 3f + phase) * 0.015f, 0f);
        body.localRotation = Quaternion.Euler(6f * speedN, 0f, s * 9f * speedN);
        if (hornL) hornL.localRotation = Quaternion.Euler(0f, 0f, 25f + s * 6f);
        if (hornR) hornR.localRotation = Quaternion.Euler(0f, 0f, -25f - s * 6f);
    }

    IEnumerator Lunge()
    {
        if (!body) yield break;
        yield return Ease.Tween(0.2f, t =>
        {
            if (body) body.localPosition += Vector3.forward * Mathf.Sin(t * Mathf.PI) * 0.04f;
        }, Ease.OutCubic, unscaled: false);
    }

    void OnDied(Health h)
    {
        Fx.Instance?.Burst(transform.position + Vector3.up * 0.6f, Palette.Enemy, 12, 3.5f);
        Sfx.Play("pop", 0.6f);
        GameLoop.Instance?.OnMinionKilled(this);
        Destroy(gameObject);
    }
}
