using UnityEngine;

/// <summary>
/// Щит зомби: держит фронтальные удары, пока не разрушится.
/// Копьё пробивает щит, молот ломает его быстро, обычный меч почти не проходит.
/// </summary>
public class ZombieShield : MonoBehaviour
{
    [Header("Прочность")]
    public float shieldHealth = 120f;
    [Range(0f, 0.95f)] public float blockReduction = 0.8f;
    [Tooltip("Полный угол защиты спереди, градусы")]
    public float frontAngle = 150f;

    private GameObject shieldVisual;
    private float maxShieldHealth;
    private bool broken;

    public bool IsBroken => broken || shieldHealth <= 0f;
    public float ShieldHealth => Mathf.Max(0f, shieldHealth);
    public float MaxShieldHealth => maxShieldHealth;

    public void Init(GameObject visual, float health)
    {
        shieldVisual = visual;
        maxShieldHealth = Mathf.Max(20f, health);
        shieldHealth = maxShieldHealth;
        broken = false;
    }

    /// <summary>
    /// Возвращает урон, который прошёл через щит. Вызывается из EnemyHealth
    /// до применения брони.
    /// </summary>
    public float Absorb(float amount, DamageInfo info)
    {
        if (IsBroken) return amount;
        if (amount <= 0f) return amount;

        Vector3 toHit = info.point - transform.position;
        toHit.y = 0f;

        Vector3 forward = transform.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        if (toHit.sqrMagnitude < 0.001f) toHit = forward;

        if (Vector3.Angle(forward, toHit) > frontAngle * 0.5f)
        {
            return amount;
        }

        float pierce = Mathf.Clamp01(info.shieldPierce);
        float blocked = amount * blockReduction * (1f - pierce);
        float through = Mathf.Max(0f, amount - blocked);

        // Щит изнашивается от любого фронтального попадания.
        float wear = amount * (0.34f + 0.2f * (1f - pierce));
        shieldHealth -= wear;

        if (shieldHealth <= 0f)
        {
            Break();
        }
        else if (blocked > 0.5f)
        {
            CombatFeedback.ShieldBlock(info.point);
        }

        return through;
    }

    public void Break()
    {
        if (broken) return;
        broken = true;
        shieldHealth = 0f;

        if (shieldVisual != null) shieldVisual.SetActive(false);

        CombatFeedback.ShieldBreak(transform.position + Vector3.up * 1.1f);
        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(0.18f);
    }
}
