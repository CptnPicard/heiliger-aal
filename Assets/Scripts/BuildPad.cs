using System.Collections;
using UnityEngine;

// A spot next to the lane where a tower can be built (left-click, costs gold).
public class BuildPad : MonoBehaviour
{
    public Tower towerTemplate;
    public Renderer rim;
    public Transform ghost;

    public bool HasTower => tower != null;

    Tower tower;
    bool hovered;
    MaterialPropertyBlock mpb;

    void Update()
    {
        if (ghost) ghost.gameObject.SetActive(hovered && !HasTower);
        if (rim)
        {
            mpb ??= new MaterialPropertyBlock();
            bool canAfford = GameLoop.Instance && GameLoop.Instance.Gold >= GameLoop.Instance.towerCost;
            Color c = HasTower ? Palette.Stone : (canAfford ? Palette.Gold : Palette.LaneEdge);
            float pulse = HasTower ? 0f : (hovered ? 1.6f : 0.4f + 0.3f * Mathf.Sin(Time.time * 3f));
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_EmissionColor", c * pulse);
            rim.SetPropertyBlock(mpb);
        }
        hovered = false;
    }

    public void Hover()
    {
        hovered = true;
        if (tower) tower.ShowRange(true);
    }

    public bool TryBuild()
    {
        var loop = GameLoop.Instance;
        if (HasTower || loop == null || loop.State != RunState.Running) return false;
        if (!loop.TrySpend(loop.towerCost))
        {
            Sfx.Play("deny", 0.6f, 0f);
            Hud.Instance?.FloatText(transform.position + Vector3.up * 2f, "Zu wenig Gold", Palette.Enemy);
            return false;
        }
        tower = Instantiate(towerTemplate, transform.position, Quaternion.identity);
        tower.gameObject.SetActive(true);
        tower.Pad = this;
        loop.OnTowerBuilt();
        StartCoroutine(Rise(tower.transform));
        Fx.Instance?.Burst(transform.position + Vector3.up * 0.5f, Palette.Gold, 18, 3.5f);
        Fx.Instance?.Shake(0.5f);
        Sfx.Play("build", 0.9f);
        Hud.Instance?.FloatText(transform.position + Vector3.up * 2f, "-" + loop.towerCost, Palette.Gold);
        return true;
    }

    public void OnTowerLost() => tower = null;

    IEnumerator Rise(Transform t)
    {
        yield return Ease.Tween(0.35f, k =>
        {
            if (t) t.localScale = new Vector3(Mathf.Lerp(0.6f, 1f, k), k, Mathf.Lerp(0.6f, 1f, k));
        }, Ease.OutBack, unscaled: false);
    }
}
