using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// A tree at the forest edge that Knechte can chop. Shakes with every blow and
// falls over when its wood is used up.
public class WoodTree : MonoBehaviour
{
    public static readonly List<WoodTree> All = new List<WoodTree>();

    public int wood = 50;
    public float trunkRadius = 0.45f;

    public bool Felled { get; private set; }

    Coroutine shake;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public float Radius => trunkRadius * transform.lossyScale.x;
    public Vector3 CrownCenter => transform.position + Vector3.up * 2.6f * transform.lossyScale.y;

    public void Chop()
    {
        if (Felled) return;
        if (shake != null) StopCoroutine(shake);
        shake = StartCoroutine(Shake());
    }

    public int Take(int want)
    {
        if (Felled) return 0;
        int got = Mathf.Min(want, wood);
        wood -= got;
        if (wood <= 0) StartCoroutine(Fall());
        return got;
    }

    IEnumerator Shake()
    {
        Quaternion r0 = transform.localRotation;
        float dir = Random.value < 0.5f ? -1f : 1f;
        yield return Ease.Tween(0.25f, k =>
        {
            transform.localRotation = r0 * Quaternion.Euler(0f, 0f, Mathf.Sin(k * Mathf.PI * 3f) * (1f - k) * 4f * dir);
        }, x => x, unscaled: false);
        transform.localRotation = r0;
        shake = null;
    }

    IEnumerator Fall()
    {
        Felled = true;
        All.Remove(this);
        foreach (var c in GetComponents<Collider>()) c.enabled = false;
        Sfx.PlayAt("collapse", transform.position, 0.35f, 0.2f);
        Quaternion r0 = transform.localRotation;
        Quaternion r1 = r0 * Quaternion.Euler(0f, 0f, 85f);
        yield return Ease.Tween(0.8f, k => transform.localRotation = Quaternion.Slerp(r0, r1, k), x => x * x, unscaled: false);
        Fx.Instance?.Dust(transform.position + transform.up * 1.5f, 1.2f);
        yield return new WaitForSeconds(4f);
        Vector3 s0 = transform.localScale;
        yield return Ease.Tween(0.6f, k => transform.localScale = s0 * (1f - k), Ease.OutCubic, unscaled: false);
        gameObject.SetActive(false);
    }

    public static WoodTree Nearest(Vector3 p, float range, WoodTree exclude = null)
    {
        WoodTree best = null;
        float bestD = range;
        foreach (var t in All)
        {
            if (t == exclude || t.Felled) continue;
            float d = (t.transform.position - p).Flat().magnitude;
            if (d < bestD) { bestD = d; best = t; }
        }
        return best;
    }
}
