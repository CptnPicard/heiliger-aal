using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

// Free strategy camera: the gameplay Cinemachine camera follows this pivot.
// Arrow keys or the screen edge pan, the mouse wheel (or two fingers on the
// touchpad, up and down) zooms, the middle mouse button drags the map.
public class RtsCamera : MonoBehaviour
{
    public CinemachinePositionComposer composer;
    public float panSpeed = 30f;
    public float edgePixels = 10f;
    public float minDistance = 14f, maxDistance = 100f;
    public Vector2 xRange = new Vector2(-48f, 48f);
    public Vector2 zRange = new Vector2(-17f, 15f);

    public static RtsCamera Instance { get; private set; }

    float distance;
    Vector3? dragAnchor;

    void Awake()
    {
        Instance = this;
        distance = composer ? composer.CameraDistance : 26f;
    }

    public void JumpTo(Vector3 p)
    {
        transform.position = Clamp(new Vector3(p.x, 0f, p.z - 2f));
    }

    Vector3 Clamp(Vector3 p) => new Vector3(Mathf.Clamp(p.x, xRange.x, xRange.y), 0f, Mathf.Clamp(p.z, zRange.x, zRange.y));

    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running) return;
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        float dt = Time.unscaledDeltaTime;
        Vector3 move = Vector3.zero;

        if (kb != null)
        {
            if (kb.leftArrowKey.isPressed) move.x -= 1f;
            if (kb.rightArrowKey.isPressed) move.x += 1f;
            if (kb.upArrowKey.isPressed) move.z += 1f;
            if (kb.downArrowKey.isPressed) move.z -= 1f;
        }

        if (mouse != null)
        {
            Vector2 mp = mouse.position.ReadValue();
            bool inside = mp.x >= 0 && mp.y >= 0 && mp.x <= Screen.width && mp.y <= Screen.height;
            bool selecting = InputRouter.Instance != null && InputRouter.Instance.Dragging;
            if (inside && Application.isFocused && !selecting)
            {
                if (mp.x <= edgePixels) move.x -= 1f;
                if (mp.x >= Screen.width - edgePixels) move.x += 1f;
                if (mp.y <= edgePixels) move.z -= 1f;
                if (mp.y >= Screen.height - edgePixels) move.z += 1f;
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                // in steps of a share of the distance: as quick far out as close in
                distance = Mathf.Clamp(distance * Mathf.Exp(-Mathf.Sign(scroll) * Mathf.Min(Mathf.Abs(scroll), 120f) * 0.0013f), minDistance, maxDistance);

            // middle mouse: grab the ground and drag it
            var cam = Camera.main;
            if (cam && mouse.middleButton.isPressed)
            {
                var plane = new Plane(Vector3.up, Vector3.zero);
                Ray ray = cam.ScreenPointToRay(mp);
                if (plane.Raycast(ray, out float enter))
                {
                    Vector3 hit = ray.GetPoint(enter);
                    if (dragAnchor.HasValue) transform.position = Clamp(transform.position + (dragAnchor.Value - hit));
                    else dragAnchor = hit;
                }
            }
            else dragAnchor = null;
        }

        float speed = panSpeed * Mathf.Lerp(0.7f, 1.3f, Mathf.InverseLerp(minDistance, maxDistance, distance));
        if (move.sqrMagnitude > 0f) transform.position = Clamp(transform.position + move.normalized * speed * dt);
        if (composer) composer.CameraDistance = Mathf.Lerp(composer.CameraDistance, distance, 1f - Mathf.Exp(-12f * dt));
    }
}
