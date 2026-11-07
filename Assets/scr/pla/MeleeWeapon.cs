using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Зона удара оружием. В момент события анимации собирает врагов в радиусе и дуге,
/// сортирует их по дистанции и бьёт не больше maxTargets (0 — без ограничения).
/// Тип урона задаёт поведение: кровотечение, бонус по боссам или мощный стан.
/// </summary>
public class MeleeWeapon : MonoBehaviour
{
    [Header("Характеристики удара")]
    public float damage = 25f;
    [Tooltip("Максимальная дистанция от оружия до груди зомби")]
    public float hitRadius = 2.5f;
    [Tooltip("Сектор удара в градусах. 360 — бьёт всех вокруг")]
    [Range(30f, 360f)] public float attackArc = 160f;

    [Header("Тип урона")]
    public DamageType damageType = DamageType.Slashing;
    [Tooltip("Сколько зомби может задеть один удар. 0 — без ограничения")]
    public int maxTargets = 3;
    [Tooltip("Круговой удар с процедурным пируэтом (молот)")]
    public bool spinAttack = false;

    private bool isWeaponActive = false;
    private readonly List<EnemyHealth> hitEnemiesThisAttack = new List<EnemyHealth>();
    private readonly List<EnemyHealth> sortedTargets = new List<EnemyHealth>();
    private PlayerAnimation playerAnimation;
    private WeaponTrailEffect trail;

    // Параметры текущего шага комбо. Сбрасываются в конце окна удара.
    private float comboDamageMultiplier = 1f;
    private float comboRadiusMultiplier = 1f;
    private float comboArcMultiplier = 1f;
    private float comboStaggerMultiplier = 1f;
    private float finisherDamageMultiplier = 1f;
    private float armorPierce;
    private float shieldPierce;
    private bool finisherAttack;

    private float activeRadius;
    private float activeArc;

    private bool attackPrepared;
    private int preparedStepIndex = -1;

    /// <summary>Индекс последнего шага комбо (0–2), -1 — удар вне комбо.</summary>
    public int LastComboStepIndex { get; private set; } = -1;

    /// <summary>Был ли последний удар завершающим в комбо.</summary>
    public bool LastAttackWasFinisher { get; private set; }

    /// <summary>Итоговый радиус последнего удара — для тестов и HUD.</summary>
    public float LastAttackRadius => activeRadius;

    /// <summary>Итоговая дуга последнего удара — для тестов и HUD.</summary>
    public float LastAttackArc => activeArc;

    /// <summary>Сколько целей задел последний удар. Не очищается до следующей атаки.</summary>
    public int LastHitCount => hitEnemiesThisAttack.Count;

    public float LastHitTime { get; private set; }

    public IReadOnlyList<EnemyHealth> LastHitEnemies => hitEnemiesThisAttack;

    public DamageType CurrentDamageType => damageType;

    private void Awake()
    {
        playerAnimation = GetComponentInParent<PlayerAnimation>();
    }

    private void OnDisable()
    {
        if (trail != null) trail.SetActive(false);
    }

    public void StartAttackWindow()
    {
        isWeaponActive = true;
        hitEnemiesThisAttack.Clear();

        LastComboStepIndex = attackPrepared ? preparedStepIndex : -1;
        LastAttackWasFinisher = attackPrepared && finisherAttack;
        if (!attackPrepared) finisherAttack = false;
        attackPrepared = false;
        preparedStepIndex = -1;

        activeRadius = hitRadius * comboRadiusMultiplier;
        activeArc = Mathf.Clamp(attackArc * comboArcMultiplier, 30f, 360f);

        GameAudio.PlaySwing();

        if (trail != null) trail.SetActive(true);

        // Основная проверка попаданий — по радиусу/дуге. OnTriggerEnter оставлен
        // как страховка для очень быстрых рывков зомби.
        TryDamageEnemiesInRadius();
    }

    /// <summary>
    /// Готовит удар по данным шага комбо. Вызывается до анимационного события,
    /// чтобы урон, радиус и дуга соответствовали конкретному удару связки.
    /// </summary>
    public void PrepareAttack(WeaponComboStep step, int stepIndex, bool finisher,
        float finisherMultiplier, float newArmorPierce, float newShieldPierce)
    {
        comboDamageMultiplier = step != null ? Mathf.Max(0.35f, step.damageMultiplier) : 1f;
        comboRadiusMultiplier = step != null ? Mathf.Max(0.35f, step.radiusMultiplier) : 1f;
        comboArcMultiplier = step != null ? Mathf.Max(0.35f, step.arcMultiplier) : 1f;
        comboStaggerMultiplier = step != null ? Mathf.Max(0.35f, step.staggerMultiplier) : 1f;

        finisherAttack = finisher;
        finisherDamageMultiplier = finisher ? Mathf.Max(1f, finisherMultiplier) : 1f;
        armorPierce = Mathf.Clamp01(newArmorPierce);
        shieldPierce = Mathf.Clamp01(newShieldPierce);
        attackPrepared = true;
        preparedStepIndex = stepIndex;
    }

