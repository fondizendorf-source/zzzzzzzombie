using UnityEngine;

/// <summary>
/// Плевун: держит дистанцию и стреляет кислотой. Помимо игрока выбирает
/// видимые постройки в радиусе и обстреливает их. Ближний бой остаётся
/// у базового ZombieAI, если цели нет в зоне поражения.
/// </summary>
[RequireComponent(typeof(ZombieAI))]
public class ZombieSpitter : MonoBehaviour
{
    [Header("Стрельба")]
    public float range = 13f;
    public float minRange = 3.2f;
    public float cooldown = 2.8f;
    public float damage = 7f;
    public float projectileSpeed = 15f;
    public Color acidColor = new Color(0.45f, 1f, 0.25f);

    private ZombieAI ai;
    private EnemyHealth health;
    private Transform player;
    private float nextSpitTime;
    private float nextTargetScanTime;

    private BuildingHealth currentBuildingTarget;
    private Transform currentRangedTarget;
    private Transform currentPlayerTarget;
    private bool targetVisible;

    public Transform CurrentRangedTarget => currentRangedTarget;
    public BuildingHealth CurrentBuildingTarget => currentBuildingTarget;
    public bool TargetsBuilding => currentBuildingTarget != null && !currentBuildingTarget.IsDestroyed;

    private void Start()
    {
        ai = GetComponent<ZombieAI>();
        health = GetComponent<EnemyHealth>();

        if (ai != null)
        {
            ai.SetPreferredDistance(7f);
        }

        nextSpitTime = Time.time + Random.Range(0.4f, 1.2f);
    }

    private void OnDisable()
    {
        if (ai != null)
        {
            ai.ClearRangedOverrideTarget();
            ai.SetHoldPosition(false);
        }
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;
        if (health != null && health.IsDead) return;

        if (player == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found != null) player = found.transform;
        }

        if (ai == null || ai.IsDead || ai.IsStunned)
        {
            if (ai != null) ai.SetHoldPosition(false);
            return;
        }

        if (Time.time >= nextTargetScanTime)
        {
            nextTargetScanTime = Time.time + 0.25f;
            ScanTargets();
        }

        if (currentRangedTarget == null || !targetVisible)
        {
            if (ai != null) ai.SetHoldPosition(false);
            return;
        }

        Vector3 origin = transform.position + Vector3.up * 1.35f;
        Vector3 targetPoint = GetTargetPoint();
        Vector3 toTarget = targetPoint - origin;
        float distance = toTarget.magnitude;

        bool inRange = distance <= range && distance >= GetMinRangeForCurrentTarget();
        bool canSee = inRange && HasLineOfSight(origin, targetPoint, currentBuildingTarget);

        ai.SetHoldPosition(canSee);

        if (!canSee) return;

        FaceTarget(targetPoint);

        if (Time.time < nextSpitTime) return;

