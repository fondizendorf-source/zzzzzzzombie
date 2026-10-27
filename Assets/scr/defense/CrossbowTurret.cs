using UnityEngine;

/// <summary>
/// Арбалетная башня: сама находит ближайшего зомби в радиусе,
/// поворачивает голову и стреляет болтами.
/// </summary>
public class CrossbowTurret : MonoBehaviour
{
    [Header("Обнаружение цели")]
    [SerializeField] private float range = 20f;

    [Header("Стрельба")]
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

    private float nextShotTime;
    private EnemyHealth target;

    /// <summary>Сколько болтов выпущено за время жизни башни (для тестов и статистики).</summary>
    public int ShotsFired { get; private set; }

    public bool HasTarget => target != null && !target.IsDead;

    private void Awake()
    {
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
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;

        AcquireTarget();

        if (target == null || head == null) return;

        Vector3 aimPoint = target.transform.position + Vector3.up * (target.IsBoss ? 2.2f : 1.0f);
        Vector3 flatDirection = aimPoint - head.position;
        flatDirection.y = 0f;

        if (flatDirection.sqrMagnitude < 0.001f) return;

        flatDirection.Normalize();

        Quaternion desiredRotation = Quaternion.LookRotation(flatDirection);
        head.rotation = Quaternion.RotateTowards(head.rotation, desiredRotation, rotationSpeed * Time.deltaTime);

        float angle = Vector3.Angle(head.forward, flatDirection);

        if (Time.time >= nextShotTime && angle <= aimTolerance)
        {
            Fire(aimPoint);
            ShotsFired++;
            nextShotTime = Time.time + fireInterval;
        }
    }

    private void AcquireTarget()
    {
        if (target != null && !target.IsDead)
        {
            float currentDistance = Vector3.Distance(transform.position, target.transform.position);
            if (currentDistance <= range) return;
        }

        target = null;

        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        float bestDistance = range;

        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null || enemy.IsDead) continue;

            float distance = Vector3.Distance(transform.position, enemy.transform.position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                target = enemy;
            }
        }
    }

    private void Fire(Vector3 aimPoint)
    {
        Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.5f;
        Vector3 direction = aimPoint - origin;

        if (direction.sqrMagnitude < 0.001f) direction = head.forward;
        direction.Normalize();

        GameObject boltObject;

        if (boltPrefab != null)
        {
            boltObject = Instantiate(boltPrefab, origin, Quaternion.LookRotation(direction));
        }
        else
        {
            // Запасной вариант, если префаб болта не назначен
            boltObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            boltObject.name = "Bolt";
            boltObject.transform.position = origin;
            boltObject.transform.rotation = Quaternion.LookRotation(direction);
            boltObject.transform.localScale = new Vector3(0.08f, 0.08f, 0.7f);

            Collider collider = boltObject.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }

        Bolt bolt = boltObject.GetComponent<Bolt>();
        if (bolt == null) bolt = boltObject.AddComponent<Bolt>();

        bolt.Init(damage * Mathf.Max(0.1f, UpgradeSystem.TurretDamageMultiplier), boltSpeed);

        GameAudio.PlayTurretShot();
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
}
