using UnityEngine;

// The chessboard everything is built on: square cells of `Cell` world units over
// the whole meadow. Each side builds on its own half, never in the yard of a
// Haupthaus; the cells round a gold vein are kept for its Goldmine.
public static class BuildGrid
{
    public const float Cell = 3f;
    public const int W = 50, H = 15;
    public static readonly Vector2 Origin = new Vector2(-75f, -22.5f); // world x, z of cell (0, 0)'s corner

    static readonly Building[,] occupant = new Building[W, H];

    // fired whenever a square is taken or freed (walls join up on it)
    public static event System.Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { System.Array.Clear(occupant, 0, occupant.Length); Changed = null; }

    public static bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < W && c.y < H;
    public static Vector2Int CellOf(Vector3 p) => new Vector2Int(Mathf.FloorToInt((p.x - Origin.x) / Cell), Mathf.FloorToInt((p.z - Origin.y) / Cell));
    public static Vector3 Center(Vector2Int c) => new Vector3(Origin.x + (c.x + 0.5f) * Cell, 0f, Origin.y + (c.y + 0.5f) * Cell);

    // The n x n block nearest to p: its lowest cell and its centre.
    public static Vector2Int Snap(Vector3 p, int n, out Vector3 center)
    {
        float fx = (p.x - Origin.x) / Cell - n * 0.5f, fz = (p.z - Origin.y) / Cell - n * 0.5f;
        var min = new Vector2Int(Mathf.RoundToInt(fx), Mathf.RoundToInt(fz));
        center = BlockCenter(min, n);
        return min;
    }

    public static Vector3 BlockCenter(Vector2Int min, int n) =>
        new Vector3(Origin.x + (min.x + n * 0.5f) * Cell, 0f, Origin.y + (min.y + n * 0.5f) * Cell);

    public static bool InHalf(Team t, Vector2Int c) => t == Team.Ally ? c.x < W / 2 : c.x >= W / 2;

    // the yard in front of and round each Haupthaus stays free
    public static bool CastleYard(Vector2Int c)
    {
        var p = Center(c);
        var loop = GameLoop.Instance;
        foreach (var castle in new[] { loop ? loop.playerCastle : null, loop ? loop.enemyCastle : null })
        {
            if (castle == null) continue;
            var d = p - castle.transform.position;
            if (Mathf.Abs(d.x) < 10.5f && Mathf.Abs(d.z) < 10.5f) return true;
        }
        return false;
    }

    // The Sammelplatz in front of each Haupthaus (towards the middle of the
    // board): its army stands there in formation (Army), nobody builds on it.
    // From RallyNear to RallyFar in front of the castle, RallyHalf to each side.
    public const float RallyNear = 10f, RallyFar = 22f, RallyHalf = 10.5f;

    // whose Sammelplatz the cell is on, or null
    public static Castle RallyYardOf(Vector2Int c)
    {
        var p = Center(c);
        var loop = GameLoop.Instance;
        foreach (var castle in new[] { loop ? loop.playerCastle : null, loop ? loop.enemyCastle : null })
        {
            if (castle == null) continue;
            var q = castle.transform.position;
            float ahead = (p.x - q.x) * Ahead(q);
            if (ahead > RallyNear && ahead < RallyFar && Mathf.Abs(p.z - q.z) < RallyHalf) return castle;
        }
        return null;
    }

    public static bool RallyYard(Vector2Int c) => RallyYardOf(c) != null;

    // +1 or -1: which way along x is "in front of" a castle at q (towards the middle)
    public static float Ahead(Vector3 q) => q.x > 0f ? -1f : 1f;

    // the 2 x 2 cells round a vein belong to its mine
    public static GoldDeposit VeinAt(Vector2Int c)
    {
        var p = Center(c);
        foreach (var d in GoldDeposit.All)
        {
            var q = p - d.transform.position;
            if (Mathf.Abs(q.x) < Cell && Mathf.Abs(q.z) < Cell) return d;
        }
        return null;
    }

    public static Building At(Vector2Int c) => InBounds(c) ? occupant[c.x, c.y] : null;

    public static void Occupy(Building b, Vector2Int min, int n)
    {
        for (int x = 0; x < n; x++)
            for (int y = 0; y < n; y++)
            {
                var c = new Vector2Int(min.x + x, min.y + y);
                if (InBounds(c)) occupant[c.x, c.y] = b;
            }
        Changed?.Invoke();
    }

    public static void Release(Building b)
    {
        for (int x = 0; x < W; x++)
            for (int y = 0; y < H; y++)
                if (occupant[x, y] == b) occupant[x, y] = null;
        Changed?.Invoke();
    }
}
