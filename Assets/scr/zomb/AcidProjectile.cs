using UnityEngine;

/// <summary>
/// Кислотный снаряд плевуна. Летит по прямой, наносит урон игроку и постройкам.
/// </summary>
public class AcidProjectile : MonoBehaviour
{
    public float speed = 15f;
    public float lifetime = 4f;
    public float damage = 7f;
    public float radius = 0.18f;
    public Color splashColor = new Color(0.45f, 1f, 0.25f);

    private Vector3 direction = Vector3.forward;
    private float dieAt;
    private int hitMask;

    public void Launch(Vector3 newDirection, float newSpeed, float newDamage, Color color)
    {
        direction = newDirection.sqrMagnitude > 0.001f ? newDirection.normalized : Vector3.forward;
        speed = Mathf.Max(1f, newSpeed);
        damage = Mathf.Max(1f, newDamage);
        splashColor = color;
        dieAt = Time.time + Mathf.Max(0.2f, lifetime);

        int enemyLayer = LayerMask.NameToLayer("Enemy");
        // Снаряд не должен попадать в самого плевуна и других зомби.
        hitMask = enemyLayer >= 0 ? ~(1 << enemyLayer) : ~0;

        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;

        float step = speed * Time.deltaTime;

        if (Physics.SphereCast(transform.position, radius, direction, out RaycastHit hit,
                step, hitMask, QueryTriggerInteraction.Ignore))
        {
            Impact(hit.point, hit.collider);
            return;
        }

        transform.position += direction * step;

        if (Time.time >= dieAt)
        {
            Destroy(gameObject);
        }
    }

    private void Impact(Vector3 point, Collider collider)
    {
        PlayerHealth playerHealth = collider.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null && !playerHealth.IsDead)
        {
            playerHealth.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(damage)));
        }

        BuildingHealth building = collider.GetComponentInParent<BuildingHealth>();
        if (building != null && !building.IsDestroyed)
        {
            building.TakeDamage(damage);
        }

        CombatFeedback.AcidSplash(point, splashColor);
        Destroy(gameObject);
    }
}
