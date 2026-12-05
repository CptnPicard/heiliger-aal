using UnityEngine;
using UnityEngine.AI;

// Where a building may go: whole cells of the chessboard on its own half.
// Goldminen sit on a free vein (they snap onto it). Mauern take one cell; a Tor
// or a Wachturm can also be set into one of our walls (it replaces that piece).
// Shared by the player's ghost and the French bot.
public static class Placement
{
    public struct Spot
    {
        public Vector3 center;
        public Vector2Int min;
        public int cells;
        public GoldDeposit deposit;
        public Building replaces; // the wall piece a gate or tower goes into
    }

    public static bool Check(BuildingDef def, Team team, Vector3 pos, out Spot spot, out string reason)
    {
        spot = default;
        reason = null;
        int n = Mathf.Max(1, def.cells);
        spot.cells = n;

        // a mine goes anywhere; near a free gold vein it snaps onto it
        var dep = def.kind == BuildingKind.Mine ? GoldDeposit.Nearest(pos, 4.5f) : null;
        if (dep && dep.Mine == null && !dep.Empty)
        {
            spot.deposit = dep;
            spot.min = BuildGrid.Snap(dep.transform.position, 2, out _);
            spot.cells = n = 2;
            spot.center = dep.transform.position;
        }
        else spot.min = BuildGrid.Snap(pos, n, out spot.center);

        for (int x = 0; x < n; x++)
            for (int y = 0; y < n; y++)
            {
                var c = new Vector2Int(spot.min.x + x, spot.min.y + y);
                if (!BuildGrid.InBounds(c)) { reason = "Außerhalb des Bretts"; return false; }
                if (!BuildGrid.InHalf(team, c)) { reason = "Nur auf der eigenen Hälfte"; return false; }
                if (BuildGrid.CastleYard(c)) { reason = "Der Burghof bleibt frei"; return false; }
                if (BuildGrid.RallyYard(c)) { reason = "Der Sammelplatz bleibt frei"; return false; }
                if (spot.deposit == null && BuildGrid.VeinAt(c) != null) { reason = "Hier ist ein Goldvorkommen"; return false; }
                var occ = BuildGrid.At(c);
                if (occ == null)
                {
                    if (def.kind == BuildingKind.Gate) { reason = "Tore nur in eine eigene Mauer setzen"; return false; }
                    continue;
                }
                bool intoWall = (def.kind == BuildingKind.Gate || def.kind == BuildingKind.Tower) && n == 1
                                && occ.Def != null && occ.Def.kind == BuildingKind.Wall && occ.Team == team && occ.Ready;
                if (!intoWall) { reason = def.kind == BuildingKind.Gate ? "Tore nur in eine fertige eigene Mauer" : "Besetzt"; return false; }
                spot.replaces = occ;
            }

        if (def.kind == BuildingKind.Wall && !WallFits(team, spot.min)) { reason = "Mauern nur am Ende anbauen oder ein Feld Abstand lassen"; return false; }
        if (!NavMesh.SamplePosition(spot.center, out _, n * BuildGrid.Cell, NavMesh.AllAreas)) { reason = "Kein fester Boden"; return false; }
        return true;
    }

    static readonly Vector2Int[] Orth = { new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0), new Vector2Int(0, -1) };

    // part of a wall line: wall pieces, gates and towers
    public static bool IsWallish(Building b, Team team) =>
        b && b.Team == team && b.Def != null &&
        (b.Def.kind == BuildingKind.Wall || b.Def.kind == BuildingKind.Gate || b.Def.kind == BuildingKind.Tower);

    static int WallNeighbours(Team team, Vector2Int c)
    {
        int k = 0;
        foreach (var d in Orth) if (IsWallish(BuildGrid.At(c + d), team)) k++;
        return k;
    }

    // A new piece of wall either stands free (no wall in the eight squares round
    // it) or continues the end of a wall: every wall square it touches directly
    // must be an end, and any wall it touches only at a corner must belong to
    // one of those ends. So walls never run side by side or branch off midway.
    static bool WallFits(Team team, Vector2Int c)
    {
        var ends = new System.Collections.Generic.List<Vector2Int>();
        foreach (var d in Orth)
        {
            var a = c + d;
            if (!IsWallish(BuildGrid.At(a), team)) continue;
            if (WallNeighbours(team, a) > 1) return false;
            ends.Add(a);
        }
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            {
                if (x == 0 || y == 0) continue; // the four sides were checked above
                var q = c + new Vector2Int(x, y);
                if (!IsWallish(BuildGrid.At(q), team)) continue;
                bool ofAnEnd = false;
                foreach (var e in ends) if (Mathf.Abs(e.x - q.x) + Mathf.Abs(e.y - q.y) == 1) ofAnEnd = true;
                if (!ofAnEnd) return false;
            }
        return true;
    }
}
