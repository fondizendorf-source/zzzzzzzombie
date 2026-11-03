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

    /// <summary>Сколько целей задел последний удар. Не очищается до следующей атаки.</summary>
    public int LastHitCount => hitEnemiesThisAttack.Count;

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
        GameAudio.PlaySwing();

        if (trail != null) trail.SetActive(true);

        // Основная проверка попаданий — по радиусу/дуге. OnTriggerEnter оставлен
        // как страховка для очень быстрых рывков зомби.
        TryDamageEnemiesInRadius();
    }

    public void EndAttackWindow()
    {
        isWeaponActive = false;
        if (trail != null) trail.SetActive(false);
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
            if (toEnemy.magnitude > hitRadius) continue;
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

        Vector3 hitDirection = (enemy.AimPoint - transform.position).normalized;

        enemy.TakeDamage(new DamageInfo
        {
            amount = damage,
            type = damageType,
            point = enemy.AimPoint,
            direction = hitDirection
        });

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

    private bool IsInsideArc(Vector3 toEnemy)
    {
        if (attackArc >= 359f) return true;
        if (spinAttack) return true;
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
        if (toEnemy.magnitude > hitRadius || !IsInsideArc(toEnemy)) return;

        DealDamage(enemy);
    }
}
