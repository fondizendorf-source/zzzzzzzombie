using System.Collections;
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

    [Header("Вторая зона двойного оружия")]
    [Tooltip("Копия оружия в левой руке: наносит урон и показывает цифры, " +
             "но не дублирует звук замаха, хит-стоп и тряску камеры")]
    public bool secondaryZone = false;

    [Header("Дальний бой")]
    [Tooltip("Оружие стреляет снарядами вместо удара по радиусу")]
    public bool ranged = false;
    public float projectileSpeed = 45f;
    public float projectileLifetime = 4f;
    [Tooltip("Доля гравитации, действующая на снаряд. 0 — прямой полёт")]
    public float projectileGravity = 0.12f;
    public int projectilesPerShot = 1;
    [Tooltip("Полный угол разброса нескольких снарядов, градусы")]
    public float projectileSpread = 0f;
    [Range(0f, 1f)] public float projectileArmorPierce = 0.2f;
    [Tooltip("Точка вылета снаряда. Если пусто — центр оружия")]
    public Transform muzzle;

    private bool isWeaponActive = false;
    private readonly List<EnemyHealth> hitEnemiesThisAttack = new List<EnemyHealth>();
    private readonly List<EnemyHealth> sortedTargets = new List<EnemyHealth>();
    private PlayerAnimation playerAnimation;
    private WeaponTrailEffect trail;
    private Coroutine rangedRoutine;
    private ProceduralBowAim bowAim;
    private bool rangedDrawActive;

    // Урон стрелы растёт вместе с натяжением: от 35% до 100% базового.
    private const float RangedDrawDuration = 0.5f;
    private const float MinRangedDamageMultiplier = 0.35f;
    private float rangedDrawPower;
    private float rangedShotDamageMultiplier = 1f;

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

    /// <summary>Лук натянут и ждёт отпускания кнопки атаки.</summary>
    public bool IsRangedDrawActive => rangedDrawActive;

    /// <summary>Итоговый радиус последнего удара — для тестов и HUD.</summary>
    public float LastAttackRadius => activeRadius;

    /// <summary>Итоговая дуга последнего удара — для тестов и HUD.</summary>
    public float LastAttackArc => activeArc;

    /// <summary>Сколько целей задел последний удар. Не очищается до следующей атаки.</summary>
    public int LastHitCount => hitEnemiesThisAttack.Count;

    public float LastHitTime { get; private set; }

    public IReadOnlyList<EnemyHealth> LastHitEnemies => hitEnemiesThisAttack;

    public DamageType CurrentDamageType => EffectiveDamageType;

    /// <summary>Тип урона с учётом огненного баффа.</summary>
    public DamageType EffectiveDamageType =>
        PlayerBuffs.Instance != null && PlayerBuffs.Instance.FireWeaponActive
            ? DamageType.Fire
            : damageType;

    private void Awake()
    {
        playerAnimation = GetComponentInParent<PlayerAnimation>();
    }

    private void OnDisable()
    {
        rangedDrawActive = false;
        rangedDrawPower = 0f;
        rangedShotDamageMultiplier = 1f;

        if (rangedRoutine != null)
        {
            StopCoroutine(rangedRoutine);
            rangedRoutine = null;
        }

        if (bowAim != null)
        {
            bowAim.CancelDraw();
            bowAim = null;
        }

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

        // Вторая зона бьёт одновременно с основной: звук замаха уже есть.
        if (!secondaryZone) GameAudio.PlaySwing();

        if (trail != null) trail.SetActive(!ranged);

        if (ranged)
        {
            FireRanged();
            return;
        }

        // Основная проверка попаданий — по радиусу/дуге. OnTriggerEnter оставлен
        // как страховка для очень быстрых рывков зомби.
        TryDamageEnemiesInRadius();
    }

    /// <summary>
    /// Начинает натяжение лука. Стрела выпускается отдельно в ReleaseRangedAttack().
    /// Для не-дальнего оружия сразу открывает обычное окно удара.
    /// </summary>
    public void BeginRangedAttack()
    {
        if (!ranged)
        {
            StartAttackWindow();
            return;
        }

        if (rangedRoutine != null)
        {
            StopCoroutine(rangedRoutine);
            rangedRoutine = null;
        }

        bowAim = GetComponentInParent<ProceduralBowAim>();
        rangedDrawActive = true;
        rangedDrawPower = 0f;
        rangedShotDamageMultiplier = 1f;
        rangedRoutine = StartCoroutine(RangedDrawRoutine());
    }

    /// <summary>
    /// Отпускает тетиву и выпускает стрелу. Вызывается в момент отпускания
    /// кнопки атаки, а не в начале натяжения.
    /// </summary>
    public void ReleaseRangedAttack()
    {
        if (!ranged || !rangedDrawActive) return;

        rangedDrawActive = false;

        if (rangedRoutine != null)
        {
            StopCoroutine(rangedRoutine);
            rangedRoutine = null;
        }

        // Чем сильнее успели натянуть, тем выше урон; полное натяжение — 100%.
        rangedShotDamageMultiplier =
            Mathf.Lerp(MinRangedDamageMultiplier, 1f, Mathf.Clamp01(rangedDrawPower));

        if (bowAim != null) bowAim.ReleaseString();

        // Стрела вылетает ровно в момент отпускания кнопки.
        StartAttackWindow();

        rangedRoutine = StartCoroutine(RangedReleaseRoutine());
    }

    /// <summary>Прерывает натяжение, например при смене оружия.</summary>
    public void CancelRangedAttack()
    {
        rangedDrawActive = false;
        rangedDrawPower = 0f;
        rangedShotDamageMultiplier = 1f;

        if (rangedRoutine != null)
        {
            StopCoroutine(rangedRoutine);
            rangedRoutine = null;
        }

        if (bowAim != null)
        {
            bowAim.CancelDraw();
            bowAim = null;
        }

        EndAttackWindow();
    }

    private IEnumerator RangedDrawRoutine()
    {
        float elapsed = 0f;

        while (rangedDrawActive && elapsed < RangedDrawDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / RangedDrawDuration);

            rangedDrawPower = Mathf.SmoothStep(0f, 1f, t);

            if (bowAim != null)
            {
                bowAim.SetDraw(rangedDrawPower);
            }

            yield return null;
        }

        if (!rangedDrawActive) yield break;

        rangedDrawPower = 1f;
        if (bowAim != null) bowAim.SetDraw(1f);

        // Держим тетиву натянутой, пока игрок не отпустит кнопку.
        while (rangedDrawActive)
        {
            yield return null;
        }
    }

    private IEnumerator RangedReleaseRoutine()
    {
        const float releaseDuration = 0.17f;
        yield return new WaitForSeconds(releaseDuration);

        EndAttackWindow();
        rangedRoutine = null;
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
        if (ranged)
        {
            if (trail != null)
            {
                Destroy(trail.gameObject);
                trail = null;
            }
            return;
        }

        trail = WeaponTrailEffect.Attach(this, EffectiveDamageType);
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

        // Естественные связки: двуручный меч сильнее по замедленным шипами,
        // молот — по оглушённым целям.
        GameBalanceConfig balance = GameBalanceConfig.Load();
        bool isGreatsword = damageType == DamageType.Slashing && maxTargets >= 5;
        bool isHammer = damageType == DamageType.Blunt && spinAttack;
        if (isGreatsword && enemy.IsSlowed)
        {
            finalDamage *= 1f + Mathf.Max(0f, balance.greatswordTrapBonus);
        }
        if (isHammer && enemy.IsStunned)
        {
            finalDamage *= 1f + Mathf.Max(0f, balance.hammerStunnedBonus);
        }

        DamageType effectiveType = EffectiveDamageType;

        enemy.TakeDamage(new DamageInfo
        {
            amount = finalDamage,
            type = effectiveType,
            point = hitPoint,
            direction = hitDirection,
            armorPierce = armorPierce,
            shieldPierce = shieldPierce,
            staggerMultiplier = comboStaggerMultiplier,
            isFinisher = finisherAttack
        });

        // Заморозка от ледяного баффа: каждое попадание ненадолго сковывает цель.
        if (PlayerBuffs.Instance != null && PlayerBuffs.Instance.FrostWeaponActive)
        {
            enemy.Freeze(PlayerBuffs.Instance.FrostHitFreezeDuration);
        }

        LastHitTime = Time.time;
        hitEnemiesThisAttack.Add(enemy);

        // У копии в левой руке урон и цифры свои, а эффекты камеры
        // не должны срабатывать второй раз за тот же удар.
        if (secondaryZone || !firstHit) return;

        // Первое попадание даёт основной хит-стоп и тряску камеры.
        switch (effectiveType)
        {
            case DamageType.Blunt:
                GameTime.HitStop(0.085f, 0.10f);
                break;
            case DamageType.Piercing:
                GameTime.HitStop(0.045f, 0.07f);
                break;
            case DamageType.Fire:
                GameTime.HitStop(0.05f, 0.08f);
                break;
            default:
                GameTime.HitStop(0.055f, 0.08f);
                break;
        }

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null)
        {
            float shake = effectiveType == DamageType.Blunt ? 0.24f : 0.11f;
            if (spinAttack) shake += 0.06f;
            camera.AddShake(shake);
        }
    }

    /// <summary>
    /// Выстрел из лука. Направление берётся из центра экрана: так стрела летит
    /// туда, куда смотрит игрок, а не просто вперёд по горизонтали.
    /// </summary>
    private void FireRanged()
    {
        Vector3 origin = muzzle != null ? muzzle.position : transform.position;
        Vector3 direction = GetAimDirection(origin);

        int count = Mathf.Max(1, projectilesPerShot);
        float spread = Mathf.Max(0f, projectileSpread);

        float finalDamage = damage * comboDamageMultiplier * rangedShotDamageMultiplier;
        if (finisherAttack) finalDamage *= finisherDamageMultiplier;

        bool fire = PlayerBuffs.Instance != null && PlayerBuffs.Instance.FireWeaponActive;
        bool frost = PlayerBuffs.Instance != null && PlayerBuffs.Instance.FrostWeaponActive;
        float freezeDuration = PlayerBuffs.Instance != null
            ? PlayerBuffs.Instance.FrostHitFreezeDuration
            : 0f;

        for (int i = 0; i < count; i++)
        {
            float angle = count <= 1
                ? 0f
                : Mathf.Lerp(-spread * 0.5f, spread * 0.5f, i / (float)(count - 1));

            Vector3 shotDirection = Quaternion.AngleAxis(angle, Vector3.up) * direction;

            PlayerArrow.Spawn(origin, shotDirection, finalDamage, EffectiveDamageType,
                projectileSpeed, projectileLifetime, projectileGravity,
                fire, frost, freezeDuration, projectileArmorPierce, shieldPierce);
        }

        rangedShotDamageMultiplier = 1f;

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(0.05f);
    }

    private Vector3 GetAimDirection(Vector3 origin)
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));

            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);
            int ragdollLayer = LayerMask.NameToLayer("Ragdoll");
            if (ragdollLayer >= 0) mask &= ~(1 << ragdollLayer);

            Vector3 aimPoint = ray.GetPoint(60f);
            if (Physics.Raycast(ray, out RaycastHit hit, 200f, mask, QueryTriggerInteraction.Ignore))
            {
                aimPoint = hit.point;
            }

            Vector3 direction = aimPoint - origin;
            if (direction.sqrMagnitude > 0.01f)
            {
                direction.Normalize();
                // Страховка от выстрела себе за спину, если камера близко к стене.
                if (Vector3.Dot(direction, transform.root.forward) > 0.05f)
                {
                    return direction;
                }
            }
        }

        return transform.root.forward;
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
        if (ranged) return;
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
