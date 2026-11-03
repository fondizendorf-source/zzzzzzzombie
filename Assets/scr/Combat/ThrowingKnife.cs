using UnityEngine;

/// <summary>
/// Летящий метательный нож. Двигается вручную (без Rigidbody), чтобы попадание
/// было предсказуемым: каждый кадр проверяет отрезок пути и втыкается в цель.
/// Урон колющий, поэтому по боссам проходит с повышенным уроном.
/// </summary>
public class ThrowingKnife : MonoBehaviour
{
    [Header("Визуал")]
    [Tooltip("Скорость вращения ножа вокруг оси полёта, град/с. 0 — не вращается")]
    public float tumbleSpeed = 900f;

    private Vector3 velocity;
    private float damage;
    private float lifetime;
    private float spinAngle;
    private bool launched;
    private bool stuck;
    private LayerMask hitMask;

    /// <summary>Нож воткнулся в цель или поверхность и больше не летит.</summary>
    public bool IsStuck => stuck;

    /// <summary>Текущий урон (для автотестов).</summary>
    public float Damage => damage;

    public void Launch(Vector3 position, Vector3 direction, float speed, float hitDamage, float lifeSeconds)
    {
        transform.position = position;
        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);

        velocity = direction.normalized * Mathf.Max(1f, speed);
        damage = Mathf.Max(0f, hitDamage);
        lifetime = Mathf.Max(0.1f, lifeSeconds);
        spinAngle = 0f;
        launched = true;
        stuck = false;

        int playerLayer = LayerMask.NameToLayer("Player");
        hitMask = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;
    }

    private void Update()
    {
        if (!launched) return;

        if (stuck)
        {
            lifetime -= Time.deltaTime;
            if (lifetime <= 0f) Destroy(gameObject);
            return;
        }

        float step = velocity.magnitude * Time.deltaTime;
        Vector3 direction = velocity.normalized;

        if (step > 0.0001f &&
            Physics.Raycast(transform.position, direction, out RaycastHit hit, step + 0.08f,
                hitMask, QueryTriggerInteraction.Ignore))
        {
            EnemyHealth enemy = hit.collider.GetComponent<EnemyHealth>();
            if (enemy == null) enemy = hit.collider.GetComponentInParent<EnemyHealth>();

            if (enemy != null && !enemy.IsDead)
            {
                enemy.TakeDamage(new DamageInfo
                {
                    amount = damage,
                    type = DamageType.Piercing,
                    point = hit.point,
                    direction = direction,
                    fromProjectile = true
                });

                Stick(hit.point, direction, enemy.transform, 2.5f);
                return;
            }

            if (hit.collider.GetComponentInParent<PlayerHealth>() == null)
            {
                Stick(hit.point, direction, null, 2f);
                return;
            }
        }

        transform.position += velocity * Time.deltaTime;

        if (tumbleSpeed > 0.01f)
        {
            spinAngle = Mathf.Repeat(spinAngle + tumbleSpeed * Time.deltaTime, 360f);
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up) *
                                 Quaternion.Euler(0f, 0f, spinAngle);
        }

        // Лёгкая гравитация: на большой дистанции нож заметно проседает.
        velocity += Physics.gravity * 0.10f * Time.deltaTime;

        lifetime -= Time.deltaTime;
        if (lifetime <= 0f) Destroy(gameObject);
    }

    private void Stick(Vector3 point, Vector3 direction, Transform parent, float stickLife)
    {
        stuck = true;
        lifetime = stickLife;

        transform.position = point - direction * 0.03f;
        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        transform.Rotate(0f, 0f, Random.Range(-12f, 12f), Space.Self);

        if (parent != null)
        {
            transform.SetParent(parent, true);
        }
    }
}
