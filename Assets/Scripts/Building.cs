using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// A unit building on a plot. Sends its unit type out at a regular interval.
[RequireComponent(typeof(Health))]
public class Building : MonoBehaviour
{
    public Transform door;
    public Transform visualRoot;
    public TeamTint tint;

    public Health Health { get; private set; }
    public BuildingDef Def { get; private set; }
    public Team Team => Health.team;
    public float SpawnProgress => Def == null ? 0f : 1f - Mathf.Clamp01(timer / Def.spawnInterval);

    Plot plot;
    float timer;

    void Awake()
    {
        Health = GetComponent<Health>();
        Health.Died += _ => StartCoroutine(Collapse());
    }

    public void Init(Team team, BuildingDef def, Plot owner)
    {
        Health.team = team;
        if (tint) tint.Apply(team);
        Def = def;
        plot = owner;
        timer = 3f;
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running || Health.IsDead || Def == null) return;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = Def.spawnInterval;
        for (int i = 0; i < Mathf.Max(1, Def.unitsPerSpawn); i++)
        {
            if (loop.UnitCount(Team) >= loop.maxUnitsPerTeam) return;
            Spawn(i);
        }
    }

    void Spawn(int index)
    {
        Vector3 pos = door ? door.position : transform.position + transform.forward * 2.5f;
        pos += transform.right * (index - 0.5f * (Def.unitsPerSpawn - 1)) * 1.1f;
        if (!NavMesh.SamplePosition(pos, out var hit, 3f, NavMesh.AllAreas)) return;
        var enemyCastle = GameLoop.Instance.CastleOf(GameLoop.Opponent(Team));
        Vector3 look = (enemyCastle.transform.position - hit.position).Flat();
        var u = Instantiate(Def.unitTemplate, hit.position, Quaternion.LookRotation(look));
        u.gameObject.SetActive(true);
        u.Init(Team);
        Fx.Instance?.Dust(hit.position, 0.5f);
        if (index == 0) StartCoroutine(DoorPop());
    }

    IEnumerator DoorPop()
    {
        if (!visualRoot) yield break;
        Vector3 s0 = Vector3.one;
        yield return Ease.Tween(0.18f, k => { if (visualRoot) visualRoot.localScale = new Vector3(1f + 0.04f * Mathf.Sin(k * Mathf.PI), 1f - 0.05f * Mathf.Sin(k * Mathf.PI), 1f + 0.04f * Mathf.Sin(k * Mathf.PI)); }, x => x, unscaled: false);
    }

    IEnumerator Collapse()
    {
        Fx.Instance?.Dust(transform.position, 3f);
        Fx.Instance?.Burst(transform.position + Vector3.up * 2f, Palette.Stone, 30, 5f, 0.4f);
        Fx.Instance?.Shake(1.2f);
        Sfx.PlayAt("collapse", transform.position, 0.9f);
        foreach (var c in GetComponents<Collider>()) c.enabled = false;
        var obstacle = GetComponent<NavMeshObstacle>();
        if (obstacle) obstacle.enabled = false;
        if (visualRoot)
        {
            Vector3 p0 = visualRoot.localPosition;
            Quaternion r0 = visualRoot.localRotation;
            Quaternion r1 = Quaternion.Euler(Random.Range(-8f, 8f), 0f, Random.Range(-8f, 8f));
            yield return Ease.Tween(0.9f, k =>
            {
                if (!visualRoot) return;
                visualRoot.localPosition = p0 + Vector3.down * 3.2f * k;
                visualRoot.localRotation = Quaternion.Slerp(r0, r1, k);
            }, x => x * x, unscaled: false);
        }
        if (plot) plot.OnBuildingDestroyed();
        Destroy(gameObject);
    }
}
