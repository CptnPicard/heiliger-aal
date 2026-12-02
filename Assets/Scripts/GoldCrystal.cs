using System.Collections;
using UnityEngine;

// A resource node: the hero walks over it to collect gold. Regrows after a while.
public class GoldCrystal : MonoBehaviour
{
    public int value = 10;
    public float regrowSeconds = 18f;
    public Transform visual;

    Collider trigger;
    float seed;

    void Awake()
    {
        trigger = GetComponent<Collider>();
        seed = Random.value * 10f;
    }

    void Update()
    {
        if (!visual || !visual.gameObject.activeSelf) return;
        visual.localPosition = new Vector3(0f, 0.7f + Mathf.Sin(Time.time * 1.8f + seed) * 0.12f, 0f);
        visual.localRotation = Quaternion.Euler(0f, Time.time * 45f + seed * 30f, 0f);
    }

    void OnTriggerEnter(Collider other)
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running) return;
        var hero = other.GetComponentInParent<Hero>();
        if (hero == null || hero.Health.IsDead) return;
        StartCoroutine(Collect(hero));
    }

    IEnumerator Collect(Hero hero)
    {
        trigger.enabled = false;
        GameLoop.Instance.AddGold(value);
        Fx.Instance?.Burst(transform.position + Vector3.up * 0.8f, Palette.Gold, 10, 2.6f);
        Sfx.Play("blip", 0.8f);
        Hud.Instance?.FloatText(transform.position + Vector3.up * 1.6f, "+" + value, Palette.Gold);
        Hud.Instance?.PopGold();

        // pop: up-scale then vanish
        Vector3 s0 = visual.localScale;
        yield return Ease.Tween(0.18f, t => visual.localScale = s0 * Mathf.Lerp(1.3f, 0f, t), Ease.OutCubic, unscaled: false);
        visual.gameObject.SetActive(false);
        visual.localScale = s0;

        yield return new WaitForSeconds(regrowSeconds);
        visual.gameObject.SetActive(true);
        yield return Ease.Tween(0.4f, t => visual.localScale = s0 * t, Ease.OutBack, unscaled: false);
        trigger.enabled = true;
    }
}
