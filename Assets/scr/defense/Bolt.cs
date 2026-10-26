using UnityEngine;

/// <summary>
/// Арбалетный болт: летит вперёд, пробивает ближайшего зомби и наносит урон.
/// </summary>
public class Bolt : MonoBehaviour
{
    [SerializeField] private float damage = 30f;
    [SerializeField] private float speed = 28f;
    [SerializeField] private float lifetime = 4f;

    private float lifeRemaining;
    private int enemyMask;

    private void Awake()
    {
        lifeRemaining = lifetime;

        int enemyLayer = LayerMask.NameToLayer("Enemy");
        enemyMask = enemyLayer != -1 ? 1 << enemyLayer : ~0;
    }

    public void Init(float newDamage, float newSpeed)
    {
        damage = newDamage;
        speed = newSpeed;
        lifeRemaining = lifetime;
    }

    private void Update()
    {
        float step = speed * Time.deltaTime;

        if (Physics.SphereCast(transform.position, 0.18f, transform.forward, out RaycastHit hit,
                step + 0.05f, enemyMask, QueryTriggerInteraction.Ignore))
        {
            EnemyHealth enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (enemy != null && !enemy.IsDead)
            {
                enemy.TakeDamage(damage);
                Destroy(gameObject);
                return;
            }
        }

        transform.position += transform.forward * step;

        lifeRemaining -= Time.deltaTime;
        if (lifeRemaining <= 0f) Destroy(gameObject);
    }
}
