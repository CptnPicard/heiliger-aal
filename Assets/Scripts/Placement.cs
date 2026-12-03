using UnityEngine;
using UnityEngine.AI;

// Where a building may go. Shared by the player's ghost and the French bot.
// Goldminen only on a free gold vein (they snap onto it), Holzhütten only close
// to the forest, nothing on top of trees, veins or other buildings.
public static class Placement
{
    const float Gap = 0.6f;
    public const float HutReach = 4.5f;

    public static bool Check(BuildingDef def, Vector3 pos, out Vector3 snapped, out GoldDeposit deposit, out string reason)
    {
        snapped = new Vector3(pos.x, 0f, pos.z);
        deposit = null;
        reason = null;
        float r = def.radius;

        if (def.kind == BuildingKind.Mine)
        {
            deposit = GoldDeposit.Nearest(snapped, 3.5f);
            if (deposit == null) { reason = "Goldminen nur auf einem Goldvorkommen"; return false; }
            if (deposit.Mine != null) { reason = "Hier steht schon eine Mine"; return false; }
            if (deposit.Empty) { reason = "Dieses Vorkommen ist leer"; return false; }
            snapped = deposit.transform.position;
        }
        else if (GoldDeposit.Nearest(snapped, r + 2.6f) != null)
        {
            reason = "Zu nah am Goldvorkommen";
            return false;
        }

        Vector2 half = GameLoop.Instance ? GameLoop.Instance.mapHalf : new Vector2(73.5f, 32.5f);
        if (Mathf.Abs(snapped.x) + r > half.x || Mathf.Abs(snapped.z) + r > half.y)
        {
            reason = "Außerhalb des Landes";
            return false;
        }

        foreach (var h in Health.All)
        {
            if (!h.isStructure || h.IsDead) continue;
            if ((h.transform.position - snapped).Flat().magnitude < r + h.radius + Gap)
            {
                reason = "Kein Platz";
                return false;
            }
        }

        foreach (var t in WoodTree.All)
        {
            if (t.Felled) continue;
            if ((t.transform.position - snapped).Flat().magnitude < r + t.Radius + 0.5f)
            {
                reason = "Bäume im Weg";
                return false;
            }
        }

        if (def.kind == BuildingKind.LumberHut && WoodTree.Nearest(snapped, r + HutReach) == null)
        {
            reason = "Holzhütten nur am Waldrand";
            return false;
        }

        // a vein carves its own hole into the NavMesh, so look a little wider there
        float probe = def.kind == BuildingKind.Mine ? r + 1f : 1.2f;
        if (!NavMesh.SamplePosition(snapped, out _, probe, NavMesh.AllAreas))
        {
            reason = "Kein fester Boden";
            return false;
        }
        return true;
    }
}
