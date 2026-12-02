using UnityEngine;

// Steckenpferd-Reiter: a soldier on a wooden hobby horse, galloping proudly as
// if it were a real horse, to the clatter of coconut halves.
public class HobbyRider : Unit
{
    public Transform horseHead;
    public string[] rideLines = { "klapp klapp", "klapp klapp klapp" };
    int lastHop;

    protected override void Animate(float speedN)
    {
        if (!body) return;
        phase += Time.deltaTime * Mathf.Lerp(0.9f, 3.1f, speedN);
        float gallop = Mathf.Abs(Mathf.Sin(phase * Mathf.PI));
        float amp = Mathf.Lerp(0.04f, 0.3f, speedN);
        body.localPosition = new Vector3(0f, bodyBaseY + gallop * amp, 0f);
        body.localRotation = Quaternion.Euler(Mathf.Sin(phase * Mathf.PI * 2f) * 9f * speedN, 0f, 0f);
        if (horseHead) horseHead.localRotation = Quaternion.Euler(-15f + Mathf.Sin(phase * Mathf.PI * 2f + 0.8f) * 14f * speedN, 0f, 0f);

        int hop = Mathf.FloorToInt(phase);
        if (hop != lastHop)
        {
            lastHop = hop;
            if (speedN > 0.3f)
            {
                if (Random.value < 0.45f) Sfx.PlayAt("clop", transform.position, 0.32f);
                if (Random.value < 0.04f) Say(rideLines, 1f);
            }
        }
    }
}
