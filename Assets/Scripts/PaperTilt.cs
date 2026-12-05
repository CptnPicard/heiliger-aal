using UnityEngine;

// A straight paper wall standing north-south: from the camera (looking north)
// it would show only its edge, so it tips over its foot line towards the
// camera, as far as needed to show its face but no more than `maxTilt`. When the
// camera passes over its line it flops over to the other side (with a little
// slack, so it does not flutter). Turns this transform about world z; the wall
// is not turned (walls stand unrotated on the chessboard).
public class PaperTilt : MonoBehaviour
{
    public float maxTilt = 55f;   // degrees from upright
    public float slack = 6f;      // degrees past overhead before it flops over
    public float speed = 360f;    // degrees per second
    public GameObject faceEast, faceWest; // the picture on each side: the one the camera sees is shown

    float tilt;   // + : top towards -x (face to the east), - : towards +x
    int side;     // which way it leans: +1, -1, 0 = not yet decided

    void OnEnable() { side = 0; Follow(true); }
    void LateUpdate() => Follow(false);

    void Follow(bool snap)
    {
        var cam = Camera.main;
        if (!cam) return;
        Vector3 d = cam.transform.position - transform.position;
        // the angle, seen along the wall, from the ground on the east (0) over
        // the top (90) to the ground on the west (180) at which the camera is
        float a = Mathf.Atan2(Mathf.Max(d.y, 0.01f), d.x) * Mathf.Rad2Deg;
        if (side == 0) side = a <= 90f ? 1 : -1;
        else if (side > 0 && a > 90f + slack) side = -1;
        else if (side < 0 && a < 90f - slack) side = 1;
        float target = side > 0 ? Mathf.Min(a, maxTilt) : -Mathf.Min(180f - a, maxTilt);
        tilt = snap ? target : Mathf.MoveTowards(tilt, target, speed * Time.unscaledDeltaTime);
        transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
        bool east = tilt > 0f || (tilt == 0f && side > 0);
        if (faceEast && faceEast.activeSelf != east) faceEast.SetActive(east);
        if (faceWest && faceWest.activeSelf == east) faceWest.SetActive(!east);
    }
}
