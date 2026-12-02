using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum Team { Ally, Enemy }

// Hit points for anything that can be attacked: hero, minions, towers, the base.
public class Health : MonoBehaviour
{
    public Team team;
    public float max = 100f;
    [Tooltip("Rough footprint radius, so melee range is measured to the edge, not the center.")]
    public float radius = 0.5f;
    [Tooltip("Optional transform that punches on hit (defaults to this one).")]
    public Transform punchTarget;

    public float Current { get; private set; }
    public bool IsDead => Current <= 0f;
    public float Fraction => max > 0f ? Current / max : 0f;

    public event Action<Health, float> Damaged;
    public event Action<Health> Died;

    public static readonly List<Health> All = new List<Health>();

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
        punchTarget.localScale = baseScale;
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;
        Current = Mathf.Max(0f, Current - amount);
        Damaged?.Invoke(this, amount);
        if (isActiveAndEnabled)
        {
            if (punch != null) StopCoroutine(punch);
            punch = StartCoroutine(Punch());
        }
        if (Current <= 0f) Died?.Invoke(this);
    }

    IEnumerator Punch()
    {
        var target = punchTarget;
        yield return Ease.Tween(0.14f, t =>
        {
            float k = 1f + 0.16f * Mathf.Sin(t * Mathf.PI);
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

    public static Health Nearest(Vector3 from, Team team, float range)
    {
        Health best = null;
        float bestD = range;
        foreach (var h in All)
        {
            if (h.team != team || h.IsDead) continue;
            float d = h.EdgeDistance(from);
            if (d <= bestD) { bestD = d; best = h; }
        }
        return best;
    }
}
