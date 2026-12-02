using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Defence tower in front of a castle (two per side). Hits hard, prefers the
// player's hero when he is in range, otherwise the nearest enemy unit. Only
// catapults really hurt it (Health.nonSiegeFactor). The French towers jeer at
// the hero now and then, in their own words.
[RequireComponent(typeof(Health))]
public class Tower : MonoBehaviour
{
    public Transform firePoint;
    public Transform visual;
    public Transform[] banners;
    public float range = 10f;
    public float interval = 1.7f;
    public float damageVsHero = 22f;
    public float damageVsUnits = 30f;
    [Range(0f, 1f)] public float tauntChance = 0.33f;

    static readonly string[] taunts =
    {
        "Allez! Zurück nach England mit dir!",
        "Wir 'aben schon einen Aal, merci!",
        "Eure Kokosnüsse machen uns keine Angst!",
        "Isch zähle bis drei … oder fünf!",
        "Geh weg, sonst werfen wir die Kuh!",
    };

    public Health Health { get; private set; }
    float cooldown, lastTaunt = -99f, lastHitFx;

    void Awake()
    {
        Health = GetComponent<Health>();
        Health.Damaged += (_, __) =>
        {
            if (Time.time - lastHitFx < 0.35f) return;
            lastHitFx = Time.time;
            Sfx.PlayAt("stonehit", transform.position, 0.45f);
            Fx.Instance?.Dust(transform.position + Vector3.up * 1.5f, 0.8f);
        };
        Health.Died += _ => StartCoroutine(Fall());
    }

    void Update()
    {
        if (banners != null)
            for (int i = 0; i < banners.Length; i++)
                if (banners[i])
                {
                    float w = Mathf.Sin(Time.time * 2.6f + i * 1.7f + transform.position.x);
                    banners[i].localRotation = Quaternion.Euler(0f, w * 14f, w * 3f);
                }

        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running || Health.IsDead) return;
        cooldown -= Time.deltaTime;
        if (cooldown > 0f) return;

        var foe = GameLoop.Opponent(Health.team);
        float reach = range + Health.radius;
        Health target = null;
        var hero = loop.hero;
        bool atHero = false;
        if (foe == Team.Ally && hero && !hero.IsDead && hero.Health.EdgeDistance(transform.position) <= reach)
        {
            target = hero.Health;
            atHero = true;
        }
        else target = Health.Nearest(transform.position, foe, reach, structures: false);
        if (target == null) return;

        cooldown = interval;
        Vector3 from = firePoint ? firePoint.position : transform.position + Vector3.up * 6f;
        Fx.Instance?.Fire(from, target, atHero ? damageVsHero : damageVsUnits, Palette.TeamColor(Health.team));
        Sfx.PlayAt("thunk", from, 0.5f, 0.05f);
        if (atHero && Health.team == Team.Enemy && Time.time - lastTaunt > 8f && Random.value < tauntChance)
        {
            lastTaunt = Time.time;
            Hud.Instance?.Say(firePoint ? firePoint : transform, taunts[Random.Range(0, taunts.Length)], Palette.Enemy);
        }
    }

    IEnumerator Fall()
    {
        Fx.Instance?.Dust(transform.position, 3f);
        Fx.Instance?.Burst(transform.position + Vector3.up * 4f, Palette.Stone, 40, 6f, 0.4f);
        Fx.Instance?.Shake(1.2f);
        Sfx.PlayAt("collapse", transform.position, 0.9f, 0f);
        Hud.Instance?.Notice(Health.team == Team.Enemy ? "Ein Turm der Franzosen ist gefallen!" : "Ein Turm der Engländer ist gefallen!",
            Health.team == Team.Enemy ? Palette.Gold : Palette.Enemy);
        var obstacle = GetComponent<NavMeshObstacle>();
        if (!visual) { if (obstacle) obstacle.enabled = false; yield break; }
        Vector3 p0 = visual.localPosition;
        Quaternion r0 = visual.localRotation;
        yield return Ease.Tween(1.2f, k =>
        {
            if (!visual) return;
            visual.localPosition = p0 + Vector3.down * 6.5f * k;
            visual.localRotation = r0 * Quaternion.Euler(9f * k, 0f, 5f * k);
        }, x => x * x, unscaled: false);
        if (obstacle) obstacle.enabled = false;
    }
}
