using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Поведение зомби: идёт к игроку по навмешу, обходя постройки; если путь
/// перекрыт — атакует блокирующую постройку. Бруты целенаправленно ломают
/// баррикады рядом с собой. Умеет входить в стан, замедляться и держать дистанцию.
/// </summary>
public class ZombieAI : MonoBehaviour
{
    [Header("Настройки атаки")]
    public float damage = 5f;
    public float attackRate = 1.5f;
    [Tooltip("Дистанция удара от края коллайдера")]
    public float attackDistance = 1.5f;
    [Tooltip("Задержка урона от начала анимации удара, сек")]
    [SerializeField] private float attackWindup = 0.35f;

    private NavMeshAgent agent;
    private Animator animator;
    private EnemyHealth health;
    private ZombieVariant variant;

    private Transform currentTarget;
    private Collider targetCollider;
    private BuildingHealth targetBuilding;
    private float nextAttackTime;
    private float nextTargetSearchTime;
    private float nextBuildingCheckTime;

    private bool attackPending;
    private float pendingHitTime;
    private Transform pendingTarget;
    private Collider pendingCollider;
    private BuildingHealth pendingBuilding;

    private NavMeshPath navPath;
    private bool pathBlocked;
    private bool externalOverride;

    /// <summary>Текущая цель зомби (игрок или постройка) — для проверок.</summary>
    public Transform CurrentTarget => currentTarget;

    /// <summary>Идёт ли сейчас замах перед ударом.</summary>
    public bool IsAttackPending => attackPending;

    /// <summary>Атакует ли зомби постройку прямо сейчас.</summary>
    public bool IsTargetingBuilding => TargetBuilding != null &&
                                       (currentTarget == TargetBuilding.transform || pendingTarget == TargetBuilding.transform);

    public BuildingHealth TargetBuilding
    {
        get
        {
            if (targetBuilding == null || targetBuilding.IsDestroyed) return null;
            return targetBuilding;
        }
    }

    /// <summary>Путь к игроку перекрыт (частичный/невалидный путь или преграда).</summary>
    public bool IsPathBlocked => pathBlocked;

    /// <summary>Номер последнего замаха — по нему LAN-клиенты проигрывают анимацию удара.</summary>
    public int AttackSequence { get; private set; }

    /// <summary>Скорость зомби в долях от базовой (0..1) для анимации.</summary>
    public float CurrentSpeed01 => GetCurrentSpeedPercent();

    /// <summary>Дальнобойный удар (плевок) тоже считается замахом.</summary>
    public void RegisterRangedAttack()
    {
        AttackSequence++;
    }

    private readonly Collider[] buildingOverlap = new Collider[8];

    private bool isDead = false;
    private float stunUntil = 0f;

    private float baseAgentSpeed;
    private float preferredDistance = 0f;
    private bool holdPosition = false;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private bool hasSpeedParam;
    private bool hasAttackParam;

    public bool IsDead => isDead;
    public bool IsStunned => Time.time < stunUntil;

    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    private bool IsBrute
    {
        get
        {
            if (variant == null) variant = GetComponent<ZombieVariant>();
            return variant != null && variant.Type == ZombieArchetype.Brute;
        }
    }

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
        health = GetComponent<EnemyHealth>();

        if (baseAgentSpeed <= 0f && agent != null) baseAgentSpeed = agent.speed;
        ApplySlowSpeed();

        CacheAnimatorParameters();

