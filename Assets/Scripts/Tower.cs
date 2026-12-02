using UnityEngine;

// A defense tower built on a BuildPad. Shoots the nearest bot minion in range.
[RequireComponent(typeof(Health))]
public class Tower : MonoBehaviour
{
    public float range = 8.5f;
    public float fireInterval = 0.8f;
    public float damage = 16f;
    public Transform muzzle;
    public Transform orb;
    public Transform rangeRing;

    public BuildPad Pad { get; set; }
    public Health Health { get; private set; }

    float cooldown;

    void Awake()
    {
        Health = GetComponent<Health>();
        Health.Died += _ => Collapse();
        if (rangeRing) rangeRing.localScale = new Vector3(range * 2f, 0.01f, range * 2f);
    }

    void Update()
    {
        if (orb)
        {
            orb.localRotation = Quaternion.Euler(0f, Time.time * 60f, 0f);
            orb.localPosition = new Vector3(0f, 3.35f + Mathf.Sin(Time.time * 2f) * 0.08f, 0f);
        }
        if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running) return;
        cooldown -= Time.deltaTime;
        if (cooldown > 0f) return;
        var target = Health.Nearest(transform.position, Team.Enemy, range);
        if (target == null) return;
        cooldown = fireInterval;
        Vector3 from = muzzle ? muzzle.position : transform.position + Vector3.up * 3f;
        Fx.Instance?.Fire(from, target, damage, Palette.Gold);
        Sfx.Play("shoot", 0.3f, 0.15f);
    }

    public void ShowRange(bool on)
    {
        if (rangeRing) rangeRing.gameObject.SetActive(on);
    }

    void Collapse()
    {
        Fx.Instance?.Burst(transform.position + Vector3.up * 1.5f, Palette.Stone, 26, 4f, 0.35f);
        Fx.Instance?.Shake(1.2f);
        Sfx.Play("basehit", 0.8f);
        if (Pad) Pad.OnTowerLost();
        Destroy(gameObject);
    }
}
