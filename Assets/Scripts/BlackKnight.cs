using System.Collections;
using UnityEngine;

// Schwarzer Ritter: loses his shield arm, sword arm and legs one after another
// and keeps fighting as a hopping torso.
public class BlackKnight : Unit
{
    public Transform shieldArm, swordArm, legL, legR;
    public float leglessDrop = 0.5f;
    public string[] woundLines = { "Nur ein Kratzer!", "Nur eine Fleischwunde!" };
    public string[] tauntLines = { "Komm zurück, du Feigling!" };

    static readonly float[] thresholds = { 0.75f, 0.5f, 0.25f };
    int stage;
    Transform legParent; // the legs hang here until they come off

    protected override void Awake()
    {
        base.Awake();
        legParent = legL ? legL.parent : null;
        Health.Damaged += (_, __) =>
        {
            while (stage < 3 && Health.Fraction <= thresholds[stage] && !Health.IsDead) LoseLimb(stage++);
        };
    }

    void LoseLimb(int which)
    {
        switch (which)
        {
            case 0:
                Drop(shieldArm);
                break;
            case 1:
                Drop(swordArm);
                damage *= 0.45f; // now it's kicks and headbutts
                break;
            case 2:
                Drop(legL);
                Drop(legR);
                Agent.speed *= 0.5f;
                bodyBaseY -= leglessDrop;
                break;
        }
        Say(woundLines, 0.75f);
    }

    void Drop(Transform part)
    {
        if (!part) return;
        Vector3 at = part.position;
        Fx.Instance?.Blood(at, 16);
        Fx.Instance?.BloodSplat(transform.position + Random.insideUnitSphere.Flat() * 0.6f);
        Sfx.PlayAt("bite", at, 0.5f);
        part.SetParent(null, true);
        // run on Fx: the knight may be destroyed before the limb finishes falling
        if (Fx.Instance) Fx.Instance.StartCoroutine(Fall(part)); else Destroy(part.gameObject);
    }

    static IEnumerator Fall(Transform part)
    {
        Vector3 p0 = part.position;
        Quaternion r0 = part.rotation;
        Vector3 p1 = new Vector3(p0.x, 0.15f, p0.z) + Random.insideUnitSphere.Flat() * 0.8f;
        Quaternion r1 = Quaternion.Euler(80f, 0f, Random.Range(-60f, 60f));
        yield return Ease.Tween(0.35f, k =>
        {
            if (!part) return;
            part.position = Vector3.Lerp(p0, p1, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.4f;
            part.rotation = Quaternion.Slerp(r0, r1, k);
        }, x => x, unscaled: false);
        yield return new WaitForSeconds(6f);
        if (!part) yield break;
        Vector3 s0 = part.localScale;
        yield return Ease.Tween(0.5f, k => { if (part) part.localScale = s0 * (1f - k); }, Ease.OutCubic, unscaled: false);
        if (part) Object.Destroy(part.gameObject);
    }

    protected override void Attack(Health t)
    {
        base.Attack(t);
        if (t.IsDead && !t.isStructure) Say(tauntLines, 0.5f);
    }

    protected override void Animate(float speedN)
    {
        if (!body) return;
        if (stage < 3)
        {
            base.Animate(speedN);
            float swing = Mathf.Sin(phase * 2f * Mathf.PI) * 28f * speedN;
            if (legL && legL.parent == legParent) legL.localRotation = Quaternion.Euler(0f, 0f, swing);
            if (legR && legR.parent == legParent) legR.localRotation = Quaternion.Euler(0f, 0f, -swing);
            return;
        }
        // legless: the torso hops along
        phase += Time.deltaTime * 2.4f;
        float hop = Mathf.Abs(Mathf.Sin(phase * Mathf.PI));
        body.localPosition = new Vector3(0f, bodyBaseY + hop * 0.35f * Mathf.Max(speedN, 0.3f), 0f);
        body.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(phase * Mathf.PI) * 6f);
    }

    protected override void Die()
    {
        // the remaining limbs scatter too
        if (legL && legL.parent == legParent) Drop(legL);
        if (legR && legR.parent == legParent) Drop(legR);
        base.Die();
    }
}

public static class VectorExtensions
{
    public static Vector3 Flat(this Vector3 v) => new Vector3(v.x, 0f, v.z);
}