    public void EndAttackWindow()
    {
        isWeaponActive = false;
        if (trail != null) trail.SetActive(false);

        comboDamageMultiplier = 1f;
        comboRadiusMultiplier = 1f;
        comboArcMultiplier = 1f;
        comboStaggerMultiplier = 1f;
        finisherDamageMultiplier = 1f;
        armorPierce = 0f;
        shieldPierce = 0f;
    }

    /// <summary>Пересоздаёт след под текущую модель оружия и тип урона.</summary>
    public void RefreshTrail()
    {
        trail = WeaponTrailEffect.Attach(this, damageType);
    }

    private void TryDamageEnemiesInRadius()
    {
        EnemyHealth[] allEnemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        sortedTargets.Clear();

        Vector3 origin = transform.position;

        foreach (EnemyHealth enemy in allEnemies)
        {
            if (enemy == null || enemy.IsDead) continue;
            if (hitEnemiesThisAttack.Contains(enemy)) continue;

            Vector3 toEnemy = enemy.AimPoint - origin;
            if (toEnemy.magnitude > activeRadius) continue;
            if (!IsInsideArc(toEnemy)) continue;

            sortedTargets.Add(enemy);
        }

        // Ближайшие цели получают удар первыми — так лимит целей читается игроком.
        sortedTargets.Sort((a, b) =>
            ((a.AimPoint - origin).sqrMagnitude).CompareTo((b.AimPoint - origin).sqrMagnitude));

        int limit = maxTargets > 0 ? Mathf.Min(maxTargets, sortedTargets.Count) : sortedTargets.Count;

        for (int i = 0; i < limit; i++)
        {
            EnemyHealth enemy = sortedTargets[i];
            if (enemy == null || enemy.IsDead) continue;
            DealDamage(enemy);
        }

        sortedTargets.Clear();
    }

    private void DealDamage(EnemyHealth enemy)
    {
        bool firstHit = hitEnemiesThisAttack.Count == 0;

        Vector3 hitPoint = GetContactPoint(enemy, out Vector3 hitDirection);

        float finalDamage = damage * comboDamageMultiplier;
        if (finisherAttack) finalDamage *= finisherDamageMultiplier;

        enemy.TakeDamage(new DamageInfo
        {
            amount = finalDamage,
            type = damageType,
            point = hitPoint,
            direction = hitDirection,
            armorPierce = armorPierce,
            shieldPierce = shieldPierce,
            staggerMultiplier = comboStaggerMultiplier,
            isFinisher = finisherAttack
        });

        LastHitTime = Time.time;
        hitEnemiesThisAttack.Add(enemy);

        if (!firstHit) return;

        // Первое попадание даёт основной хит-стоп и тряску камеры.
        switch (damageType)
        {
            case DamageType.Blunt:
                GameTime.HitStop(0.085f, 0.10f);
                break;
            case DamageType.Piercing:
                GameTime.HitStop(0.045f, 0.07f);
                break;
            default:
                GameTime.HitStop(0.055f, 0.08f);
                break;
        }

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null)
        {
            float shake = damageType == DamageType.Blunt ? 0.24f : 0.11f;
            if (spinAttack) shake += 0.06f;
            camera.AddShake(shake);
        }
    }

    /// <summary>
    /// Точка контакта клинка с врагом. Именно сюда попадают искры и цифра урона,
    /// поэтому эффект появляется у оружия, а не в центре модели зомби.
    /// </summary>
    private Vector3 GetContactPoint(EnemyHealth enemy, out Vector3 direction)
    {
        Vector3 from = transform.position;
        Collider collider = enemy.GetComponent<Collider>();
        if (collider == null) collider = enemy.GetComponentInChildren<Collider>();

        Vector3 contact = from;

        if (collider != null && collider.enabled)
        {
            Vector3 closest = collider.ClosestPoint(from);
            // Если клинок уже внутри коллайдера, ClosestPoint возвращает сам from —
            // это и есть точка удара, эффект остаётся на оружии.
            contact = closest;
        }
        else
        {
            contact = enemy.AimPoint;
        }

        Vector3 delta = contact - from;
        if (delta.sqrMagnitude < 0.0001f)
        {
            delta = enemy.AimPoint - from;
        }

        direction = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector3.up;
        return contact;
    }

    private bool IsInsideArc(Vector3 toEnemy)
    {
        if (activeArc >= 359f) return true;
        if (playerAnimation != null && playerAnimation.IsSpinning) return true;

        toEnemy.y = 0f;
        if (toEnemy.sqrMagnitude < 0.0001f) return true;

        Vector3 forward = transform.root.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) return true;

        return Vector3.Angle(forward, toEnemy) <= attackArc * 0.5f;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isWeaponActive) return;
        if (maxTargets > 0 && hitEnemiesThisAttack.Count >= maxTargets) return;

        EnemyHealth enemy = other.GetComponent<EnemyHealth>();
        if (enemy == null) enemy = other.GetComponentInParent<EnemyHealth>();
        if (enemy == null || enemy.IsDead) return;
        if (hitEnemiesThisAttack.Contains(enemy)) return;

        Vector3 toEnemy = enemy.AimPoint - transform.position;
        if (toEnemy.magnitude > activeRadius || !IsInsideArc(toEnemy)) return;

        DealDamage(enemy);
    }
}
