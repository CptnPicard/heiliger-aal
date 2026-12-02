using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Mouse, touchpad and keyboard: click the ground (left or right) to walk, Q/Space
// or the HUD button to throw the Holy Hand Grenade, left-click one of your empty plots to
// pick a building, Esc to close the menu or pause, any key to start, R to restart.
public class InputRouter : MonoBehaviour
{
    public Camera cam;
    public Hero hero;
    public LayerMask clickMask = ~0;
    public float holdRepathInterval = 0.12f;

    float holdTimer;
    bool walkHeld;
    Transform aimRing;
    LineRenderer aimRim, rangeLine;
    Vector3? lastAim;
    float aimKeyDownAt;

    public static InputRouter Instance { get; private set; }
    public bool Aiming { get; private set; }

    void Awake() { Instance = this; }

    // HUD button: the next click on the ground throws the grenade there.
    public void BeginAim()
    {
        if (hero == null || !hero.GrenadeReady) { Sfx.Play("deny", 0.6f, 0f); return; }
        Sfx.Play("click", 0.6f, 0f);
        Hud.Instance?.CloseBuildMenu();
        Aiming = true;
        walkHeld = false;
        lastAim = null;
        aimKeyDownAt = 0f;
    }

    void CancelAim()
    {
        Aiming = false;
        if (aimRing) aimRing.gameObject.SetActive(false);
        if (aimRim) aimRim.gameObject.SetActive(false);
        if (rangeLine) rangeLine.gameObject.SetActive(false);
    }

    // League-style ground targeting: a thin circle shows the throw range around
    // the hero, a gold disc with rim shows where the grenade lands and what it hits.
    void EnsureRing()
    {
        if (aimRing || Fx.Instance == null || Fx.Instance.clickMarker == null || Fx.Instance.clickMarker.childCount == 0) return;
        var src = Fx.Instance.clickMarker.GetChild(0).GetComponent<Renderer>();
        var lineMat = new Material(src.sharedMaterial) { mainTexture = null, color = Color.white };

        aimRing = new GameObject("GrenadeAim").transform;
        var disc = Instantiate(src.gameObject, aimRing);
        disc.transform.localPosition = Vector3.zero;
        disc.transform.localScale = new Vector3(2.3f, 1f, 2.3f); // soft disc reaching the rim
        disc.GetComponent<Renderer>().material.color = Palette.WithAlpha(Palette.Gold, 0.38f);
        aimRim = Circle("GrenadeRim", null, lineMat, Palette.WithAlpha(Palette.Gold, 0.95f), 0.16f, local: false);
        aimRim.gameObject.SetActive(false);
        aimRing.gameObject.SetActive(false);

        rangeLine = Circle("GrenadeRange", null, lineMat, Palette.WithAlpha(Palette.AllyLight, 0.6f), 0.1f, local: false);
        rangeLine.gameObject.SetActive(false);
    }

    static LineRenderer Circle(string name, Transform parent, Material mat, Color c, float width, bool local = false)
    {
        var go = new GameObject(name);
        if (parent) go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.useWorldSpace = !local;
        lr.loop = true;
        lr.positionCount = 72;
        lr.widthMultiplier = width;
        lr.startColor = lr.endColor = c;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.alignment = LineAlignment.TransformZ;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        return lr;
    }

    // circle in the XZ plane; for a TransformZ-aligned line the points stay world/local XZ
    static void SetCircle(LineRenderer lr, Vector3 center, float radius)
    {
        int n = lr.positionCount;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            lr.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
    }

    void UpdateIndicators(bool hasHit, RaycastHit hit)
    {
        if (!aimRing || hero == null) return;
        rangeLine.gameObject.SetActive(true);
        Vector3 hp = hero.transform.position;
        SetCircle(rangeLine, new Vector3(hp.x, (hasHit ? hit.point.y : hp.y) + 0.08f, hp.z), hero.grenadeRange);
        if (hasHit) lastAim = hero.ClampAim(hit.point);
        aimRing.gameObject.SetActive(lastAim.HasValue);
        aimRim.gameObject.SetActive(lastAim.HasValue);
        if (lastAim.HasValue)
        {
            aimRing.position = lastAim.Value + Vector3.up * 0.09f;
            aimRing.localScale = Vector3.one * hero.grenadeRadius;
            SetCircle(aimRim, lastAim.Value + Vector3.up * 0.1f, hero.grenadeRadius);
            aimRim.widthMultiplier = 0.16f * (1f + 0.3f * Mathf.Sin(Time.unscaledTime * 9f));
        }
    }

    // Screen-space pick: the enemy whose on-screen footprint contains the pointer
    // (units preferred over buildings). Forgiving enough for a touchpad.
    Health PickEnemy(Vector2 mp)
    {
        Health best = null;
        float bestScore = 1f;
        float minPx = 22f * Screen.height / 1080f;
        var castle = GameLoop.Instance ? GameLoop.Instance.enemyCastle : null;
        foreach (var h in Health.All)
        {
            if (h.team != Team.Enemy || h.IsDead) continue;
            bool structure = h.isStructure;
            Vector3 c = h.transform.position + Vector3.up * (structure ? 1.6f : 0.8f);
            Vector3 sp = cam.WorldToScreenPoint(c);
            if (sp.z <= 0f) continue;
            float worldR = h.radius + (structure ? 0.4f : 0.75f);
            Vector3 edge = cam.WorldToScreenPoint(c + cam.transform.right * worldR);
            float pr = Mathf.Max(minPx, Vector2.Distance(sp, edge));
            float score = Vector2.Distance(mp, sp) / pr * (structure ? 1.25f : 1f);
            if (castle && h == castle.Health) score *= 1.1f;
            if (score < bestScore) { bestScore = score; best = h; }
        }
        return best;
    }

