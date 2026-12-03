using Unity.Cinemachine;
using UnityEngine;

// Switches between the title wide shot (slow drift over the map) and the
// gameplay camera that follows the RtsCamera pivot.
public class CameraDirector : MonoBehaviour
{
    public CinemachineCamera titleCam;
    public CinemachineCamera gameCam;
    public Vector3 mapCenter = new Vector3(0f, 0f, 0f);
    public float titleYawRange = 14f;
    public float titleYawSpeed = 5f; // degrees per second, roughly

    Vector3 titleOffset;

    void Start()
    {
        titleOffset = titleCam.transform.position - mapCenter;
        GameLoop.Instance.StateChanged += OnState;
        OnState(GameLoop.Instance.State);
    }

    void OnDestroy()
    {
        if (GameLoop.Instance) GameLoop.Instance.StateChanged -= OnState;
    }

    void OnState(RunState s)
    {
        titleCam.Priority = s == RunState.Ready ? 20 : 0;
        gameCam.Priority = 10;
    }

    void Update()
    {
        if (titleCam.Priority.Value <= 0) return;
        float yaw = Mathf.Sin(Time.unscaledTime * titleYawSpeed / titleYawRange) * titleYawRange;
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        titleCam.transform.position = mapCenter + q * titleOffset;
        titleCam.transform.rotation = Quaternion.LookRotation(mapCenter - titleCam.transform.position + Vector3.up * 2f);
    }
}
