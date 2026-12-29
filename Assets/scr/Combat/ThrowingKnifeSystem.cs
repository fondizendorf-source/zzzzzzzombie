using System;
using UnityEngine;

/// <summary>
/// Метательные ножи — расходуемый предмет игрока.
/// ПКМ бросает нож в точку под прицелом, за каждые несколько убийств
/// и за пройденную волну боезапас пополняется. Ножи летят отдельными
/// снарядами с колющим уроном.
/// </summary>
public class ThrowingKnifeSystem : MonoBehaviour
{
    [Header("Боезапас")]
    [Tooltip("Сколько ножей у игрока на старте")]
    public int startingKnives = 6;
    [Tooltip("Максимальный запас")]
    public int maxKnives = 10;
    [Tooltip("Сколько убийств дают один нож")]
    public int killsPerKnife = 3;
    [Tooltip("Сколько ножей добавляется за пройденную волну")]
    public int knivesPerWave = 2;

    [Header("Бросок")]
    public float damage = 90f;
    public float throwSpeed = 30f;
    public float throwCooldown = 0.35f;
    public float maxLifetime = 5f;
    public GameObject knifePrefab;

    [Header("Звук и отклик")]
    [Range(0f, 1f)] public float shakeAmount = 0.05f;

    private int knives;
    private int killProgress;
    private float nextThrowTime;
    private Camera mainCamera;
    private PlayerHealth playerHealth;
    private Animator animator;
    private Transform rightHand;
    private BuildManager buildManager;

    public int Knives => knives;
    public int MaxKnives => maxKnives;
    public int KillProgress => killProgress;
    public int KillsPerKnife => Mathf.Max(1, killsPerKnife);
    public int KillsToNextKnife => Mathf.Max(0, KillsPerKnife - killProgress);
    public int ThrownCount { get; private set; }
    public Vector3 LastAimPoint { get; private set; }

    /// <summary>Изменение боезапаса: (текущее, максимум).</summary>
    public event Action<int, int> AmmoChanged;

    private void Awake()
    {
        knives = Mathf.Clamp(startingKnives, 0, Mathf.Max(1, maxKnives));

        mainCamera = Camera.main;
        playerHealth = GetComponent<PlayerHealth>();
        animator = GetComponentInChildren<Animator>(true);

        if (animator != null && animator.isHuman)
        {
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }

        if (knifePrefab == null)
        {
            knifePrefab = Resources.Load<GameObject>("ThrowingKnife");
        }

        // Ножи выпадают с зомби сами, даже если сцена не была перенастроена.
        if (GetComponent<KnifeDropSystem>() == null)
        {
            gameObject.AddComponent<KnifeDropSystem>();
        }
    }

    private void Start()
    {
        EnemyHealth.AnyZombieKilled -= OnZombieKilled;
        EnemyHealth.AnyZombieKilled += OnZombieKilled;

        if (WaveManager.Instance != null)
        {
            WaveManager.Instance.WaveCompleted -= OnWaveCompleted;
            WaveManager.Instance.WaveCompleted += OnWaveCompleted;
        }

        NotifyAmmo();
    }

    private void OnDestroy()
    {
        EnemyHealth.AnyZombieKilled -= OnZombieKilled;

        if (WaveManager.Instance != null)
        {
            WaveManager.Instance.WaveCompleted -= OnWaveCompleted;
        }
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;
        if (playerHealth != null && playerHealth.IsDead) return;

        if (buildManager == null)
        {
            buildManager = BuildManager.Instance;
        }

        if (buildManager != null && buildManager.IsPlacing) return;

        if (Time.time < nextThrowTime) return;

        // На телефоне второй палец (джойстик + удар) в WebGL приходит как ПКМ,
        // поэтому нож бросается только отдельной экранной кнопкой.
        bool wantThrow = MobileBuild.IsMobile
            ? MobileInput.ConsumeKnife()
            : Input.GetMouseButtonDown(1);

        if (wantThrow)
        {
            Throw();
        }
    }