    static bool ctrlHeld(Keyboard kb) => kb != null && (kb.ctrlKey.isPressed || kb.leftMetaKey.isPressed || kb.rightMetaKey.isPressed);

    void TryThrow(Vector3 point)
    {
        if (hero != null && hero.ThrowGrenade(point)) { walkHeld = false; CancelAim(); }
        else Sfx.Play("deny", 0.6f, 0f);
    }

    void Update()
    {
        var loop = GameLoop.Instance;
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (loop == null) return;
        var hud = Hud.Instance;

        switch (loop.State)
        {
            case RunState.Ready:
                if ((kb != null && kb.anyKey.wasPressedThisFrame) ||
                    (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)))
                {
                    Sfx.Play("click", 0.6f, 0f);
                    loop.StartRun();
                }
                break;
            case RunState.Running:
                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    Sfx.Play("click", 0.6f, 0f);
                    if (Aiming) CancelAim();
                    else if (hud != null && hud.BuildMenuOpen) hud.CloseBuildMenu();
                    else loop.TogglePause();
                    break;
                }
                HandleMouse(mouse, hud);
                break;
            default:
                break;
        }
        if (loop.State != RunState.Running && Aiming) CancelAim();
        switch (loop.State)
        {
            case RunState.Paused:
                if (kb != null && kb.escapeKey.wasPressedThisFrame) { Sfx.Play("click", 0.6f, 0f); loop.TogglePause(); }
                break;
            case RunState.Won:
            case RunState.Lost:
                if (kb != null && (kb.rKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) loop.Restart();
                break;
        }
    }

    void HandleMouse(Mouse mouse, Hud hud)
    {
        if (mouse == null || cam == null) return;
        var kb = Keyboard.current;
        EnsureRing();
        if (hero != null && hero.IsDead && Aiming) CancelAim();
        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        bool hasHit = Physics.Raycast(ray, out var hit, 400f, clickMask, QueryTriggerInteraction.Ignore);

        // Q / Space works like a League ability key: press shows range and impact
        // area, left-click (or the key again) throws, right-click / Esc cancels.
        // Holding the key and letting go throws on release (quick cast with indicator).
        bool keyDown = kb != null && (kb.qKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame);
        bool keyUp = kb != null && (kb.qKey.wasReleasedThisFrame || kb.spaceKey.wasReleasedThisFrame);
        if (keyDown)
        {
            if (Aiming) { if (lastAim.HasValue) TryThrow(lastAim.Value); return; }
            BeginAim();
            aimKeyDownAt = Time.unscaledTime;
        }

        if (Aiming)
        {
            UpdateIndicators(hasHit && !overUI, hit);
            if (keyUp && aimKeyDownAt > 0f && Time.unscaledTime - aimKeyDownAt > 0.35f && lastAim.HasValue)
            {
                aimKeyDownAt = 0f;
                TryThrow(lastAim.Value);
                return;
            }
            if (keyUp) aimKeyDownAt = 0f;
            if (mouse.rightButton.wasPressedThisFrame || (ctrlHeld(kb) && mouse.leftButton.wasPressedThisFrame))
            {
                CancelAim(); // fall through: the click also walks, like in LoL
            }
            else
            {
                if (mouse.leftButton.wasPressedThisFrame && hasHit && !overUI) TryThrow(hero.ClampAim(hit.point));
                return;
            }
        }

        // click on an enemy (unit or building): attack it, like in LoL
        bool anyDown = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame;
        if (anyDown && !overUI && hero != null)
        {
            var foe = PickEnemy(mouse.position.ReadValue());
            if (foe != null)
            {
                hud?.CloseBuildMenu();
                hero.Attack(foe);
                Sfx.Play("click", 0.5f, 0f);
                walkHeld = false;
                return;
            }
        }

        if (overUI || !hasHit) return;

        var plot = hit.collider.GetComponentInParent<Plot>();
        bool ownEmptyPlot = plot != null && plot.team == Team.Ally && plot.CanBuild;
        if (ownEmptyPlot) plot.Hover();

        // Touchpad friendly: a plain click (or tap) on the ground walks too; a
        // two-finger tap or Ctrl+click counts as right-click. Holding keeps steering.
        bool ctrl = ctrlHeld(kb);
        bool leftDown = mouse.leftButton.wasPressedThisFrame;
        bool menuWasOpen = hud != null && hud.BuildMenuOpen;

        if (leftDown && ownEmptyPlot && !ctrl)
        {
            Sfx.Play("click", 0.6f, 0f);
            hud?.OpenBuildMenu(plot);
            walkHeld = false;
            return;
        }

        bool walkDown = mouse.rightButton.wasPressedThisFrame || leftDown;
        if (walkDown)
        {
            hud?.CloseBuildMenu();
            // a click that only closes the menu shouldn't send the hero off
            walkHeld = !(leftDown && menuWasOpen && !ctrl);
            if (!walkHeld) return;
        }
        bool held = mouse.rightButton.isPressed || mouse.leftButton.isPressed;
        if (!held) walkHeld = false;
        if (!walkHeld) return;

        holdTimer -= Time.unscaledDeltaTime;
        if (walkDown || holdTimer <= 0f)
        {
            holdTimer = holdRepathInterval;
            if (NavMesh.SamplePosition(hit.point, out var nav, 2.5f, NavMesh.AllAreas))
            {
                hero.MoveTo(nav.position);
                if (walkDown) Fx.Instance?.MarkClick(nav.position);
            }
        }
    }
}
