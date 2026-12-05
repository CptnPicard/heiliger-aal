using UnityEngine;

// Joins a piece of wall to its neighbours on the chessboard. The wall is a row
// of flat paper cut-outs: each arm reaches from this square to the next, as one
// strip across the screen (arms 0 and 2) or, into the screen (arms 1 and 3),
// as one fold of a zigzag sheet (a whole zag every two rows): from a crease
// FoldX to one side of the wall's line to one on the other side. At a tower
// (a flat one on a wall, or a Wachturm) the zigzag ends in the tower's middle,
// in front of its picture or behind it, never through it. Between two walls only
// one of them draws it (the one with the neighbour at +x or +z); towards a
// gate or a tower the wall always draws it. A little flat tower stands where
// the wall turns, branches or ends.
// On a gate, the arch that fits the wall's direction is shown: standing across
// the screen, or as one fold of a north-south wall's zigzag, from edge to edge
// of its square.
[RequireComponent(typeof(Building))]
public class WallPiece : MonoBehaviour
{
    public Transform[] arms;     // towards +x, +z, -x, -z
    public GameObject post;      // only at corners, junctions and ends
    public GameObject gateAcross, gateAlong;

    // the zigzag's creases stand FoldX to either side of the wall's line
    public const float FoldX = 0.9f;
    const float GateWidth = 2.92f * 1.04f; // a gate's arch picture (BuildGame)
    // where the zigzag meets a cut-out tower (z from its square's middle):
    // just in front of its foot, or behind its picture, which leans back
    const float PostFoot = -0.12f, TowerFoot = 0.28f, Gap = 0.1f;
    static readonly float LeanBack = 2.1f * Mathf.Tan(PaperFacing.Lean * Mathf.Deg2Rad); // a fold's height up the picture

