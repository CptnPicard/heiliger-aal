using UnityEngine;

// Swaps the team-colored parts (banners, scarves, belts, roofs, pennants)
// between the blue and the red material.
public class TeamTint : MonoBehaviour
{
    public Renderer[] parts;
    public Material allyMaterial;
    public Material enemyMaterial;
    [Tooltip("Optional: stone parts tinted cool (blue) or warm (red).")]
    public Renderer[] stoneParts;
    public Material allyStone;
    public Material enemyStone;
    [Tooltip("Paper cut-outs: each card has its own blue and red picture.")]
    public Renderer[] cards;
    public Material[] allyCards;
    public Material[] enemyCards;

    public void Apply(Team team)
    {
        var m = team == Team.Ally ? allyMaterial : enemyMaterial;
        if (m != null)
            foreach (var r in parts) if (r) r.sharedMaterial = m;
        var s = team == Team.Ally ? allyStone : enemyStone;
        if (s != null)
            foreach (var r in stoneParts) if (r) r.sharedMaterial = s;
        if (cards != null)
            for (int i = 0; i < cards.Length; i++)
                if (cards[i]) cards[i].sharedMaterial = team == Team.Ally ? allyCards[i] : enemyCards[i];
    }
}
