using System.Collections;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.AI;

/// <summary>
/// Здоровье зомби, стан от удара, мгновенное разлетание на части при смерти
/// (без анимации смерти) и награда золотом.
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    [Header("Настройки здоровья")]
    [SerializeField] private float maxHealth = 100f;
    private float currentHealth;
    private bool configured = false;
    private bool isDying = false;

    private Animator animator;
    private Collider mainCollider;
    private NavMeshAgent agent;
    private ZombieAI zombieAI;
    private GameObject player;
    private readonly List<Transform> ragdollBones = new List<Transform>();

    [Header("Стан при получении урона")]
    [Tooltip("Сколько секунд зомби стоит оглушённый после удара")]
    [SerializeField] private float stunDuration = 0.35f;

    [Header("Настройки расчленёнки")]
    [Tooltip("Префаб куска мяса с Rigidbody и Collider")]
    [SerializeField] private GameObject meatChunkPrefab;

    [Header("Сила физического импульса")]
    [Tooltip("Для мощного отлёта ставьте значение в районе 30 - 50")]
    [SerializeField] private float explosionForce = 35f;

    [Header("Настройки награды")]
    [SerializeField] private int minGoldReward = 5;
    [SerializeField] private int maxGoldReward = 12;
    [SerializeField] private float goldMultiplier = 1f;

    [Header("Архетип")]
    [Tooltip("0 — брони нет, 0.5 — половина урона поглощается. Молот игнорирует половину брони.")]
    [Range(0f, 0.85f)] [SerializeField] private float damageResistance = 0f;

    private static readonly int HitHash = Animator.StringToHash("Hit");
    private bool hasHitParam;
    private ZombieShield shield;

    public bool IsDead => currentHealth <= 0f;
    public bool IsBoss { get; private set; }
    public float MaxHealth => maxHealth;
    public float CurrentHealth => currentHealth;
    public float Health01 => maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
    public float DamageResistance => damageResistance;
    public float GoldMultiplier => goldMultiplier;

    /// <summary>Последний тип полученного урона (для HUD, эффектов и тестов).</summary>
    public DamageType LastDamageType { get; private set; }

    /// <summary>Точка последнего попадания — именно сюда CombatFeedback ставит эффекты.</summary>
    public Vector3 LastDamagePoint { get; private set; }

    /// <summary>Урон последнего попадания после щита и брони.</summary>
    public float LastAppliedDamage { get; private set; }

    /// <summary>Длительность последнего стана — тупое оружие оглушает заметно сильнее.</summary>
    public float LastStunDuration { get; private set; }

    /// <summary>Событие смерти любого зомби: используется метательными ножами для пополнения.</summary>
    public static event System.Action<EnemyHealth> AnyZombieKilled;

    private static readonly List<EnemyHealth> activeEnemies = new List<EnemyHealth>();
    /// <summary>Все живые (и ещё не убранные из реестра) зомби в сцене.</summary>
    public static IReadOnlyList<EnemyHealth> ActiveEnemies => activeEnemies;

    private Coroutine bleedRoutine;
    private Coroutine burnRoutine;

    private float frozenUntil;
    private float slowUntil;
    private float slowPercent;
    private bool freezeTintApplied;
    private readonly List<Renderer> frozenRenderers = new List<Renderer>();
    private readonly List<MaterialPropertyBlock> frozenBlocks = new List<MaterialPropertyBlock>();
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    /// <summary>Зомби заморожен и не может двигаться/атаковать.</summary>
    public bool IsFrozen => Time.time < frozenUntil;

    /// <summary>Зомби замедлен шипами (0..1, доля снижения скорости).</summary>
    public bool IsSlowed => Time.time < slowUntil && slowPercent > 0f;
    public float SlowPercent => IsSlowed ? slowPercent : 0f;

    /// <summary>Оглушён ли зомби ударом (для связки с молотом).</summary>
    public bool IsStunned => zombieAI != null && zombieAI.IsStunned;

    /// <summary>Атакует ли зомби постройку (для связки с луком).</summary>
    public bool IsTargetingBuilding => zombieAI != null && zombieAI.IsTargetingBuilding;

    public BuildingHealth TargetBuilding => zombieAI != null ? zombieAI.TargetBuilding : null;

    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    /// <summary>Горит ли зомби от огненного урона.</summary>
    public bool IsBurning => burnRoutine != null;

    /// <summary>Точка прицеливания/попадания — грудь зомби с учётом масштаба босса.</summary>
    public Vector3 AimPoint => transform.position + Vector3.up * (1.0f * Mathf.Max(1f, transform.localScale.y));

    private void Awake()
    {
        if (LanMode.Client)
        {
            // WebGL-клиент только показывает зомби: боевая логика остаётся на хосте.
            currentHealth = maxHealth;
            return;
        }

        if (!configured)
        {
            currentHealth = maxHealth;
        }

        if (!activeEnemies.Contains(this)) activeEnemies.Add(this);

        animator = GetComponent<Animator>();
        mainCollider = GetComponent<Collider>();
        agent = GetComponent<NavMeshAgent>();
        zombieAI = GetComponent<ZombieAI>();

        CacheAnimatorParameters();

        player = GameObject.FindGameObjectWithTag("Player");

        Transform[] allTransforms = GetComponentsInChildren<Transform>();
        foreach (Transform t in allTransforms)
        {
            if (t != transform) ragdollBones.Add(t);
        }

        SetRagdollKinematic(true);
    }

    private void Update()
    {
        // Снимаем синий оттенок, когда заморозка закончилась.
        if (freezeTintApplied && Time.time >= frozenUntil)
        {
            ClearFreezeTint();
        }

        if (slowPercent > 0f && Time.time >= slowUntil)
        {
            slowPercent = 0f;
            if (zombieAI != null) zombieAI.OnSlowChanged();
        }
    }

    private void OnDestroy()
    {
        activeEnemies.Remove(this);
    }

    private void CacheAnimatorParameters()
    {
        if (animator == null) return;

        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == HitHash)
            {
                hasHitParam = true;
                break;
            }
        }
    }

    /// <summary>
    /// Настройка зомби для конкретной волны. Вызывается сразу после Instantiate.
    /// </summary>
    public void Configure(float health, float damage, float scale, bool boss, float speedMultiplier = 1f)
    {
        configured = true;
        IsBoss = boss;

        maxHealth = Mathf.Max(1f, health);
        currentHealth = maxHealth;

        transform.localScale = Vector3.one * Mathf.Max(0.1f, scale);

        ZombieAI ai = GetComponent<ZombieAI>();
        if (ai != null)
        {
            ai.damage = Mathf.Max(1f, damage);
            if (boss)
            {
                ai.attackRate = Mathf.Max(0.6f, ai.attackRate * 0.75f);
                ai.attackDistance = ai.attackDistance * 1.15f;
            }
        }

        NavMeshAgent navAgent = GetComponent<NavMeshAgent>();
        if (navAgent != null)
        {
            navAgent.radius *= scale;
            navAgent.height *= scale;
            navAgent.baseOffset *= scale;
            // baseOffset уже масштабируется вместе с Transform, поэтому умножать его ещё раз нельзя:
            // иначе мини-босс поднимается над землёй примерно на метр.
            if (boss) navAgent.speed *= 0.85f;
            navAgent.speed *= Mathf.Max(0.5f, speedMultiplier);

            // Разные приоритеты обхода не дают толпе слипаться в одну линию.
            navAgent.avoidancePriority = boss ? 20 : UnityEngine.Random.Range(30, 71);

            if (ai != null) ai.NotifyBaseSpeedChanged();
        }

        if (boss)
        {
            gameObject.name = "ZombieBoss";
            TintBoss();
        }
    }

    /// <summary>Мини-босс заметно отличается по цвету от обычных зомби.</summary>
    private void TintBoss()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue;

            Material[] materials = renderer.materials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material == null) continue;

                Color baseColor = material.HasProperty("_BaseColor")
                    ? material.GetColor("_BaseColor")
                    : material.color;

                Color bossColor = Color.Lerp(baseColor, new Color(0.55f, 0.03f, 0.03f), 0.65f);

                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", bossColor);
                else material.color = bossColor;
            }
        }
    }

    public void TakeDamage(float damage)
    {
        TakeDamage(damage, DamageType.Slashing);
    }

    public void TakeDamage(float damage, DamageType type)
    {
        TakeDamage(DamageInfo.Direct(damage, type, AimPoint, Vector3.zero));
    }

    /// <summary>
    /// Основная точка входа для всех атак. Тип урона меняет не только цифру,
    /// но и поведение: режущий вешает кровотечение, колющий бьёт боссов сильнее,
    /// тупой даёт увеличенный стан и более сочный хит-стоп.
    /// </summary>
    public void TakeDamage(DamageInfo info)
    {
        if (IsDead || isDying) return;

        float amount = Mathf.Max(0f, info.amount);
        if (amount <= 0f) return;

        Vector3 hitPoint = info.point.sqrMagnitude > 0.001f ? info.point : AimPoint;
        Vector3 hitDirection = info.direction.sqrMagnitude > 0.001f ? info.direction : Vector3.up;
        LastDamagePoint = hitPoint;

        if (info.type == DamageType.Piercing && IsBoss)
        {
            amount *= 1.25f;
        }

        if (!info.isDot)
        {
            LastDamageType = info.type;

            // Щит принимает фронтальный удар до брони. Копьё пробивает его,
            // молот быстро ломает, меч почти не проходит.
            if (shield == null) shield = GetComponent<ZombieShield>();
            if (shield != null)
            {
                amount = shield.Absorb(amount, info);
            }

            // Броня: молот игнорирует половину сопротивления,
            // armorPierce оружия (двуручный меч) — ещё часть.
            float resistance = Mathf.Clamp01(damageResistance);
            if (info.type == DamageType.Blunt) resistance *= 0.5f;
            resistance *= 1f - Mathf.Clamp01(info.armorPierce);
            amount *= 1f - Mathf.Clamp01(resistance);
        }

        LastAppliedDamage = amount;

        if (amount <= 0.01f)
        {
            if (!info.isDot) GameAudio.PlayHit();
            return;
        }

        currentHealth -= amount;
        if (!info.isDot) GameAudio.PlayHit();

        CombatFeedback.Hit(hitPoint, hitDirection, info.type, amount, info.isDot);

        if (currentHealth <= 0f)
        {
            currentHealth = 0f;
            Die();
            return;
        }

        float stun = stunDuration;
        if (info.type == DamageType.Blunt)
        {
            stun *= 2.2f;
        }
        else if (info.type == DamageType.Slashing)
        {
            stun *= 0.85f;
        }

        float stagger = info.staggerMultiplier > 0.01f ? info.staggerMultiplier : 1f;
        stun *= stagger;
        stun = Mathf.Clamp(stun, 0.05f, 5f);

        LastStunDuration = info.isDot ? 0f : stun;

        if (!info.isDot && zombieAI != null)
        {
            zombieAI.Stun(stun);
        }

        // Кровотечение от режущего оружия: 30% прошедшего урона шестью тиками
        // за 3 секунды. Повторное попадание обновляет кровотечение.
        if (info.type == DamageType.Slashing && !info.isDot)
        {
            StartBleed(amount * 0.30f, 6, 3f);
        }

        // Огненное оружие поджигает цель: 35% прошедшего урона пятью тиками.
        if (info.type == DamageType.Fire && !info.isDot)
        {
            ApplyBurn(amount * 0.35f, 5, 3f);
        }

        if (animator != null && hasHitParam)
        {
            animator.SetTrigger(HitHash);
        }
    }

    /// <summary>Настройка сопротивления урону для архетипа (броня).</summary>
    public void SetDamageResistance(float value)
    {
        damageResistance = Mathf.Clamp(value, 0f, 0.85f);
    }

    /// <summary>Множитель награды за убийство архетипа.</summary>
    public void SetGoldMultiplier(float value)
    {
        goldMultiplier = Mathf.Max(0.1f, value);
    }

    /// <summary>Замедляет зомби (шипы): percent — доля снижения скорости, duration — секунды.</summary>
    public void ApplySlow(float percent, float duration)
    {
        if (IsDead || isDying || duration <= 0f) return;

        float clamped = Mathf.Clamp(percent, 0f, 0.9f);
        if (clamped <= 0f) return;

        slowUntil = Mathf.Max(slowUntil, Time.time + duration);
        slowPercent = Mathf.Max(IsSlowed ? slowPercent : 0f, clamped);
        if (zombieAI != null) zombieAI.OnSlowChanged();
    }

    private void StartBleed(float totalDamage, int ticks, float duration)
    {
        if (totalDamage <= 0.5f || ticks <= 0) return;

        if (bleedRoutine != null)
        {
            StopCoroutine(bleedRoutine);
        }

        bleedRoutine = StartCoroutine(BleedRoutine(totalDamage / ticks, ticks, duration / ticks));
    }

    /// <summary>
    /// Поджигает зомби. Повторное попадание обновляет горение, а не суммирует его.
    /// Урон огня идёт мимо щита и брони, как и кровотечение.
    /// </summary>
    public void ApplyBurn(float totalDamage, int ticks, float duration)
    {
        if (IsDead || isDying || totalDamage <= 0.5f || ticks <= 0 || duration <= 0f) return;

        if (burnRoutine != null)
        {
            StopCoroutine(burnRoutine);
        }

        burnRoutine = StartCoroutine(BurnRoutine(totalDamage / ticks, ticks, duration / ticks));
    }

    /// <summary>
    /// Замораживает зомби: он замирает, а модель на время покрывается синим оттенком.
    /// Повторная заморозка продлевает действие.
    /// </summary>
    public void Freeze(float duration)
    {
        if (IsDead || isDying || duration <= 0f) return;

        frozenUntil = Mathf.Max(frozenUntil, Time.time + duration);

        if (zombieAI != null)
        {
            zombieAI.Stun(duration);
        }

        ApplyFreezeTint();
    }

    private IEnumerator BleedRoutine(float damagePerTick, int ticks, float interval)
    {
        for (int i = 0; i < ticks; i++)
        {
            yield return new WaitForSeconds(interval);

            if (IsDead || isDying) yield break;

            TakeDamage(new DamageInfo
            {
                amount = damagePerTick,
                type = DamageType.Slashing,
                point = AimPoint,
                direction = Vector3.up,
                isDot = true
            });
        }

        bleedRoutine = null;
    }

    private IEnumerator BurnRoutine(float damagePerTick, int ticks, float interval)
    {
        for (int i = 0; i < ticks; i++)
        {
            yield return new WaitForSeconds(interval);

            if (IsDead || isDying) yield break;

            TakeDamage(new DamageInfo
            {
                amount = damagePerTick,
                type = DamageType.Fire,
                point = AimPoint,
                direction = Vector3.up,
                isDot = true
            });
        }

        burnRoutine = null;
    }

    private void ApplyFreezeTint()
    {
        if (freezeTintApplied) return;
        freezeTintApplied = true;

        frozenRenderers.Clear();
        frozenBlocks.Clear();

        Color freezeColor = new Color(0.45f, 0.78f, 1f);

        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null) continue;

            MaterialPropertyBlock original = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(original);

            MaterialPropertyBlock frozen = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(frozen);
            frozen.SetColor(BaseColorId, freezeColor);
            frozen.SetColor(ColorId, freezeColor);
            renderer.SetPropertyBlock(frozen);

            frozenRenderers.Add(renderer);
            frozenBlocks.Add(original);
        }
    }

    private void ClearFreezeTint()
    {
        if (!freezeTintApplied) return;
        freezeTintApplied = false;

        for (int i = 0; i < frozenRenderers.Count; i++)
        {
            Renderer renderer = frozenRenderers[i];
            if (renderer != null)
            {
                renderer.SetPropertyBlock(frozenBlocks[i]);
            }
        }

        frozenRenderers.Clear();
        frozenBlocks.Clear();
    }

    private void Die()
    {
        if (isDying) return;
        isDying = true;

        if (bleedRoutine != null)
        {
            StopCoroutine(bleedRoutine);
            bleedRoutine = null;
        }

        if (burnRoutine != null)
        {
            StopCoroutine(burnRoutine);
            burnRoutine = null;
        }

        if (freezeTintApplied)
        {
            ClearFreezeTint();
        }

        Debug.Log($"[Zombie] {gameObject.name} уничтожен!");

        GameAudio.PlayZombieDeath();
        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(IsBoss ? 0.4f : 0.12f);

        if (WaveManager.Instance != null)
        {
            WaveManager.Instance.OnZombieKilled(this);
        }

        AnyZombieKilled?.Invoke(this);

        activeEnemies.Remove(this);

        int awardedGold = 0;
        if (EconomyManager.Instance != null)
        {
            GameBalanceConfig config = Config;
            int minGold = config.killGoldMin > 0 ? config.killGoldMin : minGoldReward;
            int maxGold = config.killGoldMax >= minGold ? config.killGoldMax : Mathf.Max(minGold, maxGoldReward);
            int baseGold = Random.Range(minGold, maxGold + 1);
            baseGold = Mathf.Max(1, Mathf.RoundToInt(baseGold * goldMultiplier));

            // Золото только за убийства: босс, серия убийств и множитель улучшений учитываются внутри.
            awardedGold = EconomyManager.Instance.AwardKillGold(baseGold, IsBoss);
        }

        LanHostRuntime.NotifyEnemyKilled(this, awardedGold);

        // Бомбер взрывается уже после смерти: корутина живёт на отдельном компоненте.
        ZombieBomber bomber = GetComponent<ZombieBomber>();
        if (bomber != null) bomber.OnDeath();

        if (zombieAI != null) zombieAI.DisableAI();
        if (agent != null) agent.enabled = false;

        // Никакой анимации смерти и задержки: сразу выключаем Animator,
        // чтобы рэгдолл-кости могли свободно разлететься.
        if (animator != null) animator.enabled = false;

        if (mainCollider != null) mainCollider.enabled = false;

        // Отвязываем от родительских объектов, если зомби был в группе
        transform.SetParent(null);

        Vector3 pushDirection = Vector3.forward;
        if (player != null)
        {
            pushDirection = (transform.position - player.transform.position).normalized;
        }

        DismemberAndSpawnMeat(pushDirection);
        ExplodeRagdoll(pushDirection);

        int ragdollLayer = LayerMask.NameToLayer("Ragdoll");
        if (ragdollLayer != -1) SetLayerRecursively(gameObject, ragdollLayer);

        Destroy(gameObject, 6f);
    }

    private void ExplodeRagdoll(Vector3 pushDirection)
    {
        Rigidbody[] bodyParts = GetComponentsInChildren<Rigidbody>();
        float force = Mathf.Max(10f, explosionForce) * 1.35f;

        foreach (Rigidbody rb in bodyParts)
        {
            if (rb == null || rb.gameObject == gameObject) continue;

            rb.isKinematic = false;
            rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            Vector3 randomOffset = new Vector3(
                Random.Range(-0.35f, 0.35f),
                Random.Range(0.35f, 0.75f),
                Random.Range(-0.35f, 0.35f));

            Vector3 totalForce = (pushDirection + randomOffset).normalized;
            rb.AddForce(totalForce * force, ForceMode.Impulse);

            Vector3 torque = new Vector3(
                Random.Range(-1f, 1f),
                Random.Range(-1f, 1f),
                Random.Range(-1f, 1f));
            rb.AddTorque(torque * force * 0.15f, ForceMode.Impulse);
        }
    }

    private void DismemberAndSpawnMeat(Vector3 baseDirection)
    {
        List<Transform> validBones = new List<Transform>();

        foreach (Transform bone in ragdollBones)
        {
            if (bone == null) continue;
            string name = bone.name.ToLower();
            if (name.Contains("shin") || name.Contains("forearm") || name.Contains("head") ||
                name.Contains("neck") || name.Contains("thigh") || name.Contains("arm") ||
                name.Contains("shoulder"))
            {
                validBones.Add(bone);
            }
        }

        if (validBones.Count == 0 || meatChunkPrefab == null) return;

        int actualParts = Mathf.Min(Random.Range(4, 7), validBones.Count);
        float force = Mathf.Max(10f, explosionForce) * 1.9f;

        for (int i = 0; i < actualParts; i++)
        {
            int randomIndex = Random.Range(0, validBones.Count);
            Transform targetBone = validBones[randomIndex];

            if (targetBone != null)
            {
                GameObject chunk = Instantiate(meatChunkPrefab, targetBone.position, targetBone.rotation);

                Rigidbody chunkRb = chunk.GetComponent<Rigidbody>();
                if (chunkRb != null)
                {
                    chunkRb.isKinematic = false;
                    chunkRb.useGravity = true;
                    chunkRb.interpolation = RigidbodyInterpolation.Interpolate;

                    Vector3 randomDir = baseDirection + new Vector3(
                        Random.Range(-0.6f, 0.6f),
                        Random.Range(0.5f, 1.1f),
                        Random.Range(-0.6f, 0.6f));

                    chunkRb.AddForce(randomDir.normalized * force, ForceMode.Impulse);
                    chunkRb.AddTorque(Random.insideUnitSphere * force * 0.25f, ForceMode.Impulse);
                }

                int ragdollLayer = LayerMask.NameToLayer("Ragdoll");
                if (ragdollLayer != -1) SetLayerRecursively(chunk, ragdollLayer);
                Destroy(chunk, 5f);

                targetBone.localScale = Vector3.zero;
                foreach (Transform child in targetBone.GetComponentsInChildren<Transform>())
                {
                    child.localScale = Vector3.zero;

                    Rigidbody childRb = child.GetComponent<Rigidbody>();
                    if (childRb != null) childRb.isKinematic = true;
                }

                Rigidbody targetRb = targetBone.GetComponent<Rigidbody>();
                if (targetRb != null) targetRb.isKinematic = true;
            }

            validBones.RemoveAt(randomIndex);
        }
    }

    private void SetRagdollKinematic(bool state)
    {
        Rigidbody[] rbs = GetComponentsInChildren<Rigidbody>();
        foreach (Rigidbody rb in rbs)
        {
            if (rb.gameObject != gameObject)
            {
                rb.isKinematic = state;
            }
        }
    }

    private void SetLayerRecursively(GameObject obj, int newLayer)
    {
        if (obj == null) return;
        obj.layer = newLayer;
        foreach (Transform child in obj.transform)
        {
            if (child == null) continue;
            SetLayerRecursively(child.gameObject, newLayer);
        }
    }
}
