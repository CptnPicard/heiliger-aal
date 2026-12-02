using UnityEngine;
using UnityEngine.Pool;

// A homing bolt fired by the hero and the castle archers. Pooled by Fx.
public class Projectile : MonoBehaviour
{
    public float speed = 22f;
    public Renderer body;

    Health target;
    float damage;
    bool byHero;
    IObjectPool<Projectile> pool;
    Vector3 lastTargetPos;
    float life;
    MaterialPropertyBlock mpb;

    public void Launch(Vector3 from, Health t, float dmg, Color color, IObjectPool<Projectile> owner, bool fromHero = false)
    {
        byHero = fromHero;
        transform.position = from;
        target = t;
        damage = dmg;
        pool = owner;
        life = 0f;
        lastTargetPos = t ? t.transform.position : from;
        if (body)
        {
            mpb ??= new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", color);
            mpb.SetColor("_EmissionColor", color * 2.2f);
            body.SetPropertyBlock(mpb);
        }
    }

    void Update()
    {
        life += Time.deltaTime;
        if (target && !target.IsDead) lastTargetPos = target.transform.position + Vector3.up * 0.8f;
        Vector3 to = lastTargetPos - transform.position;
        float step = speed * Time.deltaTime;
        if (to.magnitude <= step || life > 3f)
        {
            if (target && !target.IsDead)
            {
                target.TakeDamage(damage, byHero);
                Fx.Instance?.Burst(transform.position, Palette.Gold, 4, 2f, 0.15f);
                Sfx.PlayAt("hit", transform.position, 0.35f);
            }
            pool?.Release(this);
            return;
        }
        transform.position += to.normalized * step;
        transform.rotation = Quaternion.LookRotation(to);
    }
}
