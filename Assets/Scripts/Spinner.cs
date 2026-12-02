using UnityEngine;

// Slow spin and bob for decorative things (the star over the stable, gems).
public class Spinner : MonoBehaviour
{
    public Vector3 degreesPerSecond = new Vector3(0f, 40f, 0f);
    public float bobAmplitude = 0.15f;
    public float bobSpeed = 1.5f;

    Vector3 basePos;
    float seed;

    void Awake()
    {
        basePos = transform.localPosition;
        seed = Random.value * 10f;
    }

    void Update()
    {
        transform.Rotate(degreesPerSecond * Time.deltaTime, Space.Self);
        transform.localPosition = basePos + Vector3.up * Mathf.Sin(Time.time * bobSpeed + seed) * bobAmplitude;
    }
}
