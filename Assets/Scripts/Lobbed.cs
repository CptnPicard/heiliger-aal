using System;
using UnityEngine;
using UnityEngine.Pool;

public enum LobKind { Grenade, Boulder, Cow }

// Something thrown in a high arc: the Holy Grenade, a boulder or a cow.
public class Lobbed : MonoBehaviour
{
    public GameObject grenadeVisual, boulderVisual, cowVisual;

    Vector3 from, to;
    float duration, height, t;
    Action<Vector3> onLand;
    IObjectPool<Lobbed> pool;
    Vector3 spin;

    public void Launch(Vector3 a, Vector3 b, float flight, float arc, LobKind kind, Action<Vector3> landed, IObjectPool<Lobbed> owner)
    {
        from = a;
        to = b;
        duration = Mathf.Max(0.2f, flight);
        height = arc;
        onLand = landed;
        pool = owner;
        t = 0f;
        if (grenadeVisual) grenadeVisual.SetActive(kind == LobKind.Grenade);
        if (boulderVisual) boulderVisual.SetActive(kind == LobKind.Boulder);
        if (cowVisual) cowVisual.SetActive(kind == LobKind.Cow);
        spin = new Vector3(0f, 0f, kind == LobKind.Cow ? 260f : -360f); // cut-outs tumble in the picture plane
        transform.position = a;
    }

    void Update()
    {
        t += Time.deltaTime / duration;
        float k = Mathf.Clamp01(t);
        transform.position = Vector3.Lerp(from, to, k) + Vector3.up * (4f * height * k * (1f - k));
        transform.Rotate(spin * Time.deltaTime, Space.Self);
        if (t < 1f) return;
        var cb = onLand;
        onLand = null;
        pool?.Release(this);
        cb?.Invoke(to);
    }
}
