using System.Collections;
using UnityEngine;

// Katapult: the throwing arm snaps forward and flings a boulder in a high arc.
// Every now and then it's a cow instead.
public class Catapult : Unit
{
    public Transform arm;
    public Transform loadedRock;
    public Transform[] wheels;
    public float blastRadius = 2.2f;
    [Range(0f, 1f)] public float cowChance = 0.12f;
    // the arm points backward in the picture; turning about Z swings it up and over the front
    const float RestAngle = -15f, FireAngle = 105f;

    protected override void Attack(Health t)
    {
        StartCoroutine(Fling(t));
    }

    IEnumerator Fling(Health t)
    {
        busy = true;
        Vector3 aim = t.transform.position;
        bool cow = Random.value < cowChance;
        if (arm)
            yield return Ease.Tween(0.14f, k => { if (arm) arm.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Lerp(RestAngle, FireAngle, k)); }, x => x * x, unscaled: false);
        Sfx.PlayAt("thunk", transform.position, 0.6f);
        if (cow) Sfx.PlayAt("moo", transform.position, 0.7f, 0.05f);
        if (loadedRock) loadedRock.gameObject.SetActive(false);

        var team = Team;
        float dmg = damage, mult = structureDamageMultiplier, radius = blastRadius;
        Vector3 from = loadedRock ? loadedRock.position : transform.position + Vector3.up * 2f;
        float flight = Mathf.Clamp(Vector3.Distance(from, aim) / 9f, 0.8f, 1.6f);
        Fx.Instance?.Lob(from, aim, flight, 6f, cow ? LobKind.Cow : LobKind.Boulder, landed =>
        {
            Fx.Instance.Impact(landed, radius, cow);
            Fx.AreaDamage(landed, radius, GameLoop.Opponent(team), dmg, mult, siege: true);
        });

        yield return new WaitForSeconds(0.25f);
        busy = false;
        if (arm)
            yield return Ease.Tween(1.2f, k => { if (arm) arm.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Lerp(FireAngle, RestAngle, k)); }, Ease.OutCubic, unscaled: false);
        if (loadedRock) loadedRock.gameObject.SetActive(true);
    }

    protected override void Animate(float speedN)
    {
        if (!body) return;
        phase += Time.deltaTime * speedN * 1.5f;
        body.localPosition = new Vector3(0f, bodyBaseY + Mathf.Abs(Mathf.Sin(phase * Mathf.PI * 2f)) * 0.03f * speedN, 0f);
        body.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(phase * Mathf.PI * 2f) * 1.5f * speedN);
        if (wheels != null)
            foreach (var w in wheels)
                if (w) w.localRotation = Quaternion.Euler(0f, 0f, -phase * 360f);
    }
}
