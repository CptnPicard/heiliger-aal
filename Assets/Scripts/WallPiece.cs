using UnityEngine;

// Joins a piece of wall to its neighbours on the chessboard. The wall is a paper
// model: each arm is two upright sheets and a walkway reaching from this square
// to the next. Between two walls only one of them draws it (the one with the
// neighbour at +x or +z); towards a gate or a tower the wall always draws it.
// A little folded tower stands where the wall turns, branches or ends.
// On a gate, `turn` is swung so the passage goes through the wall.
[RequireComponent(typeof(Building))]
public class WallPiece : MonoBehaviour
{
    public Transform[] arms;  // towards +x, +z, -x, -z
    public GameObject post;   // only at corners, junctions and ends
    public Transform turn;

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
        if (turn)
        {
            bool alongZ = Joins(building, BuildGrid.At(c + Dirs[1])) || Joins(building, BuildGrid.At(c + Dirs[3]));
            bool alongX = Joins(building, BuildGrid.At(c + Dirs[0])) || Joins(building, BuildGrid.At(c + Dirs[2]));
            turn.localRotation = Quaternion.Euler(0f, alongZ && !alongX ? 90f : 0f, 0f);
        }
        if (post) post.SetActive(HasPost(building, c));
        for (int i = 0; i < 4 && arms != null && i < arms.Length; i++)
        {
            if (!arms[i]) continue;
            var n = BuildGrid.At(c + Dirs[i]);
            bool join = Joins(building, n) && (i < 2 || n.Def.kind != BuildingKind.Wall);
            arms[i].gameObject.SetActive(join);
            if (!join) continue;
            // a gate fills its square: stop at its edge; a tower (a cut-out in the
            // middle of its square) further back: stop at the edge too, or the wall
            // would stand in front of it
            float reach = n.Def.kind == BuildingKind.Gate ? 0.5f : i == 1 && n.Def.kind == BuildingKind.Tower ? 0.55f : 1f;
            arms[i].localScale = new Vector3(reach, 1f, 1f);
        }
    }
}
