using UnityEngine;

// A gate set into a wall: our own units walk through, enemies are held at the
// threshold and have to break it down. The door swings open for friends.
[RequireComponent(typeof(Building))]
public class Gate : MonoBehaviour
{
    public Transform[] wings;  // folded towards their hinges when open
    public float holdRadius = 2.1f;

    Building building;
    float open;

    void Awake() => building = GetComponent<Building>();

    void Update()
    {
        if (building == null || building.Health.IsDead) return;
        var team = building.Team;
        Vector3 c = transform.position;
        bool friend = false;
        foreach (var u in Unit.All)
        {
            if (!u || u.Health.IsDead) continue;
            Vector3 d = (u.transform.position - c).Flat();
            float dist = d.magnitude;
            if (u.Team == team) { if (dist < 3.2f) friend = true; continue; }
            if (dist >= holdRadius || NetClient.Puppet) continue;
            // an enemy at the threshold: back out, and the gate is now its target
            if (d.sqrMagnitude < 0.01f) d = -transform.forward;
            if (u.Agent && u.Agent.isOnNavMesh) u.Agent.Move(d.normalized * (holdRadius - dist));
            if (u.Order != OrderType.Attack) u.CommandAttack(building.Health);
        }
        open = Mathf.MoveTowards(open, friend && !building.UnderConstruction ? 1f : 0f, Time.deltaTime * 3f);
        if (wings != null)
            for (int i = 0; i < wings.Length; i++)
                if (wings[i]) wings[i].localScale = new Vector3(Mathf.Lerp(1f, 0.15f, Mathf.SmoothStep(0f, 1f, open)), 1f, 1f);
    }
}
