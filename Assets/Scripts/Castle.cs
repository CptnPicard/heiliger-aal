using System.Collections;
using UnityEngine;

// The main castle (Hauptburg) of a team. If it falls, that team has lost.
[RequireComponent(typeof(Health))]
public class Castle : MonoBehaviour
{
    public Transform keep;
    public Transform[] banners;
    [Header("Archers on the walls")]
    public Transform[] archerPosts;
    public float guardRange = 9f;
    public float guardInterval = 1.2f;
    public float guardDamage = 9f;
    public Health Health { get; private set; }

    float lastShake;
    float guardCooldown;
    int nextPost;

    void Awake()
    {
        Health = GetComponent<Health>();
        Health.Damaged += (_, __) =>
        {
            if (Time.time - lastShake < 0.4f) return;
            lastShake = Time.time;
            if (Health.team == Side.Me)
            {
                Fx.Instance?.Shake(0.4f);
                Hud.Instance?.FlashBaseHit();
            }
            Sfx.PlayAt("stonehit", transform.position, 0.5f);
        };
        Health.Died += _ => StartCoroutine(Fall());
    }

    void Update()
    {
        Guard();
        if (banners == null) return;
        for (int i = 0; i < banners.Length; i++)
        {
            if (!banners[i]) continue;
            float w = Mathf.Sin(Time.time * 2.4f + i * 1.3f);
            banners[i].localRotation = Quaternion.Euler(0f, w * 14f, w * 3f);
        }
    }

    void Guard()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running || Health.IsDead || archerPosts == null || archerPosts.Length == 0 || NetClient.Puppet) return;
        guardCooldown -= Time.deltaTime;
        if (guardCooldown > 0f) return;
        var target = Health.Nearest(transform.position, GameLoop.Opponent(Health.team), Health.radius + guardRange, structures: false);
        if (target == null) return;
        guardCooldown = guardInterval;
        var post = archerPosts[nextPost++ % archerPosts.Length];
        Fx.Instance?.Fire(post.position, target, guardDamage, Palette.TeamColor(Health.team));
        Sfx.PlayAt("whiz", post.position, 0.45f);
    }

    IEnumerator Fall()
    {
        Fx.Instance?.Dust(transform.position, 6f);
        Fx.Instance?.Burst(transform.position + Vector3.up * 4f, Palette.Stone, 60, 7f, 0.5f);
        Fx.Instance?.Shake(2.5f);
        Sfx.PlayAt("collapse", transform.position, 1f, 0f);
        if (!keep) yield break;
        Vector3 p0 = keep.localPosition;
        yield return Ease.Tween(1.4f, k => { if (keep) keep.localPosition = p0 + Vector3.down * 5f * k; }, x => x * x, unscaled: true);
    }
}
