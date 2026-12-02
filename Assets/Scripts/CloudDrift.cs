using UnityEngine;

// Drifts the cloud shadows across the map and wraps them around.
public class CloudDrift : MonoBehaviour
{
    public Vector3 velocity = new Vector3(1.4f, 0f, 0.35f);
    public float wrapX = 70f;
    public float wrapZ = 35f;

    void Update()
    {
        foreach (Transform c in transform)
        {
            Vector3 p = c.position + velocity * Time.deltaTime;
            if (p.x > wrapX) p.x -= wrapX * 2f;
            if (p.z > wrapZ) p.z -= wrapZ * 2f;
            c.position = p;
        }
    }
}
