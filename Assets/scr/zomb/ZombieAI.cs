using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Поведение зомби: идёт к ближайшей постройке, иначе к игроку, бьёт в упор.
/// Умеет входить в стан при получении урона и проигрывать анимации.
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

    private Transform currentTarget;
    private Collider targetCollider;
    private float nextAttackTime;
    private float nextTargetSearchTime;
    private float nextBuildingCheckTime;

    private bool attackPending;
    private float pendingHitTime;
    private Transform pendingTarget;
    private Collider pendingCollider;

    /// <summary>Текущая цель зомби (игрок или постройка) — для проверок.</summary>
    public Transform CurrentTarget => currentTarget;

    /// <summary>Идёт ли сейчас замах перед ударом.</summary>
    public bool IsAttackPending => attackPending;

    private readonly Collider[] buildingOverlap = new Collider[8];

    private bool isDead = false;
    private float stunUntil = 0f;

    // Дистанция, которую зомби предпочитает держать (плевун). 0 — обычный ближний бой.
    private float preferredDistance = 0f;
    private bool holdPosition = false;

    // Кэш параметров аниматора, чтобы не сыпать предупреждениями
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private bool hasSpeedParam;
    private bool hasAttackParam;

    public bool IsDead => isDead;
    public bool IsStunned => Time.time < stunUntil;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();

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

        // Стан: зомби замирает на месте, анимация останавливается
        if (IsStunned)
        {
            SetAnimationSpeed(0f);
            return;
        }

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

        // Если здания нет (сломали), ищем новое
        if (currentTarget == null)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.ResetPath();
            }
            FindNewTarget();
        }

        // Периодически (а не каждый 30-й кадр) ищем цель заново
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

        if (animator != null && hasAttackParam)
        {
            animator.SetTrigger(AttackHash);
        }

        GameAudio.PlayZombieGrowl();

        attackPending = true;
        pendingHitTime = Time.time + Mathf.Max(0.05f, attackWindup);
        pendingTarget = currentTarget;
        pendingCollider = targetCollider;

        // На замахе зомби стоит на месте, иначе удар «уезжает» от цели.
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

        attackPending = false;
        pendingTarget = null;
        pendingCollider = null;

        ResumeAgent();

        if (target == null)
        {
            currentTarget = null;
            targetCollider = null;
            return;
        }

        float distance = collider != null
            ? Vector3.Distance(transform.position + Vector3.up * 0.9f, collider.ClosestPoint(transform.position + Vector3.up * 0.9f))
            : Vector3.Distance(transform.position, target.position);

        BuildingHealth targetBuilding = target.GetComponent<BuildingHealth>();
        if (targetBuilding != null)
        {
            if (targetBuilding.IsDestroyed || distance > attackDistance + 0.7f)
            {
                currentTarget = null;
                targetCollider = null;
                return;
            }

            targetBuilding.TakeDamage(damage);
            return;
        }

        PlayerHealth playerHealth = target.GetComponent<PlayerHealth>();
        if (playerHealth == null) playerHealth = target.GetComponentInParent<PlayerHealth>();

        if (playerHealth == null || playerHealth.IsDead || distance > attackDistance + 1.1f)
        {
            currentTarget = null;
            targetCollider = null;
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

        BuildingHealth building = currentTarget.GetComponent<BuildingHealth>();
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
    /// внутри постройки, выталкивает его наружу на ближайшую точку навмеша.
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
            if (building == null) continue;

            // ClosestPoint возвращает саму точку, только если она внутри коллайдера.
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
        GameObject player = GameObject.FindGameObjectWithTag("Player");

        if (player != null)
        {
            PlayerHealth playerHealth = player.GetComponent<PlayerHealth>();
            if (playerHealth != null && playerHealth.IsDead) player = null;
        }

        if (player != null)
        {
            // Сначала проверяем, не перекрывает ли путь к игроку постройка.
            // Если перекрывает — ломаем именно её; иначе идём прямо к игроку.
            BuildingHealth blocker = FindBlockingBuilding(player.transform);
            if (blocker != null)
            {
                SetBuildingTarget(blocker);
                return;
            }

            SetPlayerTarget(player);
            return;
        }

        // Игрока нет (мягкий рестарт/особый режим) — идём к ближайшей постройке.
        BuildingHealth closestBuilding = FindNearestBuilding();
        if (closestBuilding != null)
        {
            SetBuildingTarget(closestBuilding);
        }
    }

    /// <summary>
    /// Ищет постройку, которая пересекает прямую от зомби к игроку.
    /// Именно она мешает дойти, поэтому её и нужно разрушить.
    /// </summary>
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

        BuildingHealth[] buildings = FindObjectsByType<BuildingHealth>(FindObjectsSortMode.None);
        foreach (BuildingHealth building in buildings)
        {
            if (building == null || building.IsDestroyed) continue;

            Collider collider = building.GetComponent<Collider>();
            if (collider == null) continue;

            Bounds bounds = collider.bounds;
            bounds.Expand(0.25f);

            Ray ray = new Ray(origin, direction);
            if (!bounds.IntersectRay(ray, out float hitDistance)) continue;

            // Постройка за игроком или слишком далеко — не считается преградой.
            if (hitDistance < -0.1f || hitDistance > distanceToPlayer + 0.1f) continue;

            if (hitDistance < bestDistance)
            {
                bestDistance = hitDistance;
                best = building;
            }
        }

        return best;
    }

    private BuildingHealth FindNearestBuilding()
    {
        BuildingHealth[] buildings = FindObjectsByType<BuildingHealth>(FindObjectsSortMode.None);
        BuildingHealth closest = null;
        float closestDistance = Mathf.Infinity;

        foreach (BuildingHealth building in buildings)
        {
            if (building == null || building.IsDestroyed) continue;

            float distance = Vector3.Distance(transform.position, building.transform.position);
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closest = building;
            }
        }

        return closest;
    }

    private void SetBuildingTarget(BuildingHealth building)
    {
        if (building == null) return;

        currentTarget = building.transform;
        targetCollider = building.GetComponent<Collider>();
        // К постройке подходим вплотную, иначе удар не достаёт до стены
        SetStoppingDistance(0.6f);
    }

    private void SetPlayerTarget(GameObject player)
    {
        if (player == null) return;

        currentTarget = player.transform;
        targetCollider = player.GetComponent<Collider>();

        // Плевун не подходит вплотную, а держит удобную дистанцию для плевка.
        SetStoppingDistance(preferredDistance > 0.1f ? preferredDistance : 1.1f);
    }

    /// <summary>
    /// Дистанция, которую зомби старается удерживать от игрока.
    /// Используется плевуном; 0 возвращает обычное поведение ближнего боя.
    /// </summary>
    public void SetPreferredDistance(float distance)
    {
        preferredDistance = Mathf.Max(0f, distance);

        if (currentTarget != null && targetCollider != null &&
            currentTarget.GetComponent<PlayerHealth>() != null)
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

    /// <summary>Держим дистанцию остановки так, чтобы зомби мог дотянуться до цели.</summary>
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

    public void DisableAI()
    {
        isDead = true;
        CancelPendingAttack();
        targetCollider = null;
        currentTarget = null;

        if (agent != null)
        {
            if (agent.isOnNavMesh) agent.ResetPath();
            Destroy(agent);
        }

        this.enabled = false;
    }
}
