using System.Collections;
using UnityEngine;

public enum PlotState { Empty, Built, Ruined }

// A building plot next to a castle. Each plot can be built exactly once.
public class Plot : MonoBehaviour
{
    public Team team;
    public Renderer rim;
    public GameObject rubble;

    public PlotState State { get; private set; } = PlotState.Empty;
    public Building Current { get; private set; }
    public bool CanBuild => State == PlotState.Empty;

    bool hovered;
    MaterialPropertyBlock mpb;

    void Update()
    {
        if (rim)
        {
            mpb ??= new MaterialPropertyBlock();
            bool show = team == Team.Ally && State == PlotState.Empty;
            rim.enabled = show;
            if (show)
            {
                var loop = GameLoop.Instance;
                bool affordable = loop != null && loop.buildings != null && loop.buildings.Length > 0 && loop.Gold >= Cheapest(loop);
                Color c = affordable ? Palette.Gold : Palette.LaneEdge;
                float pulse = hovered ? 1.8f : 0.35f + 0.3f * Mathf.Sin(Time.time * 3f);
                mpb.SetColor("_BaseColor", c);
                mpb.SetColor("_EmissionColor", c * pulse);
                rim.SetPropertyBlock(mpb);
            }
        }
        hovered = false;
    }

    static int Cheapest(GameLoop loop)
    {
        int min = int.MaxValue;
        foreach (var d in loop.buildings) min = Mathf.Min(min, d.cost);
        return min;
    }

    public void Hover() => hovered = true;

    public bool Build(BuildingDef def)
    {
        if (!CanBuild || def == null || def.template == null) return false;
        var b = Instantiate(def.template, transform.position, transform.rotation);
        b.gameObject.SetActive(true);
        b.Init(team, def, this);
        Current = b;
        State = PlotState.Built;
        StartCoroutine(Rise(b.transform));
        Fx.Instance?.Dust(transform.position, 2f);
        Fx.Instance?.Burst(transform.position + Vector3.up, Palette.TeamColor(team), 16, 4f);
        Sfx.PlayAt("build", transform.position, 0.9f);
        return true;
    }

    public void OnBuildingDestroyed()
    {
        Current = null;
        State = PlotState.Ruined;
        if (rubble) rubble.SetActive(true);
    }

    IEnumerator Rise(Transform t)
    {
        yield return Ease.Tween(0.45f, k =>
        {
            if (t) t.localScale = new Vector3(Mathf.Lerp(0.7f, 1f, k), Mathf.Max(0.01f, k), Mathf.Lerp(0.7f, 1f, k));
        }, Ease.OutBack, unscaled: false);
    }
}
