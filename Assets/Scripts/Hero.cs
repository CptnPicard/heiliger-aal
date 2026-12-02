using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// The player's hero: walks where you click (NavMeshAgent), attacks the enemy you
// click (walks into range, then shoots until it falls or you give a new order),
// respawns at the base. Ability: the Holy Hand Grenade, thrown on command with a
// cooldown, after counting "Eins! Zwei! Fünf! Äh … DREI!".
// Motion is procedural: gait bob, limb swing, lean, idle breathing.
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
public class Hero : MonoBehaviour
{
    [Header("Angriff (nur auf Befehl)")]
    public float attackRange = 6f;
    public float attackInterval = 0.75f;
    public float damage = 15f;

    [Header("Heilige Handgranate")]
    public float grenadeCooldown = 10f;
    public float grenadeRange = 14f;
    public float grenadeDamage = 95f;
    public float grenadeRadius = 4f;
    public float grenadeStructureMult = 1.2f;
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

    static readonly string[] countLines = { "Eins!", "Zwei!", "Fünf!", "Äh … DREI!" };
    float grenadeReadyAt;
    float cooldown, repath;
    public Health AttackTarget { get; private set; }
    public bool Throwing { get; private set; }
    public bool IsDead => dead;
    public float GrenadeCooldownLeft => Mathf.Max(0f, grenadeReadyAt - Time.time);
    public bool GrenadeReady => !dead && !Throwing && GrenadeCooldownLeft <= 0f;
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
        if (dead || Throwing || !Agent.isOnNavMesh) return;
        AttackTarget = null;
        Agent.SetDestination(point);
    }

    public void Attack(Health t)
    {
        if (dead || t == null || t.IsDead || t.team != Team.Enemy) return;
        AttackTarget = t;
        repath = 0f;
    }

    void UpdateAttack()
    {
        cooldown -= Time.deltaTime;
        var t = AttackTarget;
        if (t == null) return;
        if (t.IsDead || t.team != Team.Enemy || !t.isActiveAndEnabled) { AttackTarget = null; return; }
        if (Throwing) return;
        float d = t.EdgeDistance(transform.position);
        if (d > attackRange)
        {
            repath -= Time.deltaTime;
            if (repath <= 0f && Agent.isOnNavMesh) { repath = 0.2f; Agent.SetDestination(t.transform.position); }
            return;
        }
        if (Agent.hasPath) Agent.ResetPath();
        Vector3 look = t.transform.position - transform.position; look.y = 0f;
        if (look.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), Time.deltaTime * 14f);
        if (cooldown <= 0f)
        {
            cooldown = attackInterval;
            Fx.Instance?.Fire(transform.position + Vector3.up * 1.3f + transform.forward * 0.4f, t, damage, Palette.AllyLight, byHero: true);
            Sfx.PlayAt("shoot", transform.position, 0.45f);
            if (armR) StartCoroutine(Recoil());
        }
    }

    IEnumerator Recoil()
    {
        yield return Ease.Tween(0.18f, k => { if (armR && !Throwing) armR.localRotation = Quaternion.Euler(-70f * Mathf.Sin(k * Mathf.PI), 0f, -10f); }, Ease.OutCubic, unscaled: false);
    }

    // Keeps the aim point within throwing range, in the direction of the click.
    public Vector3 ClampAim(Vector3 p)
    {
        Vector3 d = p - transform.position; d.y = 0f;
        if (d.magnitude > grenadeRange) d = d.normalized * grenadeRange;
        Vector3 r = transform.position + d; r.y = p.y;
        return r;
    }

    public bool ThrowGrenade(Vector3 aim)
    {
        var loop = GameLoop.Instance;
        if (!GrenadeReady || loop == null || loop.State != RunState.Running) return false;
        StartCoroutine(GrenadeRitual(ClampAim(aim)));
        return true;
    }

    public void ResetGrenade() { grenadeReadyAt = 0f; }

    IEnumerator GrenadeRitual(Vector3 aim)
    {
        Throwing = true;
        if (Agent.isOnNavMesh) Agent.ResetPath();
        Vector3 look = aim - transform.position; look.y = 0f;
        if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look);

        Quaternion rest = armR ? armR.localRotation : Quaternion.identity;
        Quaternion raised = Quaternion.Euler(-165f, 0f, -10f);
        if (armR) yield return Ease.Tween(0.25f, k => { if (armR) armR.localRotation = Quaternion.Slerp(rest, raised, k); }, Ease.OutCubic, unscaled: false);
        Sfx.PlayAt("choir", transform.position, 0.5f, 0f);

        foreach (var line in countLines)
        {
            if (dead) break;
            Hud.Instance?.Say(transform, line, Palette.Ally);
            yield return new WaitForSeconds(line.Length > 6 ? 0.7f : 0.42f);
        }
        if (dead)
        {
            if (armR) armR.localRotation = rest;
            Throwing = false;
            yield break;
        }

        Quaternion thrown = Quaternion.Euler(35f, 0f, -10f);
        if (armR) yield return Ease.Tween(0.12f, k => { if (armR) armR.localRotation = Quaternion.Slerp(raised, thrown, k); }, x => x, unscaled: false);
        Sfx.PlayAt("whiz", transform.position, 0.5f);
        Vector3 from = (armR ? armR.position : transform.position) + Vector3.up * 0.9f;
        float dmg = grenadeDamage, radius = grenadeRadius, mult = grenadeStructureMult;
        float flight = Mathf.Clamp(Vector3.Distance(from, aim) / 12f, 0.6f, 1.2f);
        Fx.Instance?.Lob(from, aim, flight, 5f, LobKind.Grenade, landed =>
        {
            Fx.Instance.HolyBlast(landed, radius);
            Fx.AreaDamage(landed, radius, Team.Enemy, dmg, mult, byHero: true);
        });
        grenadeReadyAt = Time.time + grenadeCooldown;
        Throwing = false;
        if (armR) yield return Ease.Tween(0.3f, k => { if (armR) armR.localRotation = Quaternion.Slerp(thrown, rest, k); }, Ease.OutCubic, unscaled: false);
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        bool running = loop != null && loop.State == RunState.Running;
        Agent.isStopped = !running || dead || Throwing;
        if (running && !dead) UpdateAttack();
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

    IEnumerator Respawn()
    {
        dead = true;
        AttackTarget = null;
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
