using UnityEngine;

// Paper cut-outs always show their picture to the camera (which never turns),
// leaning back a little so they read better from above. Units flip the picture
// to look where they walk.
public class PaperFacing : MonoBehaviour
{
    public const float Lean = 22f;
    public static readonly Quaternion Facing = Quaternion.Euler(Lean, 0f, 0f);

    [Tooltip("The object that turns: the unit or building root.")]
    public Transform root;
    public bool flip;
    float side = 1f;

    void LateUpdate()
    {
        var r = root ? root : transform.parent;
        if (!r) return;
        transform.localRotation = Quaternion.Inverse(r.rotation) * Facing;
        if (!flip) return;
        float fx = r.forward.x;
        if (fx > 0.3f) side = 1f;
        else if (fx < -0.3f) side = -1f;
        var s = transform.localScale;
        if (Mathf.Sign(s.x) != side) transform.localScale = new Vector3(Mathf.Abs(s.x) * side, s.y, s.z);
    }
}
