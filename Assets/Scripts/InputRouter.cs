using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Mouse, touchpad and keyboard: click the ground (left or right) to walk, left-click one of your empty plots to
// pick a building, Esc to close the menu or pause, any key to start, R to restart.
public class InputRouter : MonoBehaviour
{
    public Camera cam;
    public Hero hero;
    public LayerMask clickMask = ~0;
    public float holdRepathInterval = 0.12f;

    float holdTimer;
    bool walkHeld;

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
                    if (hud != null && hud.BuildMenuOpen) hud.CloseBuildMenu();
                    else loop.TogglePause();
                    break;
                }
                HandleMouse(mouse, hud);
                break;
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
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        if (!Physics.Raycast(ray, out var hit, 400f, clickMask, QueryTriggerInteraction.Ignore)) return;

        var plot = hit.collider.GetComponentInParent<Plot>();
        bool ownEmptyPlot = plot != null && plot.team == Team.Ally && plot.CanBuild;
        if (ownEmptyPlot) plot.Hover();

        // Touchpad friendly: a plain click (or tap) on the ground walks too; a
        // two-finger tap or Ctrl+click counts as right-click. Holding keeps steering.
        var kb = Keyboard.current;
        bool ctrl = kb != null && (kb.ctrlKey.isPressed || kb.leftMetaKey.isPressed || kb.rightMetaKey.isPressed);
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
