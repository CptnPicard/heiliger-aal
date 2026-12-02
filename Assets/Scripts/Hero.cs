using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// The player's hero: walks where you right-click (NavMeshAgent), shoots the
// nearest bot minion in range, picks up gold crystals, respawns at the base.
// Motion is procedural: gait bob, limb swing, lean, idle breathing.
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
public class Hero : MonoBehaviour
{
    [Header("Combat")]
    public float attackRange = 7f;
    public float attackInterval = 0.55f;
    public float damage = 14f;
    public float respawnSeconds = 4f;

    [Header("Rig (primitive parts)")]
    public Transform body;
    public Transform legL, legR, armL, armR, crest, cape;

    [Header("Motion tunables")]
    public float stepFreq = 2.6f;
    public float bobAmp = 0.08f;
    public float swingDeg = 32f;
    public float leanDeg = 8f;

    public NavMeshAgent Agent { get; private set; }
    public Health Health { get; private set; }
    public Vector3 SpawnPoint { get; set; }

    float cooldown;
    float gaitAmp;
    float phase;
    float lean;
    Vector3 lastVel;
    float crestLag;
    bool dead;

    void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        Health = GetComponent<Health>();
        Health.Died += _ => StartCoroutine(Respawn());
        Health.Damaged += (_, __) => Hud.Instance?.FlashHeroHit();
        SpawnPoint = transform.position;
    }

    public void MoveTo(Vector3 point)
    {
        if (dead || !Agent.isOnNavMesh) return;
        Agent.SetDestination(point);
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        bool running = loop != null && loop.State == RunState.Running;
        Agent.isStopped = !running || dead;

        if (running && !dead)
        {
            cooldown -= Time.deltaTime;
            if (cooldown <= 0f)
            {
                var target = Health.Nearest(transform.position, Team.Enemy, attackRange);
                if (target != null)
                {
                    cooldown = attackInterval;
                    Fx.Instance?.Fire(transform.position + Vector3.up * 1.3f + transform.forward * 0.4f, target, damage, Palette.AllyLight);
                    Sfx.Play("shoot", 0.4f);
                    if (armR) StartCoroutine(Recoil());
                }
            }
        }
        Animate();
    }

    void Animate()
    {
        float speedN = Agent.velocity.magnitude / Mathf.Max(0.01f, Agent.speed);
        gaitAmp = Mathf.MoveTowards(gaitAmp, speedN, Time.deltaTime / 0.3f);
        phase += Time.deltaTime * stepFreq * Mathf.Lerp(0.6f, 1f, speedN);
        float s = Mathf.Sin(phase * 2f * Mathf.PI);

        Vector3 accel = (Agent.velocity - lastVel) / Mathf.Max(Time.deltaTime, 0.0001f);
        lastVel = Agent.velocity;
        float forwardAccel = Vector3.Dot(accel, transform.forward);
        lean = Mathf.Lerp(lean, Mathf.Clamp(forwardAccel * 0.6f + gaitAmp * leanDeg, -leanDeg, leanDeg * 1.5f), Time.deltaTime * 6f);

        if (body)
        {
            float breathe = Mathf.Sin(Time.time * Mathf.PI) * 0.025f * (1f - gaitAmp);
            body.localPosition = new Vector3(0f, 0.95f + Mathf.Abs(s) * bobAmp * gaitAmp + breathe, 0f);
            body.localRotation = Quaternion.Euler(lean, 0f, Mathf.Sin(phase * Mathf.PI) * 2.5f * gaitAmp);
        }
        float swing = s * swingDeg * gaitAmp;
        if (legL) legL.localRotation = Quaternion.Euler(swing, 0f, 2f);
        if (legR) legR.localRotation = Quaternion.Euler(-swing, 0f, -2f);
        if (armL) armL.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, 10f);
        if (crest)
        {
            crestLag = Mathf.Lerp(crestLag, -lean * 1.5f - gaitAmp * 6f, Time.deltaTime * 8f);
            crest.localRotation = Quaternion.Euler(crestLag, 0f, 0f);
        }
        if (cape) cape.localRotation = Quaternion.Euler(8f + gaitAmp * 22f + Mathf.Sin(Time.time * 2.1f) * 3f, 0f, 0f);
    }

    IEnumerator Recoil()
    {
        yield return Ease.Tween(0.18f, t => armR.localRotation = Quaternion.Euler(-70f * Mathf.Sin(t * Mathf.PI), 0f, -10f), Ease.OutCubic, unscaled: false);
    }

    IEnumerator Respawn()
    {
        dead = true;
        Fx.Instance?.Burst(transform.position + Vector3.up, Palette.Ally, 24, 4f);
        Sfx.PlayAt("pop", transform.position, 0.8f);
        Hud.Instance?.SetHeroDown(true, respawnSeconds);
        if (body) body.gameObject.SetActive(false);
        Agent.ResetPath();
        yield return new WaitForSeconds(respawnSeconds);
        Agent.Warp(SpawnPoint);
        Health.ResetHealth();
        if (body) body.gameObject.SetActive(true);
        Fx.Instance?.Burst(transform.position + Vector3.up, Palette.Gold, 16, 3f);
        Hud.Instance?.SetHeroDown(false, 0f);
        dead = false;
    }
}