    /// <summary>Бросает один нож. Возвращает false, если боезапас пуст или бросок на кулдауне.</summary>
    public bool Throw()
    {
        if (knives <= 0) return false;
        if (Time.time < nextThrowTime) return false;
        if (GameTime.IsPaused) return false;
        if (playerHealth != null && playerHealth.IsDead) return false;
        if (knifePrefab == null)
        {
            Debug.LogWarning("[Knives] Не назначен префаб метательного ножа.");
            return false;
        }

        nextThrowTime = Time.time + Mathf.Max(0.05f, throwCooldown);

        Camera camera = mainCamera != null ? mainCamera : Camera.main;
        if (camera == null) return false;

        Vector3 origin = GetThrowOrigin(camera);
        Vector3 aimPoint = GetAimPoint(camera);
        LastAimPoint = aimPoint;

        Vector3 direction = aimPoint - origin;
        if (direction.sqrMagnitude < 0.01f) direction = camera.transform.forward;

        GameObject knifeObject = Instantiate(knifePrefab, origin, Quaternion.LookRotation(direction.normalized));
        knifeObject.name = "ThrowingKnife";

        ThrowingKnife knife = knifeObject.GetComponent<ThrowingKnife>();
        if (knife == null) knife = knifeObject.AddComponent<ThrowingKnife>();

        knife.Launch(origin, direction.normalized, throwSpeed,
            damage * Mathf.Max(0.1f, UpgradeSystem.DamageMultiplier), maxLifetime);

        knives--;
        ThrownCount++;

        GameAudio.PlaySwing();

        CameraFollow follow = FindFirstObjectByType<CameraFollow>();
        if (follow != null) follow.AddShake(shakeAmount);

        NotifyAmmo();
        return true;
    }

    private Vector3 GetThrowOrigin(Camera camera)
    {
        if (rightHand != null)
        {
            return rightHand.position + camera.transform.forward * 0.12f;
        }

        return transform.position + Vector3.up * 0.1f +
               camera.transform.right * 0.24f + camera.transform.forward * 0.45f;
    }

    private Vector3 GetAimPoint(Camera camera)
    {
        int playerLayer = LayerMask.NameToLayer("Player");
        int mask = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;

        Ray ray = new Ray(camera.transform.position, camera.transform.forward);

        if (Physics.Raycast(ray, out RaycastHit hit, 120f, mask, QueryTriggerInteraction.Ignore))
        {
            // Если между камерой и рукой есть препятствие, всё равно целимся в точку под прицелом.
            return hit.point;
        }

        return ray.origin + ray.direction * 60f;
    }

    private void OnZombieKilled(EnemyHealth zombie)
    {
        if (knives >= maxKnives) return;

        killProgress++;

        if (killProgress >= Mathf.Max(1, killsPerKnife))
        {
            killProgress = 0;
            knives = Mathf.Min(maxKnives, knives + 1);
            NotifyAmmo();
        }
    }

    private void OnWaveCompleted(int wave)
    {
        if (knives >= maxKnives) return;

        knives = Mathf.Min(maxKnives, knives + Mathf.Max(0, knivesPerWave));
        NotifyAmmo();
    }

    private void NotifyAmmo()
    {
        AmmoChanged?.Invoke(knives, maxKnives);
    }

    /// <summary>Добавляет ножи (награда, тесты). Возвращает фактическое количество.</summary>
    public int AddKnives(int amount)
    {
        int before = knives;
        knives = Mathf.Clamp(knives + Mathf.Max(0, amount), 0, maxKnives);

        if (knives != before) NotifyAmmo();
        return knives - before;
    }

    /// <summary>Сброс перед новым забегом без перезагрузки сцены.</summary>
    public void ResetAmmo()
    {
        knives = Mathf.Clamp(startingKnives, 0, maxKnives);
        killProgress = 0;
        nextThrowTime = 0f;
        ThrownCount = 0;
        NotifyAmmo();
    }
}
