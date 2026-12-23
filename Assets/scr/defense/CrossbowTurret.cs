using UnityEngine;

/// <summary>
/// Автоматическая турель: деревянная башня или баллиста. Сама находит цель
/// в радиусе (помеченные цели в приоритете), поворачивает голову и стреляет
/// болтами. Характеристики берутся из GameBalanceConfig с учётом уровня
/// постройки и улучшений инженера.
/// </summary>
public class CrossbowTurret : MonoBehaviour
{
    [Header("Обнаружение цели (резерв, если конфиг пуст)")]
    [SerializeField] private float range = 20f;

    [Header("Стрельба (резерв, если конфиг пуст)")]
    [SerializeField] private float fireInterval = 1f;
    [SerializeField] private float damage = 30f;
    [SerializeField] private float boltSpeed = 28f;
    [SerializeField] private float rotationSpeed = 260f;
    [Tooltip("Допустимый угол между головой и целью для выстрела")]
    [SerializeField] private float aimTolerance = 15f;

    [Header("Ссылки (настраиваются автоматически)")]
    [SerializeField] private Transform head;
    [SerializeField] private Transform muzzle;
    [SerializeField] private GameObject boltPrefab;

    private BuildingHealth health;
    private float nextShotTime;
    private float nextScanTime;
    private EnemyHealth target;
    private Vector3 headBaseLocalPos;
    private bool headBaseCaptured;
    private float recoil;

    private const float ScanInterval = 0.25f;

    /// <summary>Сколько болтов выпущено за время жизни башни (для тестов и статистики).</summary>
    public int ShotsFired { get; private set; }

    public EnemyHealth Target => target;
    public bool HasTarget => target != null && !target.IsDead && IsInRange(target);
    public bool IsBallista => Kind == BuildManager.BuildingType.Ballista;
    public bool IsTower => Kind == BuildManager.BuildingType.WoodenTower;

    public BuildManager.BuildingType Kind
    {
        get
        {
            BuildingHealth bh = Health;
            if (bh != null) return bh.Kind;
            return BuildManager.BuildingType.WoodenTower;
        }
    }

    private BuildingHealth Health
    {
        get
        {
            if (health == null) health = GetComponent<BuildingHealth>();
            return health;
        }
    }

    private int BuildingLevel => Health != null ? Health.Level : 1;

    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    private GameBalanceConfig.BuildingBalance Entry
    {
        get
        {
            BuildManager.BuildingType kind = Kind;
            GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(kind);
            return entry;
        }
    }

