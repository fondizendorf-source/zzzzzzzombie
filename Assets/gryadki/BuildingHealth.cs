using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

public class BuildingHealth : MonoBehaviour
{
    [Header("Настройки здоровья")]
    [SerializeField] private float maxHealth = 100f;
    private float currentHealth;

    [Header("Навмеш")]
    [Tooltip("Постройка вырезает дыру в навмеше, чтобы зомби не проходили сквозь неё")]
    [SerializeField] private bool blockNavMesh = true;
    [Tooltip("Запас вокруг коллайдера, чтобы зомби не прижимались к стене")]
    [SerializeField] private float navMeshPadding = 0.7f;

    private NavMeshObstacle navObstacle;

    /// <summary>Препятствие навмеша, добавленное постройке (для проверок).</summary>
    public NavMeshObstacle NavObstacle => navObstacle;

    [Header("Визуальные эффекты (Gore/VFX)")]
    [SerializeField] private ParticleSystem hitParticles;
    [SerializeField] private GameObject destructionEffectPrefab;

    [Header("Стадии разрушения (Mesh/Цвет)")]
    [SerializeField] private Mesh brokenMesh;

    private MeshFilter meshFilter;
    private Renderer buildingRenderer;
    private Color originalColor;
    private bool isDestroyed = false;
    private Transform mainCameraTransform;

    private Slider hpSlider;
    private GameObject canvasObject;

    /// <summary>Здание уже разрушено — зомби больше не должны его выбирать целью.</summary>
    public bool IsDestroyed => isDestroyed;

    /// <summary>Текущая прочность постройки.</summary>
    public float CurrentHealth => currentHealth;

    /// <summary>Максимальная прочность с учётом улучшений.</summary>
    public float MaxHealth => maxHealth * Mathf.Max(1f, UpgradeSystem.BuildingHealthMultiplier);

    private void Awake()
    {
        SetupNavMeshObstacle();
    }

