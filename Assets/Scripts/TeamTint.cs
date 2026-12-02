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

    public void Apply(Team team)
    {
        var m = team == Team.Ally ? allyMaterial : enemyMaterial;
        if (m != null)
            foreach (var r in parts) if (r) r.sharedMaterial = m;
        var s = team == Team.Ally ? allyStone : enemyStone;
        if (s != null)
            foreach (var r in stoneParts) if (r) r.sharedMaterial = s;
    }
}
