using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum Team { Ally, Enemy }

// Hit points for anything that can be attacked: units, buildings, towers, Haupthaus.
public class Health : MonoBehaviour
{
    public Team team;
    public float max = 100f;
    [Tooltip("Rough footprint radius, so melee range is measured to the edge, not the center.")]
    public float radius = 0.5f;
    [Tooltip("Buildings and castles. Units prefer units, then march on structures.")]
    public bool isStructure;
    [Tooltip("Share of damage taken from anything but siege (catapults). Towers: ~0.08.")]
    public float nonSiegeFactor = 1f;
    [Tooltip("Optional transform that punches on hit (defaults to this one).")]
    public Transform punchTarget;

    public float Current { get; private set; }
    public bool IsDead => Current <= 0f;
    public float Fraction => max > 0f ? Current / max : 0f;

    public event Action<Health, float> Damaged;
    public event Action<Health> Died;
    public event Action<Health> TeamChanged;

    public static readonly List<Health> All = new List<Health>();

    // A wall or a gate: only in the way, not worth attacking while there is a
    // way round it.
    public bool Barrier
    {
        get
        {
            if (barrier < 0)
            {
                var b = GetComponent<Building>();
                barrier = b && b.Def != null && (b.Def.kind == BuildingKind.Wall || b.Def.kind == BuildingKind.Gate) ? 1 : 0;
            }
            return barrier == 1;
        }
    }
    int barrier = -1;

    Vector3 baseScale;
    Coroutine punch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    void Awake()
    {
        Current = max;
        if (punchTarget == null) punchTarget = transform;
        baseScale = punchTarget.localScale;
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public void ResetHealth()
    {
        Current = max;
        if (punchTarget) punchTarget.localScale = baseScale;
    }

    // Construction: a building grows its hit points as it goes up.
    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;
        Current = Mathf.Min(max, Current + amount);
    }

    public void SetCurrent(float value) => Current = Mathf.Clamp(value, 0.01f, max);

    public void SetMax(float value)
    {
        max = value;
        Current = value;
    }

    public void SetTeam(Team t)
    {
        if (team == t) return;
        team = t;
        TeamChanged?.Invoke(this);
    }

    // siege: catapult damage, which ignores nonSiegeFactor. byHero is unused (kept
    // for the projectile API).
    public void TakeDamage(float amount, bool byHero = false, bool siege = false)
    {
        if (IsDead || amount <= 0f) return;
        if (!siege) amount *= nonSiegeFactor;
        Current = Mathf.Max(0f, Current - amount);
        Damaged?.Invoke(this, amount);
        if (isActiveAndEnabled && punchTarget)
        {
            if (punch != null) StopCoroutine(punch);
            punch = StartCoroutine(Punch());
        }
        if (Current <= 0f) Died?.Invoke(this);
    }

    IEnumerator Punch()
    {
        var target = punchTarget;
        float k0 = isStructure ? 0.04f : 0.16f;
        yield return Ease.Tween(0.14f, t =>
        {
            float k = 1f + k0 * Mathf.Sin(t * Mathf.PI);
            if (target) target.localScale = baseScale * k;
        }, Ease.OutCubic, unscaled: false);
        punch = null;
    }

    public float EdgeDistance(Vector3 from)
    {
        Vector3 d = transform.position - from;
        d.y = 0f;
        return Mathf.Max(0f, d.magnitude - radius);
    }

    // Nearest living target of `team` within range. structures: null = any, true/false = only that kind.
    // barriers: null = any, false = no walls or gates, true = only walls and gates
    public static Health Nearest(Vector3 from, Team team, float range, bool? structures = null, Health exclude = null, bool? barriers = null)
    {
        Health best = null;
        float bestD = range;
        foreach (var h in All)
        {
            if (h.team != team || h.IsDead || h == exclude) continue;
            if (structures.HasValue && h.isStructure != structures.Value) continue;
            if (barriers.HasValue && h.isStructure && h.Barrier != barriers.Value) continue;
            float d = h.EdgeDistance(from);
            if (d <= bestD) { bestD = d; best = h; }
        }
        return best;
    }
}
