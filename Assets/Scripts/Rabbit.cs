using System.Collections;
using UnityEngine;

// Weißer Hase: hops around harmlessly, then suddenly leaps at its victim.
// Every bite sprays blood; the stains stay in the grass for a while.
public class Rabbit : Unit
{
    public Transform earL, earR;
    bool leaping;

    protected override void Attack(Health t)
    {
        StartCoroutine(Leap(t));
    }

    IEnumerator Leap(Health t)
    {
        leaping = true;
        yield return Ease.Tween(0.24f, k =>
        {
            if (body) body.localPosition = new Vector3(0f, bodyBaseY + Mathf.Sin(k * Mathf.PI) * 0.7f, Mathf.Sin(k * Mathf.PI) * 0.55f);
        }, x => x, unscaled: false);
        if (t != null && !t.IsDead)
        {
            t.TakeDamage(DamageAgainst(t));
            Vector3 hit = t.transform.position + Vector3.up * 0.6f;
            if (!t.isStructure)
            {
                Fx.Instance?.Blood(hit, 14);
                Fx.Instance?.BloodSplat(t.transform.position);
            }
            Sfx.PlayAt("bite", transform.position, 0.6f);
            Say(attackLines);
        }
        leaping = false;
    }

    protected override void Animate(float speedN)
    {
        if (!body || leaping) return;
        // little hops, even when standing (an innocent bunny)
        phase += Time.deltaTime * Mathf.Lerp(1.1f, 3.4f, speedN);
        float hop = Mathf.Max(0f, Mathf.Sin(phase * 2f * Mathf.PI));
        float amp = Mathf.Lerp(0.06f, 0.32f, speedN);
        body.localPosition = new Vector3(0f, bodyBaseY + hop * amp, 0f);
        body.localRotation = Quaternion.Euler(-hop * 12f * speedN, 0f, 0f);
        float sway = Mathf.Sin(Time.time * 3f + phase) * 6f;
        if (earL) earL.localRotation = Quaternion.Euler(-10f - hop * 25f, 0f, 12f + sway);
        if (earR) earR.localRotation = Quaternion.Euler(-10f - hop * 25f, 0f, -12f - sway);
    }
}
