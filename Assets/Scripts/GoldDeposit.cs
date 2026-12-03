using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A gold vein in the ground. Worth nothing until someone builds a Goldmine on
// it; then Knechte carry its gold to their Haupthaus, until it runs dry.
public class GoldDeposit : MonoBehaviour
{
    public static readonly List<GoldDeposit> All = new List<GoldDeposit>();

    public int amount = 2500;
    public Transform visual;      // the glittering rock, hidden under a mine
    public Transform[] shards;    // shrink as the vein empties

    public Building Mine { get; private set; }
    public int Max { get; private set; }
    public bool Empty => amount <= 0;

    NavMeshObstacle obstacle;
    Vector3[] shardScale;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    void Awake()
    {
        Max = amount;
        obstacle = GetComponent<NavMeshObstacle>();
        shardScale = new Vector3[shards != null ? shards.Length : 0];
        for (int i = 0; i < shardScale.Length; i++) shardScale[i] = shards[i].localScale;
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public bool Free => Mine == null && !Empty;

    public void Attach(Building mine)
    {
        Mine = mine;
        if (visual) visual.gameObject.SetActive(mine == null);
        if (obstacle) obstacle.enabled = mine == null;
    }

    public int Take(int want)
    {
        int got = Mathf.Min(want, amount);
        amount -= got;
        float k = Max > 0 ? Mathf.Clamp01((float)amount / Max) : 0f;
        for (int i = 0; i < shardScale.Length; i++)
            if (shards[i]) shards[i].localScale = shardScale[i] * Mathf.Lerp(0.25f, 1f, k);
        if (amount <= 0 && got > 0)
        {
            var team = Mine ? Mine.Team : Team.Ally;
            if (team == Team.Ally) Hud.Instance?.Notice("Die Goldmine ist erschöpft", Palette.Gold);
            Fx.Instance?.Dust(transform.position, 1.5f);
        }
        return got;
    }

    public static GoldDeposit Nearest(Vector3 p, float range)
    {
        GoldDeposit best = null;
        float bestD = range;
        foreach (var d in All)
        {
            float dist = (d.transform.position - p).Flat().magnitude;
            if (dist < bestD) { bestD = dist; best = d; }
        }
        return best;
    }
}
