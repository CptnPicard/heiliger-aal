using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Pool;

// Pooled visual feedback: bursts, blood, dust, golden rays, flash, camera shake,
// homing bolts (hero) and lobbed projectiles (grenades, boulders, cows).
public class Fx : MonoBehaviour
{
    public static Fx Instance { get; private set; }

    [Header("Tunables")]
    public float shakeForce = 0.35f;
    public float clickMarkerSize = 0.6f;
    public float bloodStainSeconds = 5f;

    [Header("Particle systems (emitted on demand)")]
    public ParticleSystem burst;
    public ParticleSystem dust;
    public ParticleSystem rays;
    public ParticleSystem motes;

    [Header("References")]
    public CinemachineImpulseSource impulse;
    public Light flashLight;
    public Projectile projectileTemplate;
    public Lobbed lobTemplate;
    public Renderer bloodSplatTemplate;
    public Transform clickMarker;

    ObjectPool<Projectile> projectiles;
    ObjectPool<Lobbed> lobs;
    ObjectPool<Renderer> splats;
    float markerTime = 99f;
    MaterialPropertyBlock mpb;

    void Awake()
    {
        Instance = this;
        projectiles = new ObjectPool<Projectile>(
            () => Instantiate(projectileTemplate, transform),
            p => p.gameObject.SetActive(true),
            p => p.gameObject.SetActive(false),
            p => { if (p) Destroy(p.gameObject); },
            false, 24, 128);
        lobs = new ObjectPool<Lobbed>(
            () => Instantiate(lobTemplate, transform),
            p => p.gameObject.SetActive(true),
            p => p.gameObject.SetActive(false),
            p => { if (p) Destroy(p.gameObject); },
            false, 8, 64);
        splats = new ObjectPool<Renderer>(
            () => Instantiate(bloodSplatTemplate, transform),
            r => r.gameObject.SetActive(true),
            r => r.gameObject.SetActive(false),
            r => { if (r) Destroy(r.gameObject); },
            false, 16, 48);
        if (flashLight) flashLight.intensity = 0f;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!clickMarker) return;
        markerTime += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(markerTime / 0.45f);
        clickMarker.gameObject.SetActive(t < 1f);
        clickMarker.localScale = Vector3.one * clickMarkerSize * Mathf.Lerp(1.4f, 0.4f, Ease.OutCubic(t));
    }

    // ---------------------------------------------------------------- particles
    public void Burst(Vector3 pos, Color color, int count, float speed = 3f, float size = 0.25f)
    {
        if (!burst) return;
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            ep.position = pos;
            ep.velocity = UnityEngine.Random.onUnitSphere * speed + Vector3.up * speed * 0.6f;
            ep.startColor = Color.Lerp(color, Palette.AllyLight, UnityEngine.Random.value * 0.2f);
            ep.startSize = size * UnityEngine.Random.Range(0.7f, 1.3f);
            ep.startLifetime = UnityEngine.Random.Range(0.35f, 0.7f);
            burst.Emit(ep, 1);
        }
    }

    public void Blood(Vector3 pos, int count) => Burst(pos, Palette.Blood, count, 3.2f, 0.18f);

    public void Dust(Vector3 pos, float scale)
    {
        if (!dust) return;
        var ep = new ParticleSystem.EmitParams();
        int n = Mathf.RoundToInt(6 + 8 * scale);
        for (int i = 0; i < n; i++)
        {
            Vector2 c = UnityEngine.Random.insideUnitCircle;
            ep.position = pos + new Vector3(c.x, 0.2f, c.y) * scale * 0.6f;
            ep.velocity = new Vector3(c.x, 0.4f, c.y) * (1.2f + scale * 0.6f);
            ep.startSize = UnityEngine.Random.Range(0.6f, 1.1f) * (0.6f + scale * 0.35f);
            ep.startLifetime = UnityEngine.Random.Range(0.6f, 1.2f);
            ep.startColor = Color.Lerp(Palette.Lane, Palette.AllyLight, UnityEngine.Random.value * 0.4f);
            dust.Emit(ep, 1);
        }
    }

    // Golden halo of rays (Holy Grenade) and a ring of sparks (conversion).
    void Rays(Vector3 pos, int count, float speed, float size, float upward)
    {
        if (!rays) return;
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / count;
            ep.position = pos + Vector3.up * 0.3f;
            ep.velocity = new Vector3(Mathf.Cos(a), upward, Mathf.Sin(a)) * speed;
            ep.startSize = size;
            ep.startLifetime = 0.55f;
            ep.startColor = Palette.Gold;
            rays.Emit(ep, 1);
        }
    }

    public void HolyBlast(Vector3 pos, float radius)
    {
        Rays(pos, 28, radius * 3.2f, 0.35f, 0.15f);
        Rays(pos, 12, radius * 2.2f, 0.25f, 1.4f);
        Burst(pos + Vector3.up * 0.5f, Palette.Gold, 30, 6f, 0.3f);
        Burst(pos + Vector3.up * 0.5f, Palette.SunWarm, 16, 4f, 0.45f);
        Dust(pos, radius);
        Flash(pos, 18f);
        Shake(1.4f);
        Sfx.PlayAt("boom", pos, 1f, 0.05f);
    }

    public void Impact(Vector3 pos, float radius, bool cow)
    {
        Dust(pos, radius * 1.2f);
        Burst(pos + Vector3.up * 0.3f, cow ? Palette.Snow : Palette.Stone, 16, 4.5f, 0.3f);
        Shake(0.6f);
        Sfx.PlayAt(cow ? "moo" : "thud", pos, 0.8f);
        if (cow) Hud.Instance?.FloatText(pos + Vector3.up * 1.5f, "MUH!", Palette.Snow);
    }

    public void GoldRing(Vector3 pos)
    {
        Rays(pos + Vector3.up * 0.5f, 20, 3.5f, 0.18f, 0.6f);
        Burst(pos + Vector3.up * 1.2f, Palette.Gold, 12, 2f, 0.2f);
    }

    public void BloodSplat(Vector3 pos)
    {
        if (!bloodSplatTemplate) return;
        var r = splats.Get();
        r.transform.position = new Vector3(pos.x, 0.03f, pos.z) + UnityEngine.Random.insideUnitSphere.Flat() * 0.3f;
        r.transform.rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        float s = UnityEngine.Random.Range(0.6f, 1.1f);
        r.transform.localScale = new Vector3(s, 0.01f, s * UnityEngine.Random.Range(0.6f, 1f));
        StartCoroutine(FadeSplat(r));
    }

    IEnumerator FadeSplat(Renderer r)
    {
        mpb ??= new MaterialPropertyBlock();
        float t = 0f;
        while (t < bloodStainSeconds)
        {
            t += Time.deltaTime;
            float a = 0.85f * (1f - Mathf.Clamp01((t - bloodStainSeconds * 0.6f) / (bloodStainSeconds * 0.4f)));
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_Color", Palette.WithAlpha(Palette.Blood, a));
            r.SetPropertyBlock(mpb);
            yield return null;
        }
        splats.Release(r);
    }

    void Flash(Vector3 pos, float intensity)
    {
        if (!flashLight) return;
        flashLight.transform.position = pos + Vector3.up * 2f;
        StartCoroutine(Ease.Tween(0.35f, k => flashLight.intensity = intensity * (1f - k), Ease.OutCubic, unscaled: false));
    }

    public void Shake(float scale = 1f)
    {
        if (impulse) impulse.GenerateImpulseWithForce(shakeForce * scale);
    }

    public void MarkClick(Vector3 pos)
    {
        if (!clickMarker) return;
        clickMarker.position = pos + Vector3.up * 0.06f;
        markerTime = 0f;
    }

    // ---------------------------------------------------------------- projectiles
    public void Fire(Vector3 from, Health target, float damage, Color color, bool byHero = false)
    {
        var p = projectiles.Get();
        p.Launch(from, target, damage, color, projectiles, byHero);
    }

    public void Lob(Vector3 from, Vector3 to, float flight, float arc, LobKind kind, Action<Vector3> onLand)
    {
        var l = lobs.Get();
        l.Launch(from, to, flight, arc, kind, onLand, lobs);
    }

    static readonly List<Health> hits = new List<Health>();

    // Damages every living thing of `victims` within radius (structures by their edge).
    public static void AreaDamage(Vector3 pos, float radius, Team victims, float damage, float structureMultiplier, bool byHero = false, bool siege = false)
    {
        hits.Clear();
        foreach (var h in Health.All)
            if (h.team == victims && !h.IsDead && h.EdgeDistance(pos) <= radius) hits.Add(h);
        foreach (var h in hits)
        {
            float falloff = Mathf.Lerp(1f, 0.5f, h.EdgeDistance(pos) / Mathf.Max(0.01f, radius));
            h.TakeDamage(damage * falloff * (h.isStructure ? structureMultiplier : 1f), byHero, siege);
        }
    }
}