        nextSpitTime = Time.time + Mathf.Max(0.8f, cooldown);
        Spit(origin, targetPoint);
    }

    private void ScanTargets()
    {
        Vector3 origin = transform.position + Vector3.up * 1.35f;

        Transform bestTarget = null;
        BuildingHealth bestBuilding = null;
        bool bestVisible = false;
        float bestDistance = float.MaxValue;

        // Игроки (хост и LAN-клиенты): ближайший живой.
        Transform nearestPlayer = null;
        float nearestPlayerDistance = float.MaxValue;
        if (player != null)
        {
            PlayerHealth playerHealth = player.GetComponent<PlayerHealth>();
            if (playerHealth == null || !playerHealth.IsDead)
            {
                nearestPlayer = player;
                nearestPlayerDistance = Vector3.Distance(origin, player.position + Vector3.up);
            }
        }

        System.Collections.Generic.IReadOnlyList<LanRemotePlayer> remotes = LanRemotePlayer.All;
        for (int i = 0; i < remotes.Count; i++)
        {
            LanRemotePlayer remote = remotes[i];
            if (remote == null || remote.IsDead) continue;

            float d = Vector3.Distance(origin, remote.transform.position + Vector3.up);
            if (d < nearestPlayerDistance)
            {
                nearestPlayerDistance = d;
                nearestPlayer = remote.transform;
            }
        }

        currentPlayerTarget = nearestPlayer;
        if (nearestPlayer != null)
        {
            Vector3 playerPoint = nearestPlayer.position + Vector3.up * 1.0f;
            float distance = Vector3.Distance(origin, playerPoint);
            if (distance <= range && distance >= minRange &&
                HasLineOfSight(origin, playerPoint, null))
            {
                bestDistance = distance;
                bestTarget = nearestPlayer;
                bestBuilding = null;
                bestVisible = true;
            }
        }

        // Постройки в радиусе и с прямой видимостью.
        var buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth building = buildings[i];
            if (building == null || building.IsDestroyed) continue;

            Vector3 aimPoint = GetAimPoint(building);
            float distance = Vector3.Distance(origin, aimPoint);
            if (distance > range || distance < 1.0f) continue;
            if (distance >= bestDistance) continue;
            if (!HasLineOfSight(origin, aimPoint, building)) continue;

            bestDistance = distance;
            bestBuilding = building;
            bestTarget = building.transform;
            bestVisible = true;
        }

        if (bestTarget != currentRangedTarget || bestBuilding != currentBuildingTarget)
        {
            currentRangedTarget = bestTarget;
            currentBuildingTarget = bestBuilding;
            targetVisible = bestVisible;

            if (ai != null)
            {
                if (bestBuilding != null)
                {
                    ai.SetRangedOverrideTarget(bestBuilding);
                }
                else
                {
                    ai.ClearRangedOverrideTarget();
                }
            }
        }
        else
        {
            targetVisible = bestVisible;
        }
    }

    private float GetMinRangeForCurrentTarget()
    {
        return currentBuildingTarget != null ? 0.5f : minRange;
    }

    private Vector3 GetTargetPoint()
    {
        if (currentBuildingTarget != null) return GetAimPoint(currentBuildingTarget);
        if (currentPlayerTarget != null) return currentPlayerTarget.position + Vector3.up * 1.0f;
        return transform.position + transform.forward;
    }

    private static Vector3 GetAimPoint(BuildingHealth building)
    {
        Collider collider = building.GetComponent<Collider>();
        if (collider == null) collider = building.GetComponentInChildren<Collider>();
        if (collider != null)
        {
            Bounds bounds = collider.bounds;
            return new Vector3(bounds.center.x, bounds.center.y, bounds.center.z);
        }

        return building.transform.position + Vector3.up * 1.0f;
    }

    private bool HasLineOfSight(Vector3 origin, Vector3 target, BuildingHealth allowedBuilding)
    {
        Vector3 direction = target - origin;
        float distance = direction.magnitude;

        if (distance < 0.1f) return true;

        if (!Physics.Raycast(origin, direction / distance, out RaycastHit hit, distance,
                ~0, QueryTriggerInteraction.Ignore))
        {
            return true;
        }

        // Свои, игрок и сама цель-постройка не считаются преградой.
        if (hit.collider.GetComponentInParent<EnemyHealth>() != null) return true;
        if (hit.collider.GetComponentInParent<PlayerHealth>() != null) return true;
        if (hit.collider.GetComponentInParent<LanRemotePlayer>() != null) return true;

        if (allowedBuilding != null)
        {
            BuildingHealth hitBuilding = hit.collider.GetComponentInParent<BuildingHealth>();
            if (hitBuilding == allowedBuilding) return true;
        }

        return false;
    }

    private void FaceTarget(Vector3 target)
    {
        Vector3 direction = target - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f) return;

        Quaternion desired = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, 360f * Time.deltaTime);
    }

    private void Spit(Vector3 origin, Vector3 target)
    {
        Vector3 direction = (target - origin).normalized;
        if (ai != null) ai.RegisterRangedAttack();
        AcidProjectile.Spawn(origin, direction, projectileSpeed, Mathf.Max(4f, damage), acidColor);
        GameAudio.PlayZombieGrowl();
    }
}
