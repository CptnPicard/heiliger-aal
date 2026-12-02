using System.Collections;
using UnityEngine;

// Granatenmönch: stops, raises the Holy Grenade solemnly, counts wrong while an
// angel choir sings, then lobs it in a high arc. Flash and a golden halo of rays.
public class GrenadeMonk : Unit
{
    public Transform throwArm;
    public Transform grenade;
    public float blastRadius = 3.2f;
    public float flightTime = 1.1f;

    static readonly string[] countLines = { "Eins!", "Zwei!", "Fünf!", "…äh, DREI!" };

    protected override void Attack(Health t)
    {
        StartCoroutine(Ritual(t));
    }

    IEnumerator Ritual(Health t)
    {
        busy = true;
        Vector3 aim = t.transform.position;
        Quaternion rest = throwArm ? throwArm.localRotation : Quaternion.identity;
        if (throwArm)
            yield return Ease.Tween(0.3f, k => { if (throwArm) throwArm.localRotation = Quaternion.Slerp(rest, Quaternion.Euler(-160f, 0f, 0f), k); }, Ease.OutCubic, unscaled: false);
        Sfx.PlayAt("choir", transform.position, 0.55f, 0f);

        bool recite = Random.value < 0.4f; // the full gag only now and then
        if (recite)
        {
            foreach (var line in countLines)
            {
                if (Health.IsDead) yield break;
                SayLine(line);
                yield return new WaitForSeconds(line.Length > 6 ? 0.6f : 0.42f);
            }
        }
        else yield return new WaitForSeconds(1.1f);
        if (Health.IsDead) yield break;

        if (t != null && !t.IsDead) aim = t.transform.position;
        if (throwArm)
            yield return Ease.Tween(0.12f, k => { if (throwArm) throwArm.localRotation = Quaternion.Slerp(Quaternion.Euler(-160f, 0f, 0f), Quaternion.Euler(30f, 0f, 0f), k); }, x => x, unscaled: false);
        if (grenade) grenade.gameObject.SetActive(false);

        var team = Team;
        float dmg = damage, mult = structureDamageMultiplier, radius = blastRadius;
        Vector3 from = grenade ? grenade.position : transform.position + Vector3.up * 2f;
        var me = this;
        Fx.Instance?.Lob(from, aim, flightTime, 4.5f, LobKind.Grenade, landed =>
        {
            Fx.Instance.HolyBlast(landed, radius);
            Fx.AreaDamage(landed, radius, GameLoop.Opponent(team), dmg, mult);
            if (recite && me != null && !me.Health.IsDead) me.SayLine("Halleluja!");
        });

        yield return new WaitForSeconds(0.4f);
        if (throwArm)
            yield return Ease.Tween(0.3f, k => { if (throwArm) throwArm.localRotation = Quaternion.Slerp(Quaternion.Euler(30f, 0f, 0f), rest, k); }, Ease.OutCubic, unscaled: false);
        if (grenade) grenade.gameObject.SetActive(true);
        busy = false;
    }
}