    static readonly Vector2Int[] Dirs = { new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0), new Vector2Int(0, -1) };
    Building building;

    void Awake() => building = GetComponent<Building>();

    void OnEnable() { BuildGrid.Changed += Refresh; Refresh(); }
    void OnDisable() => BuildGrid.Changed -= Refresh;

    static bool Joins(Building me, Building n) =>
        n && n != me && n.Team == me.Team && n.Def != null &&
        (n.Def.kind == BuildingKind.Wall || n.Def.kind == BuildingKind.Gate || n.Def.kind == BuildingKind.Tower);

    // a post stands unless the wall runs straight through
    static bool HasPost(Building b, Vector2Int c)
    {
        var j = new bool[4];
        for (int i = 0; i < 4; i++) j[i] = Joins(b, BuildGrid.At(c + Dirs[i]));
        bool straight = (j[0] && j[2] && !j[1] && !j[3]) || (j[1] && j[3] && !j[0] && !j[2]);
        return !straight;
    }

    public void Refresh()
    {
        if (!building || building.Health == null || building.Health.IsDead) return;
        var c = BuildGrid.CellOf(transform.position);
        if (BuildGrid.At(c) != building) return;
        if (gateAcross && gateAlong)
        {
            bool alongZ = Joins(building, BuildGrid.At(c + Dirs[1])) || Joins(building, BuildGrid.At(c + Dirs[3]));
            bool alongX = Joins(building, BuildGrid.At(c + Dirs[0])) || Joins(building, BuildGrid.At(c + Dirs[2]));
            bool ns = alongZ && !alongX;
            gateAcross.SetActive(!ns);
            gateAlong.SetActive(ns);
            if (ns)
            {
                int k = FirstPoint(building, c);
                PlaceFold(gateAlong.transform, new Vector3(Crease(k), 0f, -0.5f * BuildGrid.Cell), new Vector3(Crease(k + 1), 0f, 0.5f * BuildGrid.Cell), GateWidth);
            }
        }
        if (post) post.SetActive(HasPost(building, c));
        for (int i = 0; i < 4 && arms != null && i < arms.Length; i++)
        {
            if (!arms[i]) continue;
            var n = BuildGrid.At(c + Dirs[i]);
            bool join = Joins(building, n) && (i < 2 || n.Def.kind != BuildingKind.Wall);
            arms[i].gameObject.SetActive(join);
            if (!join) continue;
            if (i % 2 == 0)
            {
                // a gate fills its square: the strip stops at its edge; a tower
                // (a cut-out in the middle of its square) gets it all the way
                arms[i].localScale = new Vector3(n.Def.kind == BuildingKind.Gate ? 0.5f : 1f, 1f, 1f);
                continue;
            }
            arms[i].localScale = Vector3.one;
            float dz = i == 1 ? BuildGrid.Cell : -BuildGrid.Cell;
            var from = End(building, c, i == 1);
            var to = End(n, c + Dirs[i], i == 3) + new Vector3(0f, 0f, dz);
            PlaceFold(arms[i], from, to, 0f);
        }
    }

    // Where the zigzag starts or ends on a square (from its middle): on a wall's
    // crease, in a flat tower's or a Wachturm's middle (behind its picture when
    // the fold runs off northwards, in front of it when it comes from the
    // south), or at a gate's edge.
    static Vector3 End(Building b, Vector2Int c, bool north)
    {
        switch (b.Def.kind)
        {
            case BuildingKind.Gate:
            {
                // a gate is a fold of the zigzag of its own, edge to edge
                int k = FirstPoint(b, c) + (north ? 1 : 0);
                return new Vector3(Crease(k), 0f, (north ? 0.5f : -0.5f) * BuildGrid.Cell);
            }
            case BuildingKind.Tower:
                return new Vector3(0f, 0f, north ? TowerFoot + LeanBack + Gap : TowerFoot - Gap);
            default:
                if (HasPost(b, c)) return new Vector3(0f, 0f, north ? PostFoot + LeanBack + Gap : PostFoot - Gap);
                return new Vector3(Crease(FirstPoint(b, c)), 0f, 0f);
        }
    }

    // the zigzag's creases lie alternately west and east of the wall's line
    static float Crease(int k) => (k & 1) == 0 ? -FoldX : FoldX;

    // The zigzag's creases, counted from the south end of its run of walls and
    // gates (a tower ends a run): a wall has one in its middle, a gate one on
    // each edge, shared with a gate next to it. Returns the number of the
    // first one on square c (a gate's southern one).
    static int FirstPoint(Building me, Vector2Int c)
    {
        int y0 = c.y;
        while (InRun(me, BuildGrid.At(new Vector2Int(c.x, y0 - 1)))) y0--;
        int next = 0;
        bool prevGate = false;
        for (int y = y0; ; y++)
        {
            var b = y == c.y ? me : BuildGrid.At(new Vector2Int(c.x, y));
            bool gate = b && b.Def != null && b.Def.kind == BuildingKind.Gate;
            int first = gate && prevGate ? next - 1 : next;
            if (y >= c.y) return first;
            next = first + (gate ? 2 : 1);
            prevGate = gate;
        }
    }

    static bool InRun(Building me, Building n) => Joins(me, n) && n.Def.kind != BuildingKind.Tower;

    // Stands the fold under `parent` upright from a to b (feet on the ground),
    // its picture to the camera's side. A wall's fold is one card, cut to the
    // length; a gate's (`width` > 0, its picture's width) is stretched to it.
    static void PlaceFold(Transform parent, Vector3 a, Vector3 b, float width)
    {
        var fold = parent.Find("Fold");
        if (!fold || fold.childCount == 0) return;
        var along = b - a;
        var face = Vector3.Cross(Vector3.up, along).normalized;
        if (face.z > 0f) face = -face;
        fold.localPosition = (a + b) * 0.5f;
        fold.localRotation = Quaternion.LookRotation(-face, Vector3.up);
        if (width > 0f) { fold.localScale = new Vector3(along.magnitude / width, 1f, 1f); return; }
        var card = fold.GetChild(0);
        var sc = card.localScale;
        card.localScale = new Vector3(along.magnitude, sc.y, sc.z);
    }
}