    /// <summary>
    /// Вырезает контур постройки из навмеша. Без этого зомби ведут себя так,
    /// будто здания нет: путь идёт через центр постройки.
    /// </summary>
    private void SetupNavMeshObstacle()
    {
        if (!blockNavMesh) return;

        navObstacle = GetComponent<NavMeshObstacle>();
        if (navObstacle == null) navObstacle = gameObject.AddComponent<NavMeshObstacle>();

        navObstacle.shape = NavMeshObstacleShape.Box;
        navObstacle.carving = true;
        navObstacle.carveOnlyStationary = true;
        navObstacle.carvingMoveThreshold = 0.1f;
        navObstacle.carvingTimeToStationary = 0.1f;

        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null)
        {
            navObstacle.center = box.center;
            navObstacle.size = new Vector3(
                Mathf.Max(0.5f, box.size.x + navMeshPadding),
                Mathf.Max(2f, box.size.y),
                Mathf.Max(0.5f, box.size.z + navMeshPadding));
        }
        else
        {
            navObstacle.center = new Vector3(0f, 1f, 0f);
            navObstacle.size = new Vector3(2.5f, 2.5f, 2.5f);
        }
    }

    private void Start()
    {
        currentHealth = maxHealth * Mathf.Max(1f, UpgradeSystem.BuildingHealthMultiplier);
        meshFilter = GetComponent<MeshFilter>();
        buildingRenderer = GetComponent<Renderer>();

        if (Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }

        CreateHealthBar();

        if (hitParticles == null)
        {
            hitParticles = GetComponentInChildren<ParticleSystem>();
        }

        if (buildingRenderer != null)
        {
            originalColor = buildingRenderer.material.color;
        }

        // Полоска здоровья появляется только после первого попадания
        if (canvasObject != null) canvasObject.SetActive(false);
    }
    private void LateUpdate()
    {
        if (canvasObject != null && mainCameraTransform != null)
        {
            canvasObject.transform.LookAt(canvasObject.transform.position + mainCameraTransform.forward);
        }
    }

    public void TakeDamage(float damage)
    {
        if (isDestroyed) return;
        currentHealth -= damage;

        if (canvasObject != null && !canvasObject.activeSelf) canvasObject.SetActive(true);
        if (hpSlider != null) hpSlider.value = currentHealth;
        if (hitParticles != null) hitParticles.Play();

        GameAudio.PlayBuildingHit();

        if (buildingRenderer != null)
        {
            float healthPercentage = Mathf.Clamp01(currentHealth / Mathf.Max(1f, maxHealth * UpgradeSystem.BuildingHealthMultiplier));
            buildingRenderer.material.color = Color.Lerp(Color.black, originalColor, healthPercentage);
        }

        if (currentHealth <= maxHealth * UpgradeSystem.BuildingHealthMultiplier * 0.5f && brokenMesh != null && meshFilter != null)
        {
            meshFilter.mesh = brokenMesh;
        }

        if (currentHealth <= 0) Die();
    }

    /// <summary>
    /// После улучшения «крепкие стены» здание получает новый максимум и полный ремонт.
    /// </summary>
    public void ApplyUpgradeHealth()
    {
        if (isDestroyed) return;

        float newMax = maxHealth * Mathf.Max(1f, UpgradeSystem.BuildingHealthMultiplier);
        currentHealth = newMax;

        if (hpSlider != null)
        {
            hpSlider.maxValue = newMax;
            hpSlider.value = newMax;
        }

        if (canvasObject != null) canvasObject.SetActive(false);

        if (buildingRenderer != null)
        {
            buildingRenderer.material.color = originalColor;
        }
    }

    private void Die()
    {
        isDestroyed = true;
        gameObject.tag = "Untagged";
        Collider col = GetComponent<Collider>();
        if (col != null) col.enabled = false;

        if (destructionEffectPrefab != null)
        {
            GameObject fx = Instantiate(destructionEffectPrefab, transform.position, transform.rotation);
            Destroy(fx, 5f);
        }

        // Раньше здесь вызывалась перестройка NavMesh в рантайме (surface.UpdateNavMesh).
        // На нечитаемых мешах это валило редактор: "Source mesh Cube does not allow read access".
        // Здание просто исчезает — этого достаточно, зомби идут к следующей цели.

        Debug.Log($"[Постройка] {gameObject.name} разрушена");

        GameAudio.PlayBuildingBreak();

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(0.3f);

        Destroy(gameObject);
    }

    private void CreateHealthBar()
    {
        canvasObject = new GameObject("HealthBar_Canvas");
        canvasObject.transform.SetParent(transform);
        canvasObject.transform.localPosition = new Vector3(0, 2.5f, 0);
        canvasObject.transform.localScale = new Vector3(0.008f, 0.008f, 0.008f);

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvasObject.AddComponent<CanvasScaler>();

        GameObject sliderObject = new GameObject("Slider");
        sliderObject.transform.SetParent(canvasObject.transform, false);

        hpSlider = sliderObject.AddComponent<Slider>();
        hpSlider.interactable = false;
        hpSlider.transition = Selectable.Transition.None;
        hpSlider.navigation = new Navigation { mode = Navigation.Mode.None };

        RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
        sliderRect.sizeDelta = new Vector2(120, 15);

        GameObject bgObject = new GameObject("Background");
        bgObject.transform.SetParent(sliderObject.transform, false);
        Image bgImage = bgObject.AddComponent<Image>();
        bgImage.color = new Color(0.15f, 0.15f, 0.15f, 0.8f);

        RectTransform bgRect = bgObject.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.sizeDelta = Vector2.zero;

        GameObject fillArea = new GameObject("Fill Area");
        fillArea.transform.SetParent(sliderObject.transform, false);
        RectTransform fillAreaRect = fillArea.AddComponent<RectTransform>();
        fillAreaRect.anchorMin = Vector2.zero;
        fillAreaRect.anchorMax = Vector2.one;
        fillAreaRect.sizeDelta = Vector2.zero;

        GameObject fillObject = new GameObject("Fill");
        fillObject.transform.SetParent(fillArea.transform, false);
        Image fillImage = fillObject.AddComponent<Image>();
        fillImage.color = Color.red;

        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(1f, 1f);
        fillRect.sizeDelta = Vector2.zero;

        hpSlider.fillRect = fillRect;
        hpSlider.targetGraphic = fillImage;
        hpSlider.maxValue = Mathf.Max(1f, maxHealth * Mathf.Max(1f, UpgradeSystem.BuildingHealthMultiplier));
        hpSlider.value = hpSlider.maxValue;
    }
}
