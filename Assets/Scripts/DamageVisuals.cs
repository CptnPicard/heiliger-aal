using UnityEngine;

// Damaged buildings smoke and then burn. Chimneys always smoke a little.
[RequireComponent(typeof(Health))]
public class DamageVisuals : MonoBehaviour
{
    public ParticleSystem smoke;
    public ParticleSystem fire;
    public ParticleSystem chimney;
    public float smokeBelow = 0.65f;
    public float fireBelow = 0.35f;

    Health health;

    void Awake()
    {
        health = GetComponent<Health>();
    }

    void Update()
    {
        float f = health.IsDead ? 0f : health.Fraction;
        SetRate(smoke, f < smokeBelow ? Mathf.Lerp(14f, 3f, f / smokeBelow) : 0f);
        SetRate(fire, f < fireBelow && !health.IsDead ? Mathf.Lerp(26f, 6f, f / fireBelow) : 0f);
        SetRate(chimney, health.IsDead ? 0f : 2.5f);
    }

    static void SetRate(ParticleSystem ps, float rate)
    {
        if (!ps) return;
        var e = ps.emission;
        e.rateOverTime = rate;
        if (rate > 0f && !ps.isPlaying) ps.Play();
    }
}
