using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Mouse and keyboard: right-click to walk, left-click one of your empty plots to
// pick a building, Esc to close the menu or pause, any key to start, R to restart.
public class InputRouter : MonoBehaviour
{
    public Camera cam;
    public Hero hero;
    public LayerMask clickMask = ~0;
    public float holdRepathInterval = 0.12f;

    float holdTimer;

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

        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (ownEmptyPlot) { Sfx.Play("click", 0.6f, 0f); hud?.OpenBuildMenu(plot); }
            else hud?.CloseBuildMenu();
        }

        bool rightDown = mouse.rightButton.wasPressedThisFrame;
        if (mouse.rightButton.isPressed) holdTimer -= Time.unscaledDeltaTime;
        if (rightDown || (mouse.rightButton.isPressed && holdTimer <= 0f))
        {
            holdTimer = holdRepathInterval;
            if (rightDown) hud?.CloseBuildMenu();
            if (NavMesh.SamplePosition(hit.point, out var nav, 2.5f, NavMesh.AllAreas))
            {
                hero.MoveTo(nav.position);
                if (rightDown) Fx.Instance?.MarkClick(nav.position);
            }
        }
    }
}