        FindNewTarget();
    }

    private void CacheAnimatorParameters()
    {
        if (animator == null) return;

        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == SpeedHash) hasSpeedParam = true;
            else if (parameters[i].nameHash == AttackHash) hasAttackParam = true;
        }
    }

    void Update()
    {
        if (isDead) return;
        if (GameTime.IsPaused) return;

        if (targetBuilding != null && targetBuilding.IsDestroyed)
        {
            targetBuilding = null;
            currentTarget = null;
            targetCollider = null;
        }

        // Стан: зомби замирает на месте, анимация останавливается
        if (IsStunned)
        {
            SetAnimationSpeed(0f);
            return;
        }

        ApplySlowSpeed();

        // Удар уже начался: ждём момент попадания по анимации и не двигаемся
        if (attackPending)
        {
            UpdatePendingAttack();
            return;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh && agent.isStopped)
        {
            agent.isStopped = false;
        }

        if (currentTarget == null)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.ResetPath();
            }
            FindNewTarget();
        }

        if (Time.time >= nextTargetSearchTime)
        {
            nextTargetSearchTime = Time.time + 0.4f;
            FindNewTarget();
        }

        if (currentTarget == null)
        {
            SetAnimationSpeed(0f);
            return;
        }

        if (holdPosition)
        {
            HoldPosition();
            return;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.SetDestination(GetDestination());
        }

        KeepOutOfBuildings();

        SetAnimationSpeed(GetCurrentSpeedPercent());

        if (targetCollider != null)
        {
            float distanceToEdge = DistanceToTargetEdge();

            if (distanceToEdge <= attackDistance && Time.time >= nextAttackTime)
            {
                BeginAttack();
            }
        }
    }

    private float DistanceToTargetEdge()
    {
        if (currentTarget == null) return Mathf.Infinity;
        if (targetCollider == null) return Vector3.Distance(transform.position, currentTarget.position);

        Vector3 closestPoint = targetCollider.ClosestPoint(transform.position + Vector3.up * 0.9f);
        return Vector3.Distance(transform.position, closestPoint);
    }

    private void BeginAttack()
    {
        if (currentTarget == null) return;

        nextAttackTime = Time.time + Mathf.Max(0.4f, attackRate);
        AttackSequence++;

        if (animator != null && hasAttackParam)
        {
            animator.SetTrigger(AttackHash);
        }

        GameAudio.PlayZombieGrowl();

        attackPending = true;
        pendingHitTime = Time.time + Mathf.Max(0.05f, attackWindup);
        pendingTarget = currentTarget;
        pendingCollider = targetCollider;
        pendingBuilding = targetBuilding;

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
    }

    private void UpdatePendingAttack()
    {
        SetAnimationSpeed(0f);
        FacePendingTarget();

        if (Time.time < pendingHitTime) return;

        CommitAttack();
    }

    private void FacePendingTarget()
    {
        if (pendingTarget == null) return;

        Vector3 direction = pendingTarget.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;

        Quaternion desired = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, 540f * Time.deltaTime);
    }

    private void CommitAttack()
    {
        Transform target = pendingTarget;
        Collider collider = pendingCollider;
        BuildingHealth buildingPending = pendingBuilding;

        attackPending = false;
        pendingTarget = null;
        pendingCollider = null;
        pendingBuilding = null;

        ResumeAgent();

        if (target == null)
        {
            currentTarget = null;
            targetCollider = null;
            targetBuilding = null;
            return;
        }

        float distance = collider != null
            ? Vector3.Distance(transform.position + Vector3.up * 0.9f, collider.ClosestPoint(transform.position + Vector3.up * 0.9f))
            : Vector3.Distance(transform.position, target.position);

        BuildingHealth targetBuildingComp = target.GetComponent<BuildingHealth>();
        if (targetBuildingComp == null) targetBuildingComp = buildingPending;

        if (targetBuildingComp != null)
        {
            if (targetBuildingComp.IsDestroyed || distance > attackDistance + 0.7f)
            {
                currentTarget = null;
                targetCollider = null;
                targetBuilding = null;
                return;
            }

            float buildingDamage = damage;
            if (IsBrute)
            {
                float mult = targetBuildingComp.Kind == BuildManager.BuildingType.StoneBarricade
                    ? Config.bruteBarricadeDamageMultiplier
                    : Config.bruteBuildingDamageMultiplier;
                buildingDamage *= Mathf.Max(1f, mult);
            }

            targetBuildingComp.TakeDamage(buildingDamage);
            return;
        }

        LanRemotePlayer remote = target.GetComponent<LanRemotePlayer>();
        if (remote != null)
        {
            if (remote.IsDead || distance > attackDistance + 1.1f)
            {
                currentTarget = null;
                targetCollider = null;
                targetBuilding = null;
                return;
            }

            remote.ApplyZombieDamage((int)Mathf.Round(damage));
            return;
        }

        PlayerHealth playerHealth = target.GetComponent<PlayerHealth>();
        if (playerHealth == null) playerHealth = target.GetComponentInParent<PlayerHealth>();

        if (playerHealth == null || playerHealth.IsDead || distance > attackDistance + 1.1f)
        {
            currentTarget = null;
            targetCollider = null;
            targetBuilding = null;
            return;
        }

        playerHealth.TakeDamage((int)Mathf.Round(damage));
    }

    private void CancelPendingAttack()
    {
        if (!attackPending) return;

        attackPending = false;
        pendingTarget = null;
        pendingCollider = null;
        pendingBuilding = null;
        ResumeAgent();
    }

    private void ResumeAgent()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
        }
    }

    private float GetCurrentSpeedPercent()
    {
        if (agent == null) return 0f;

        float speed = agent.velocity.magnitude;
        float maxSpeed = Mathf.Max(0.01f, agent.speed);
        return Mathf.Clamp01(speed / maxSpeed);
    }

    private void SetAnimationSpeed(float value)
    {
        if (animator != null && hasSpeedParam)
        {
            animator.SetFloat(SpeedHash, value);
        }
    }

    /// <summary>
    /// Цель пути для постройки — ближайшая точка её коллайдера, а не центр.
    /// Иначе агент останавливается внутри здания.
    /// </summary>
    private Vector3 GetDestination()
    {
        if (currentTarget == null) return transform.position;

        BuildingHealth building = targetBuilding != null ? targetBuilding : currentTarget.GetComponent<BuildingHealth>();
        if (building != null && targetCollider != null)
        {
            Vector3 closest = targetCollider.ClosestPoint(transform.position);
            Vector3 flat = closest - transform.position;
            flat.y = 0f;

            if (flat.sqrMagnitude > 0.04f)
            {
                closest.y = transform.position.y;
                return closest;
            }
        }

        return currentTarget.position;
    }

    /// <summary>
    /// Страховка на случай, если навмеш не успел обновиться: если зомби оказался
    /// внутри блокирующей постройки, выталкивает его наружу. Шипы не блокируют
    /// движение и игнорируются.
    /// </summary>
    private void KeepOutOfBuildings()
    {
        if (Time.time < nextBuildingCheckTime) return;
        nextBuildingCheckTime = Time.time + 0.3f;

        Vector3 chest = transform.position + Vector3.up * 0.9f;
        int count = Physics.OverlapSphereNonAlloc(
            chest,
            0.35f,
            buildingOverlap,
            ~0,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider collider = buildingOverlap[i];
            if (collider == null) continue;

            BuildingHealth building = collider.GetComponentInParent<BuildingHealth>();
            if (building == null || !building.BlocksMovement) continue;

            Vector3 closest = collider.ClosestPoint(chest);
            if ((closest - chest).sqrMagnitude > 0.0025f) continue;

            Bounds bounds = collider.bounds;
            Vector3 push = chest - bounds.center;
            push.y = 0f;

            if (push.sqrMagnitude < 0.0001f) push = -transform.forward;
            push.Normalize();

            float tx = Mathf.Abs(push.x) > 0.0001f
                ? bounds.extents.x / Mathf.Abs(push.x)
                : float.MaxValue;
            float tz = Mathf.Abs(push.z) > 0.0001f
                ? bounds.extents.z / Mathf.Abs(push.z)
                : float.MaxValue;
            float surface = Mathf.Min(tx, tz);

            Vector3 outside = new Vector3(
                bounds.center.x + push.x * (surface + 1.25f),
                transform.position.y,
                bounds.center.z + push.z * (surface + 1.25f));

            if (NavMesh.SamplePosition(outside, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            {
                if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Warp(hit.position);
                else transform.position = hit.position;

                Debug.Log($"[Зомби] Вытолкнут из постройки {building.name}");
            }

            break;
        }
    }

    void FindNewTarget()
    {
        if (externalOverride)
        {
            if (currentTarget != null && (targetBuilding == null || !targetBuilding.IsDestroyed))
            {
                return;
            }

            externalOverride = false;
        }

        GameObject player = FindPlayer();
        GameBalanceConfig config = Config;

        if (IsBrute)
        {
            BuildingHealth barricade = FindNearestBarricade(config.bruteBarricadeAggroRange);
            if (barricade != null)
            {
                pathBlocked = true;
                SetBuildingTarget(barricade);
                return;
            }
        }

        if (player != null)
        {
            bool hasNavAgent = agent != null && agent.enabled && agent.isOnNavMesh;

            if (hasNavAgent)
            {
                bool complete = EvaluatePathTo(player.transform);
                if (complete)
                {
                    // Path to player is clear (barricades can be bypassed).
                    // Priority: destroy buildings first, then attack player.
                    pathBlocked = false;
                    BuildingHealth buildingTarget = FindNearestBuildingExcludingBarricades();
                    if (buildingTarget != null)
                    {
                        SetBuildingTarget(buildingTarget);
                        return;
                    }

                    // No non-barricade buildings left - go for player (bypass barricades).
                    SetPlayerTarget(player);
                    return;
                }

                // Path is blocked: break through the blocker (including barricades).
                pathBlocked = true;
                BuildingHealth blocker = FindBlockerOnPath(player.transform);
                if (blocker != null)
                {
                    SetBuildingTarget(blocker);
                    return;
                }

                // Fallback: prioritize any building, then player.
                BuildingHealth anyBuilding = FindNearestBuilding();
                if (anyBuilding != null)
                {
                    SetBuildingTarget(anyBuilding);
                    return;
                }

                SetPlayerTarget(player);
                return;
            }

            // No nav agent: prioritize buildings, but barricades are bypassed when not blocking.
            BuildingHealth fallbackBlocker = FindBlockingBuilding(player.transform);
            if (fallbackBlocker != null)
            {
                pathBlocked = true;
                SetBuildingTarget(fallbackBlocker);
                return;
            }

            BuildingHealth nearestNonBarricade = FindNearestBuildingExcludingBarricades();
            if (nearestNonBarricade != null)
            {
                pathBlocked = false;
                SetBuildingTarget(nearestNonBarricade);
                return;
            }

            pathBlocked = false;
            SetPlayerTarget(player);
            return;
        }

        pathBlocked = false;
        BuildingHealth closestBuilding = FindNearestBuilding();
        if (closestBuilding != null)
        {
            SetBuildingTarget(closestBuilding);
        }
    }

    /// <summary>Ближайший живой игрок: хост или LAN-клиент.</summary>
    private GameObject FindPlayer()
    {
        GameObject best = null;
        float bestSqr = float.MaxValue;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            PlayerHealth playerHealth = player.GetComponent<PlayerHealth>();
            if (playerHealth == null || !playerHealth.IsDead)
            {
                best = player;
                bestSqr = (player.transform.position - transform.position).sqrMagnitude;
            }
        }

        System.Collections.Generic.IReadOnlyList<LanRemotePlayer> remotes = LanRemotePlayer.All;
        for (int i = 0; i < remotes.Count; i++)
        {
            LanRemotePlayer remote = remotes[i];
            if (remote == null || remote.IsDead) continue;

            float sqr = (remote.transform.position - transform.position).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = remote.gameObject;
            }
        }

        return best;
    }

    /// <summary>
    /// Проверяет, можно ли пройти к цели по навмешу, обходя постройки.
    /// PathComplete — путь в обход есть; Partial/Invalid — путь перекрыт.
    /// </summary>
    private bool EvaluatePathTo(Transform player)
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;

        if (navPath == null) navPath = new NavMeshPath();

        bool calculated = NavMesh.CalculatePath(transform.position, player.position, agent.areaMask, navPath);
        return calculated && navPath.status == NavMeshPathStatus.PathComplete;
    }

    /// <summary>Ищет постройку, перекрывающую путь (по лучу или у конца неполного пути).</summary>
    private BuildingHealth FindBlockerOnPath(Transform player)
    {
        BuildingHealth direct = FindBlockingBuilding(player);
        if (direct != null) return direct;

        if (navPath == null || navPath.corners == null || navPath.corners.Length == 0) return null;

        Vector3 probe = navPath.corners[navPath.corners.Length - 1];
        BuildingHealth best = null;
        float bestSqr = 25f; // в пределах 5 м от тупика частичного пути

        var buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth building = buildings[i];
            if (building == null || building.IsDestroyed || !building.BlocksMovement) continue;

            Collider collider = building.GetComponent<Collider>();
            if (collider == null) collider = building.GetComponentInChildren<Collider>();
            Vector3 closest = collider != null ? collider.ClosestPoint(probe) : building.transform.position;
            float sqr = (closest - probe).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = building;
            }
        }

        return best;
    }

    private BuildingHealth FindBlockingBuilding(Transform player)
    {
        Vector3 origin = transform.position + Vector3.up * 1.0f;
        Vector3 destination = player.position + Vector3.up * 1.0f;
        Vector3 direction = destination - origin;
        float distanceToPlayer = direction.magnitude;

        if (distanceToPlayer < 0.01f) return null;

        direction /= distanceToPlayer;

        BuildingHealth best = null;
        float bestDistance = distanceToPlayer;

        var buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth building = buildings[i];
            if (building == null || building.IsDestroyed || !building.BlocksMovement) continue;

            Collider collider = building.GetComponent<Collider>();
            if (collider == null) collider = building.GetComponentInChildren<Collider>();
            if (collider == null) continue;

            Bounds bounds = collider.bounds;
            bounds.Expand(0.25f);

            Ray ray = new Ray(origin, direction);
            if (!bounds.IntersectRay(ray, out float hitDistance)) continue;
            if (hitDistance < -0.1f || hitDistance > distanceToPlayer + 0.1f) continue;

            if (hitDistance < bestDistance)
            {
                bestDistance = hitDistance;
                best = building;
            }
        }

        return best;
    }

    private BuildingHealth FindNearestBarricade(float maxDistance)
    {
        BuildingHealth closest = null;
        float closestSqr = maxDistance * maxDistance;

        var buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth building = buildings[i];
            if (building == null || building.IsDestroyed) continue;
            if (building.Kind != BuildManager.BuildingType.StoneBarricade) continue;

            float sqr = FlatSqrDistance(building.transform.position);
            if (sqr <= closestSqr)
            {
                closestSqr = sqr;
                closest = building;
            }
        }

        return closest;
    }

    private BuildingHealth FindNearestBuildingExcludingBarricades()
    {
        BuildingHealth closest = null;
        float closestSqr = Mathf.Infinity;

        var buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth building = buildings[i];
            if (building == null || building.IsDestroyed) continue;
            if (building.Kind == BuildManager.BuildingType.StoneBarricade) continue;

            float sqr = FlatSqrDistance(building.transform.position);
            if (sqr < closestSqr)
            {
                closestSqr = sqr;
                closest = building;
            }
        }

        return closest;
    }

    private BuildingHealth FindNearestBuilding()
    {
        BuildingHealth closest = null;
        float closestSqr = Mathf.Infinity;

        var buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth building = buildings[i];
            if (building == null || building.IsDestroyed) continue;

            float sqr = FlatSqrDistance(building.transform.position);
            if (sqr < closestSqr)
            {
                closestSqr = sqr;
                closest = building;
            }
        }

        return closest;
    }

    private float FlatSqrDistance(Vector3 position)
    {
        Vector3 delta = position - transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude;
    }

    private void SetBuildingTarget(BuildingHealth building)
    {
        if (building == null || building.IsDestroyed) return;

        targetBuilding = building;
        currentTarget = building.transform;
        targetCollider = building.GetComponent<Collider>();
        if (targetCollider == null) targetCollider = building.GetComponentInChildren<Collider>();
        SetStoppingDistance(0.6f);
    }

    private void SetPlayerTarget(GameObject player)
    {
        if (player == null) return;

        targetBuilding = null;
        currentTarget = player.transform;
        targetCollider = player.GetComponent<Collider>();

        SetStoppingDistance(preferredDistance > 0.1f ? preferredDistance : 1.1f);
    }

    /// <summary>Плевун может временно выбрать целью постройку для обстрела.</summary>
    public void SetRangedOverrideTarget(BuildingHealth building)
    {
        if (building == null || building.IsDestroyed) return;
        externalOverride = true;
        SetBuildingTarget(building);
    }

    public void ClearRangedOverrideTarget()
    {
        externalOverride = false;
    }

    /// <summary>
    /// Дистанция, которую зомби старается удерживать от игрока.
    /// Используется плевуном; 0 возвращает обычное поведение ближнего боя.
    /// </summary>
    public void SetPreferredDistance(float distance)
    {
        preferredDistance = Mathf.Max(0f, distance);

        if (currentTarget != null && targetCollider != null &&
            (currentTarget.GetComponent<PlayerHealth>() != null || currentTarget.GetComponent<LanRemotePlayer>() != null))
        {
            SetStoppingDistance(preferredDistance > 0.1f ? preferredDistance : 1.1f);
        }
    }

    /// <summary>
    /// Приказывает зомби стоять на месте (плевун на линии огня) или снова идти.
    /// </summary>
    public void SetHoldPosition(bool hold)
    {
        if (holdPosition == hold) return;

        holdPosition = hold;

        if (hold)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
        }
        else if (!attackPending && !IsStunned && agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
        }
    }

    private void HoldPosition()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh && !agent.isStopped)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        SetAnimationSpeed(0f);

        if (currentTarget == null) return;

        Vector3 direction = currentTarget.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;

        Quaternion desired = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, 360f * Time.deltaTime);
    }

    private void SetStoppingDistance(float value)
    {
        if (agent == null) return;
        if (Mathf.Abs(agent.stoppingDistance - value) > 0.01f) agent.stoppingDistance = value;
    }

    /// <summary>Оглушает зомби на указанное время (стан от удара).</summary>
    public void Stun(float duration)
    {
        if (isDead) return;

        CancelPendingAttack();
        stunUntil = Mathf.Max(stunUntil, Time.time + duration);

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        SetAnimationSpeed(0f);
    }

    // ==========================================================
    // Скорость и замедление
    // ==========================================================

    /// <summary>Вызывается после Configure: запоминает новую базовую скорость.</summary>
    public void NotifyBaseSpeedChanged()
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (agent != null) baseAgentSpeed = agent.speed;
        ApplySlowSpeed();
    }

    /// <summary>Замедление от шипов изменилось.</summary>
    public void OnSlowChanged()
    {
        ApplySlowSpeed();
    }

    private void ApplySlowSpeed()
    {
        if (agent == null) return;
        if (baseAgentSpeed <= 0f)
        {
            baseAgentSpeed = agent.speed;
            if (baseAgentSpeed <= 0f) return;
        }

        float slow = health != null ? health.SlowPercent : 0f;
        float target = baseAgentSpeed * (1f - Mathf.Clamp(slow, 0f, 0.9f));
        if (Mathf.Abs(agent.speed - target) > 0.001f)
        {
            agent.speed = target;
        }
    }

    public void DisableAI()
    {
        isDead = true;
        CancelPendingAttack();
        targetCollider = null;
        currentTarget = null;
        targetBuilding = null;
        externalOverride = false;

        if (agent != null)
        {
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.ResetPath();
                agent.isStopped = true;
            }
            agent.enabled = false;
        }

        this.enabled = false;
    }
}
