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

    private NavMeshAgent agent;
    private Animator animator;

    private Transform currentTarget;
    private Collider targetCollider;
    private float nextAttackTime;
    private float nextTargetSearchTime;
    private float nextBuildingCheckTime;

    private readonly Collider[] buildingOverlap = new Collider[8];

    private bool isDead = false;
    private float stunUntil = 0f;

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

        // Стан: зомби замирает на месте, анимация останавливается
        if (IsStunned)
        {
            SetAnimationSpeed(0f);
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

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.SetDestination(GetDestination());
        }

        KeepOutOfBuildings();

        SetAnimationSpeed(GetCurrentSpeedPercent());

        if (targetCollider != null)
        {
            Vector3 closestPointOnWall = targetCollider.ClosestPoint(transform.position);
            float distanceToEdge = Vector3.Distance(transform.position, closestPointOnWall);

            if (distanceToEdge <= attackDistance && Time.time >= nextAttackTime)
            {
                Attack();
            }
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
        BuildingHealth[] buildings = FindObjectsByType<BuildingHealth>(FindObjectsSortMode.None);

        if (buildings.Length > 0)
        {
            BuildingHealth closestBuilding = null;
            float closestDistance = Mathf.Infinity;

            foreach (BuildingHealth b in buildings)
            {
                if (b == null || b.IsDestroyed) continue;

                float dist = Vector3.Distance(transform.position, b.transform.position);
                if (dist < closestDistance)
                {
                    closestDistance = dist;
                    closestBuilding = b;
                }
            }

            if (closestBuilding != null)
            {
                currentTarget = closestBuilding.transform;
                targetCollider = closestBuilding.GetComponent<Collider>();
                // К постройке подходим вплотную, иначе удар не достаёт до стены
                SetStoppingDistance(0.6f);
                return;
            }
        }

        // Если зданий нет, бежим за игроком
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            currentTarget = player.transform;
            targetCollider = player.GetComponent<Collider>();
            SetStoppingDistance(1.1f);
        }
    }

    /// <summary>Держим дистанцию остановки так, чтобы зомби мог дотянуться до цели.</summary>
    private void SetStoppingDistance(float value)
    {
        if (agent == null) return;
        if (Mathf.Abs(agent.stoppingDistance - value) > 0.01f) agent.stoppingDistance = value;
    }

    void Attack()
    {
        if (currentTarget == null) return;

        nextAttackTime = Time.time + attackRate;

        if (animator != null && hasAttackParam)
        {
            animator.SetTrigger(AttackHash);
        }

        BuildingHealth targetBuilding = currentTarget.GetComponent<BuildingHealth>();
        if (targetBuilding != null)
        {
            if (targetBuilding.IsDestroyed)
            {
                currentTarget = null;
                targetCollider = null;
                return;
            }

            targetBuilding.TakeDamage(damage);
            return;
        }

        PlayerHealth playerHealth = currentTarget.GetComponent<PlayerHealth>();
        if (playerHealth == null)
        {
            playerHealth = currentTarget.GetComponentInParent<PlayerHealth>();
        }

        if (playerHealth != null)
        {
            playerHealth.TakeDamage((int)Mathf.Round(damage));
        }
    }

    /// <summary>Оглушает зомби на указанное время (стан от удара).</summary>
    public void Stun(float duration)
    {
        if (isDead) return;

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
