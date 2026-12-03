using UnityEngine;

// Cartoon googly eyes: each pupil hangs in its eye like a marble. It droops with
// gravity, swings against the owner's movement and rattles when the owner is hit.
// Pupils are children of their eye spheres (eye radius 0.5 in local units).
public class GooglyEyes : MonoBehaviour
{
    public Transform[] pupils;
    public float travel = 0.24f;     // how far a pupil may roll from the centre
    public float stiffness = 70f;
    public float damping = 7f;
    public float depth = 0.4f;       // pupil sits on the eye's front surface

    Vector2[] pos, vel;
    Vector3 lastPos, lastVel;
    bool primed;

    void Awake()
    {
        pos = new Vector2[pupils.Length];
        vel = new Vector2[pupils.Length];
        var h = GetComponent<Health>();
        if (h) h.Damaged += (_, __) => Rattle(5f);
    }

    public void Rattle(float strength)
    {
        if (vel == null) return;
        for (int i = 0; i < vel.Length; i++) vel[i] += Random.insideUnitCircle * strength;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || pupils.Length == 0 || !pupils[0] || !pupils[0].parent) return;

        // movement of the first eye stands for the whole head: walk, bob, turn
        Vector3 p = pupils[0].parent.position;
        Vector3 v = primed ? (p - lastPos) / dt : Vector3.zero;
        Vector3 a = primed ? Vector3.ClampMagnitude((v - lastVel) / dt, 120f) : Vector3.zero;
        lastPos = p;
        lastVel = v;
        primed = true;

        Vector3 pull = Vector3.down * 0.55f - a * 0.05f;
        for (int i = 0; i < pupils.Length; i++)
        {
            var pupil = pupils[i];
            if (!pupil) continue;
            Vector3 l = pupil.parent.InverseTransformDirection(pull);
            Vector2 target = Vector2.ClampMagnitude(new Vector2(l.x, l.y), 1f) * travel;
            vel[i] += (target - pos[i]) * stiffness * dt;
            vel[i] *= Mathf.Exp(-damping * dt);
            pos[i] += vel[i] * dt;
            if (pos[i].magnitude > travel)
            {
                // bounce off the rim of the eye
                Vector2 n = pos[i].normalized;
                pos[i] = n * travel;
                float into = Vector2.Dot(vel[i], n);
                if (into > 0f) vel[i] -= n * into * 1.5f;
            }
            pupil.localPosition = new Vector3(pos[i].x, pos[i].y, depth);
        }
    }
}
