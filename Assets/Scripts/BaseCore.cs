using UnityEngine;

// Your base. If its health reaches zero, the run is lost.
[RequireComponent(typeof(Health))]
public class BaseCore : MonoBehaviour
{
    public Transform crystal;
    public Health Health { get; private set; }

    float lastShake;

    void Awake()
    {
        Health = GetComponent<Health>();
        Health.Damaged += (_, __) =>
        {
            if (Time.time - lastShake < 0.35f) return;
            lastShake = Time.time;
            Fx.Instance?.Shake(0.6f);
            Sfx.Play("basehit", 0.5f);
            Hud.Instance?.FlashBaseHit();
        };
        Health.Died += _ =>
        {
            Fx.Instance?.Burst(transform.position + Vector3.up * 3f, Palette.Ally, 50, 6f, 0.45f);
            Fx.Instance?.Shake(2.5f);
            if (crystal) crystal.gameObject.SetActive(false);
        };
    }

    void Update()
    {
        if (!crystal) return;
        crystal.localRotation = Quaternion.Euler(0f, Time.time * 30f, 0f);
        crystal.localPosition = new Vector3(0f, 5.2f + Mathf.Sin(Time.time * 1.5f) * 0.2f, 0f);
    }
}