    public float CurrentRange
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            float baseRange = e.range > 0f ? e.range : range;
            float perLevel = Mathf.Max(0f, e.upgradeRangePerLevel);
            return baseRange * (1f + perLevel * Mathf.Max(0, BuildingLevel - 1));
        }
    }

    public float CurrentFireInterval
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            float baseInterval = e.fireInterval > 0f ? e.fireInterval : fireInterval;
            float perLevel = Mathf.Max(0f, e.upgradeFireRatePerLevel);
            float rateScale = (1f + perLevel * Mathf.Max(0, BuildingLevel - 1)) *
                              Mathf.Max(0.1f, UpgradeSystem.TurretFireRateMultiplier);
            return Mathf.Max(0.08f, baseInterval / Mathf.Max(0.1f, rateScale));
        }
    }

    public float CurrentDamage
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            float baseDamage = e.damage > 0f ? e.damage : damage;
            float perLevel = Mathf.Max(0f, e.upgradeDamagePerLevel);
            return baseDamage * (1f + perLevel * Mathf.Max(0, BuildingLevel - 1)) *
                   Mathf.Max(0.1f, UpgradeSystem.TurretDamageMultiplier);
        }
    }

    public int CurrentPierce
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            int basePierce = e.basePierce > 0 ? e.basePierce : 1;
            int every = Mathf.Max(1, e.upgradePierceEveryLevels);
            return basePierce + Mathf.Max(0, BuildingLevel - 1) / every;
        }
    }

    private float CurrentBoltSpeed
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            return e.boltSpeed > 0f ? e.boltSpeed : boltSpeed;
        }
    }

    private float CurrentRotationSpeed
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            return e.rotationSpeed > 0f ? e.rotationSpeed : rotationSpeed;
        }
    }

    private float CurrentAimTolerance
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            return e.aimTolerance > 0f ? e.aimTolerance : aimTolerance;
        }
    }

    private float CurrentHitRadius
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            return e.projectileHitRadius > 0f ? e.projectileHitRadius : 0.18f;
        }
    }

    private float CurrentArmorPierce
    {
        get
        {
            GameBalanceConfig.BuildingBalance e = Entry;
            return e.armorPierce;
        }
    }

    private void Awake()
    {
        health = GetComponent<BuildingHealth>();

        if (head == null)
        {
            Transform found = FindChild(transform, "Head");
            head = found != null ? found : transform;
        }

        if (muzzle == null)
        {
            Transform found = FindChild(transform, "Muzzle");
            muzzle = found != null ? found : head;
        }

        if (head != null)
        {
            headBaseLocalPos = head.localPosition;
            headBaseCaptured = true;
        }

        Transform boltRoot = FindChild(transform, "BoltPrefab");
        if (boltPrefab == null && boltRoot != null) boltPrefab = boltRoot.gameObject;
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;

        UpdateRecoil();

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (Time.time >= nextScanTime)
        {
            nextScanTime = Time.time + ScanInterval;
            AcquireTarget();
        }

        if (target == null || target.IsDead || !IsInRange(target))
        {
            // Цель потеряна — попробуем найти новую на следующем скане не позже чем через кадр.
            if (target != null && (target.IsDead || !IsInRange(target)))
            {
                target = null;
                nextScanTime = Mathf.Min(nextScanTime, Time.time + 0.05f);
            }
            return;
        }

        if (head == null) return;

        Vector3 aimPoint = target.AimPoint;
        Vector3 flatDirection = aimPoint - head.position;
        flatDirection.y = 0f;

        if (flatDirection.sqrMagnitude < 0.001f) return;

        flatDirection.Normalize();

        Quaternion desiredRotation = Quaternion.LookRotation(flatDirection);
        head.rotation = Quaternion.RotateTowards(head.rotation, desiredRotation, CurrentRotationSpeed * dt);

        float angle = Vector3.Angle(head.forward, flatDirection);

        if (Time.time >= nextShotTime && angle <= CurrentAimTolerance)
        {
            Fire(aimPoint);
            ShotsFired++;
            nextShotTime = Time.time + CurrentFireInterval;
        }
    }

    private bool IsInRange(EnemyHealth enemy)
    {
        if (enemy == null) return false;
        float r = CurrentRange;
        Vector3 delta = enemy.transform.position - transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude <= r * r;
    }

    private void AcquireTarget()
    {
        if (target != null && !target.IsDead && IsInRange(target))
        {
            // Помеченная цель имеет приоритет: если текущая не помечена, а рядом есть
            // помеченная — переключаемся на неё.
            if (!TargetMarkSystem.HasMark || TargetMarkSystem.IsMarked(target))
            {
                return;
            }
        }

        EnemyHealth best = null;
        float bestScore = float.MaxValue;
        float r = CurrentRange;
        float rSqr = r * r;
        Vector3 pos = transform.position;

        var enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth enemy = enemies[i];
            if (enemy == null || enemy.IsDead) continue;

            Vector3 delta = enemy.transform.position - pos;
            delta.y = 0f;
            float sqr = delta.sqrMagnitude;
            if (sqr > rSqr) continue;

            float score = Mathf.Sqrt(sqr);

            if (TargetMarkSystem.IsMarked(enemy))
            {
                score *= 0.15f;
            }
            else if (IsTower && enemy.IsFrozen)
            {
                score *= 0.8f;
            }

            if (IsBallista && enemy.IsBoss)
            {
                score *= 0.85f;
            }

            if (score < bestScore)
            {
                bestScore = score;
                best = enemy;
            }
        }

        target = best;
    }

    private void Fire(Vector3 aimPoint)
    {
        Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.5f;
        Vector3 direction = aimPoint - origin;

        if (direction.sqrMagnitude < 0.001f) direction = head.forward;
        direction.Normalize();

        Bolt bolt = Bolt.Spawn(boltPrefab, origin, Quaternion.LookRotation(direction));
        bolt.transform.localScale = Vector3.one * (IsBallista ? 1.5f : 1f);

        float markedBonus = IsBallista ? Config.ballistaMarkedBonus : 0f;
        float bossBonus = IsBallista ? Config.ballistaBossBonus : 0f;
        float frozenBonus = IsTower ? Config.towerFrozenBonus : 0f;

        bolt.Init(CurrentDamage, CurrentBoltSpeed, CurrentPierce, CurrentHitRadius, CurrentArmorPierce,
            markedBonus, bossBonus, frozenBonus, IsBallista, IsTower);

        recoil = 1f;
        GameAudio.PlayTurretShot();
    }

    private void UpdateRecoil()
    {
        if (head == null || !headBaseCaptured) return;

        if (recoil > 0f)
        {
            recoil = Mathf.Max(0f, recoil - Time.deltaTime * 5.5f);
        }

        head.localPosition = headBaseLocalPos + Vector3.back * (recoil * 0.16f);
    }

    public void OnBuildingLevelChanged()
    {
        target = null;
        nextScanTime = 0f;
    }

    private static Transform FindChild(Transform parent, string childName)
    {
        Transform[] children = parent.GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            if (child != null && child.name == childName) return child;
        }
        return null;
    }

#if UNITY_EDITOR
    public void SetTargetForTests(EnemyHealth enemy)
    {
        target = enemy;
    }

    public void ForceFireForTests()
    {
        if (target != null && !target.IsDead)
        {
            Fire(target.AimPoint);
            ShotsFired++;
        }
    }
#endif
}
