using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Pool;

// Pooled visual feedback: one burst ParticleSystem (Emit), camera shake through
// Cinemachine Impulse, and a projectile pool.
public class Fx : MonoBehaviour
{
    public static Fx Instance { get; private set; }

    [Header("Tunables")]
    public float shakeForce = 0.35f;
    public float clickMarkerSize = 0.6f;

    [Header("References")]
    public ParticleSystem burst;
    public ParticleSystem motes;
    public CinemachineImpulseSource impulse;
    public Projectile projectileTemplate;
    public Transform clickMarker;

    ObjectPool<Projectile> projectiles;
    float markerTime = 99f;

    void Awake()
    {
        Instance = this;
        projectiles = new ObjectPool<Projectile>(
            () => { var p = Instantiate(projectileTemplate, transform); return p; },
            p => p.gameObject.SetActive(true),
            p => p.gameObject.SetActive(false),
            p => { if (p) Destroy(p.gameObject); },
            collectionCheck: false, defaultCapacity: 24, maxSize: 128);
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

    public void Burst(Vector3 pos, Color color, int count, float speed = 3f, float size = 0.25f)
    {
        if (!burst) return;
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            ep.position = pos;
            ep.velocity = Random.onUnitSphere * speed + Vector3.up * speed * 0.6f;
            ep.startColor = Color.Lerp(color, Palette.AllyLight, Random.value * 0.25f);
            ep.startSize = size * Random.Range(0.7f, 1.3f);
            ep.startLifetime = Random.Range(0.35f, 0.7f);
            burst.Emit(ep, 1);
        }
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

    public void Fire(Vector3 from, Health target, float damage, Color color)
    {
        var p = projectiles.Get();
        p.Launch(from, target, damage, color, projectiles);
    }
}
