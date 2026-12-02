using System.Collections;
using UnityEngine;

// Prophet: prays with raised arms, halo glowing, a golden beam reaches an enemy
// unit, which then switches sides. Against buildings the beam only stings.
public class Prophet : Unit
{
    public Transform armL, armR;
    public Transform halo;
    public LineRenderer beam;
    public float prayerSeconds = 1.2f;
    public string[] sermonLines = { "Gesegnet seien die Käsemacher!" };
    static readonly string[] convertedLines = { "Halleluja!", "Ich glaube!", "Ein Zeichen!" };

    protected override Health PickTarget()
    {
        // prefer an enemy unit that can be converted
        var enemyTeam = GameLoop.Opponent(Team);
        Health best = null;
        float bestD = aggroRange;
        foreach (var u in All)
        {
            if (u.Team != enemyTeam || u.Health.IsDead || u is Prophet) continue;
            float d = u.Health.EdgeDistance(transform.position);
            if (d < bestD) { bestD = d; best = u.Health; }
        }
        return best != null ? best : base.PickTarget();
    }

    protected override void Attack(Health t)
    {
        StartCoroutine(Pray(t));
    }

    IEnumerator Pray(Health t)
    {
        busy = true;
        Say(sermonLines);
        Sfx.PlayAt("choir", transform.position, 0.35f, 0.1f);
        if (beam) beam.enabled = true;
        float time = 0f;
        while (time < prayerSeconds)
        {
            if (Health.IsDead || t == null) break;
            time += Time.deltaTime;
            float k = Mathf.Clamp01(time / 0.25f);
            if (armL) armL.localRotation = Quaternion.Euler(-150f * k, 0f, 20f * k);
            if (armR) armR.localRotation = Quaternion.Euler(-150f * k, 0f, -20f * k);
            if (halo) halo.localScale = Vector3.one * (1.3f + 0.2f * Mathf.Sin(Time.time * 10f));
            if (beam)
            {
                beam.SetPosition(0, transform.position + Vector3.up * 2.3f * transform.lossyScale.y);
                beam.SetPosition(1, t.transform.position + Vector3.up * 0.8f);
                beam.widthMultiplier = 0.12f + 0.06f * Mathf.Sin(Time.time * 25f);
            }
            yield return null;
        }
        if (beam) beam.enabled = false;
        if (armL) armL.localRotation = Quaternion.identity;
        if (armR) armR.localRotation = Quaternion.identity;
        if (halo) halo.localScale = Vector3.one;

        if (!Health.IsDead && t != null && !t.IsDead && t.team != Team)
        {
            var unit = t.GetComponent<Unit>();
            if (unit != null && !(unit is Prophet))
            {
                t.SetTeam(Team);
                Fx.Instance?.GoldRing(t.transform.position);
                Sfx.PlayAt("convert", t.transform.position, 0.7f, 0f);
                unit.Say(convertedLines, 1f, force: true);
            }
            else
            {
                t.TakeDamage(DamageAgainst(t));
                Fx.Instance?.Burst(t.transform.position + Vector3.up, Palette.Gold, 8, 2f, 0.2f);
            }
        }
        busy = false;
    }
}
