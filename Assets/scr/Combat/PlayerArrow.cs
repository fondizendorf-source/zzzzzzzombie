using UnityEngine;

/// <summary>
/// Стрела игрока. Летит по отрезку пути и втыкается в первую цель или
/// поверхность. Огненные стрелы поджигают, ледяные — замораживают.
/// </summary>
public class PlayerArrow : MonoBehaviour
{
    [Header("Полёт")]
    [Tooltip("Насколько сильно гравитация тянет стрелу вниз")]
    public float gravityScale = 0.12f;

    private Vector3 velocity;
    private float damage;
    private DamageType damageType;
    private float lifetime;
    private bool launched;
    private bool stuck;
    private bool frost;
    private float freezeDuration;
    private float armorPierce;
    private float shieldPierce;
    private LayerMask hitMask;

    public bool IsStuck => stuck;
    public float Damage => damage;
    public DamageType ArrowDamageType => damageType;
    public float ArmorPierce => armorPierce;
    public float ShieldPierce => shieldPierce;

    /// <summary>
    /// Создаёт стрелу с процедурной моделью. Огонь/лёд влияют только на визуал
    /// и дополнительный эффект; основной тип урона приходит с оружия.
    /// </summary>
    public static PlayerArrow Spawn(Vector3 position, Vector3 direction, float damage,
        DamageType type, float speed, float lifeSeconds, float gravity,
        bool fireVisual, bool frostVisual, float freezeSeconds)
    {
        return Spawn(position, direction, damage, type, speed, lifeSeconds, gravity,
            fireVisual, frostVisual, freezeSeconds, 0.2f, 0f);
    }

    public static PlayerArrow Spawn(Vector3 position, Vector3 direction, float damage,
        DamageType type, float speed, float lifeSeconds, float gravity,
        bool fireVisual, bool frostVisual, float freezeSeconds, float armorPierce,
        float shieldPierce)
    {
        GameObject go = ProceduralWeaponModels.CreateArrowVisual(fireVisual, frostVisual);
        go.name = "PlayerArrow";
        go.transform.position = position;

        Vector3 safeDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        go.transform.rotation = Quaternion.LookRotation(safeDirection, Vector3.up);

        PlayerArrow arrow = go.AddComponent<PlayerArrow>();
        arrow.Launch(safeDirection, damage, type, speed, lifeSeconds, gravity,
            frostVisual, freezeSeconds, armorPierce, shieldPierce);
        return arrow;
    }

    private void Launch(Vector3 direction, float hitDamage, DamageType type, float speed,
        float lifeSeconds, float gravity, bool frostVisual, float freezeSeconds,
        float armorPierceValue, float shieldPierceValue)
    {
        velocity = direction.normalized * Mathf.Max(1f, speed);
        damage = Mathf.Max(0f, hitDamage);
        damageType = type;
        lifetime = Mathf.Max(0.1f, lifeSeconds);
        gravityScale = Mathf.Max(0f, gravity);
        frost = frostVisual;
        freezeDuration = Mathf.Max(0f, freezeSeconds);
        armorPierce = Mathf.Clamp01(armorPierceValue);
        shieldPierce = Mathf.Clamp01(shieldPierceValue);
        launched = true;
        stuck = false;

        int playerLayer = LayerMask.NameToLayer("Player");
        hitMask = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;

        int ragdollLayer = LayerMask.NameToLayer("Ragdoll");
        if (ragdollLayer >= 0) hitMask &= ~(1 << ragdollLayer);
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
        Vector3 direction = velocity.sqrMagnitude > 0.0001f ? velocity.normalized : transform.forward;

        if (step > 0.0001f &&
            Physics.Raycast(transform.position, direction, out RaycastHit hit, step + 0.08f,
                hitMask, QueryTriggerInteraction.Ignore))
        {
            EnemyHealth enemy = hit.collider.GetComponent<EnemyHealth>();
            if (enemy == null) enemy = hit.collider.GetComponentInParent<EnemyHealth>();

            if (enemy != null && !enemy.IsDead)
            {
                float finalDamage = damage;
                if (enemy.IsTargetingBuilding)
                {
                    finalDamage *= 1f + Mathf.Max(0f, GameBalanceConfig.Load().bowBuildingTargetBonus);
                }

                enemy.TakeDamage(new DamageInfo
                {
                    amount = finalDamage,
                    type = damageType,
                    point = hit.point,
                    direction = direction,
                    fromProjectile = true,
                    armorPierce = armorPierce,
                    shieldPierce = shieldPierce
                });

                if (frost)
                {
                    enemy.Freeze(freezeDuration);
                }

                Stick(hit.point, direction, enemy.transform, 1.5f);
                return;
            }

            if (hit.collider.GetComponentInParent<PlayerHealth>() == null)
            {
                Stick(hit.point, direction, null, 2f);
                return;
            }
        }

        transform.position += velocity * Time.deltaTime;
        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);

        velocity += Physics.gravity * gravityScale * Time.deltaTime;

        lifetime -= Time.deltaTime;
        if (lifetime <= 0f) Destroy(gameObject);
    }

    private void Stick(Vector3 point, Vector3 direction, Transform parent, float stickLife)
    {
        stuck = true;
        lifetime = stickLife;

        transform.position = point - direction * 0.04f;
        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        transform.Rotate(0f, 0f, Random.Range(-10f, 10f), Space.Self);

        if (parent != null)
        {
            transform.SetParent(parent, true);
        }
    }
}
