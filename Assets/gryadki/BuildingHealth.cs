using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// Здоровье, уровень, ремонт и улучшение постройки. Все характеристики
/// берутся из GameBalanceConfig. Постройки с blocksMovement создают
/// препятствие навмеша; шипы не мешают движению зомби.
/// </summary>
public class BuildingHealth : MonoBehaviour
{
    [Header("Тип постройки (из GameBalanceConfig)")]
    [SerializeField] private BuildManager.BuildingType buildingType = BuildManager.BuildingType.WoodenTower;

    [Header("Навмеш")]
    [SerializeField] private bool blockNavMesh = true;
    [SerializeField] private float navMeshPadding = 0.7f;

    [Header("Визуальные эффекты")]
    [SerializeField] private ParticleSystem hitParticles;
    [SerializeField] private GameObject destructionEffectPrefab;
    [SerializeField] private Mesh brokenMesh;

    private NavMeshObstacle navObstacle;
    private MeshFilter meshFilter;
    private readonly List<Renderer> tintRenderers = new List<Renderer>();
    private readonly List<Color> originalColors = new List<Color>();
    private readonly List<MaterialPropertyBlock> tintBlocks = new List<MaterialPropertyBlock>();
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private bool initialized;
    private bool isDestroyed;
    private int level = 1;
    private float currentHealth;
    private float lastMaxHealth;
    private Transform mainCameraTransform;

    private Slider hpSlider;
    private GameObject canvasObject;
    private float hideBarAt;

    private static readonly List<BuildingHealth> activeBuildings = new List<BuildingHealth>();
    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    /// <summary>Все живые постройки в сцене (без поиска FindObjectsByType каждый кадр).</summary>
    public static IReadOnlyList<BuildingHealth> ActiveBuildings => activeBuildings;

    /// <summary>Любая постройка получила урон/ремонт/уровень или была выбрана целью.</summary>
    public static event Action<BuildingHealth> AnyChanged;

    /// <summary>Постройка уничтожена (до Destroy объекта).</summary>
    public static event Action<BuildingHealth> AnyDestroyed;

    public event Action<BuildingHealth> Changed;

    public BuildManager.BuildingType Kind
    {
        get => buildingType;
        set
        {
            buildingType = value;
            if (initialized)
            {
                // Тип меняется только при редакторской настройке/тестах до старта.
                initialized = false;
                EnsureInitialized();
            }
        }
    }

    public int Level => level;
    public int MaxLevel => Entry.maxLevel;
    public bool IsDestroyed => isDestroyed;
    public bool BlocksMovement => Entry.blocksMovement;
    public bool BlocksNavMesh => Entry.blocksMovement && blockNavMesh;
    public bool RequiresForestZone => Entry.requiresForestZone;
    public bool RequiresRockyZone => Entry.requiresRockyZone;
    public string DisplayName => GetDisplayName(buildingType);

    public GameBalanceConfig.BuildingBalance Entry => Config.GetBuilding(buildingType);

    public float CurrentHealth
    {
        get
        {
            EnsureInitialized();
            return currentHealth;
        }
    }

    public float MaxHealth
    {
        get
        {
            GameBalanceConfig.BuildingBalance entry = Entry;
            float levelScale = 1f + Mathf.Max(0f, entry.healthPerLevel) * Mathf.Max(0, level - 1);
            return Mathf.Max(1f, entry.maxHealth * levelScale * Mathf.Max(1f, UpgradeSystem.BuildingHealthMultiplier));
        }
    }

    public float HealthFraction => Mathf.Clamp01(CurrentHealth / Mathf.Max(1f, MaxHealth));

    /// <summary>Препятствие навмеша, добавленное постройке (для проверок).</summary>
    public NavMeshObstacle NavObstacle => navObstacle;

    public bool IsSelected { get; internal set; }

    private void Awake()
    {
        // Никаких изменений навмеша/реестра в Awake: префаб может использоваться как призрак.
        level = Mathf.Clamp(level, 1, Mathf.Max(1, Entry.maxLevel));
    }

    private void Start()
    {
        EnsureInitialized();
    }

    private GameBalanceConfig.BuildingBalance EntrySafe => Config.GetBuilding(buildingType);

    /// <summary>Инициализация постройки после установки (или при первом обращении).</summary>
    public void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        GameBalanceConfig.BuildingBalance entry = EntrySafe;
        level = Mathf.Clamp(level <= 0 ? 1 : level, 1, Mathf.Max(1, entry.maxLevel));
        lastMaxHealth = MaxHealth;
        currentHealth = lastMaxHealth;

        SetupNavMeshObstacle();

        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null) continue;
            tintRenderers.Add(renderer);
            originalColors.Add(GetRendererBaseColor(renderer));
            tintBlocks.Add(new MaterialPropertyBlock());
        }

        meshFilter = GetComponent<MeshFilter>();
        if (Camera.main != null) mainCameraTransform = Camera.main.transform;

        if (hitParticles == null) hitParticles = GetComponentInChildren<ParticleSystem>();

        CreateHealthBar();
        if (canvasObject != null) canvasObject.SetActive(false);

        if (!activeBuildings.Contains(this)) activeBuildings.Add(this);
        ApplyDamageTint();
    }

    /// <summary>Меняет тип до старта (вызывается BuildManager при установке).</summary>
    public void ConfigureKind(BuildManager.BuildingType type)
    {
        if (initialized) return;
        buildingType = type;
    }

    public void ConfigureKind(BuildManager.BuildingType type, int startLevel)
    {
        if (initialized) return;
        buildingType = type;
        level = Mathf.Clamp(startLevel, 1, Mathf.Max(1, EntrySafe.maxLevel));
    }

    private void SetupNavMeshObstacle()
    {
        if (!EntrySafe.blocksMovement || !blockNavMesh) return;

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

    private void OnDestroy()
    {
        activeBuildings.Remove(this);
        if (initialized && !isDestroyed)
        {
            AnyDestroyed?.Invoke(this);
        }
    }

    private void LateUpdate()
    {
        if (canvasObject == null) return;

        if (canvasObject.activeSelf)
        {
            if (mainCameraTransform == null && Camera.main != null)
                mainCameraTransform = Camera.main.transform;

            if (mainCameraTransform != null)
            {
                canvasObject.transform.LookAt(canvasObject.transform.position + mainCameraTransform.forward);
            }

            if (Time.time >= hideBarAt && !IsSelected)
            {
                canvasObject.SetActive(false);
            }
        }
    }

    // ==========================================================
    // Урон, ремонт, улучшение
    // ==========================================================

    public void TakeDamage(float damage)
    {
        if (isDestroyed || damage <= 0f) return;
        EnsureInitialized();

        float resist = Mathf.Clamp(UpgradeSystem.BuildingDamageResistance, 0f, 0.8f);
        float finalDamage = damage * (1f - resist);
        currentHealth = Mathf.Max(0f, currentHealth - finalDamage);
        ShowHealthBar();
        if (hitParticles != null) hitParticles.Play();
        GameAudio.PlayBuildingHit();
        ApplyDamageTint();

        if (currentHealth <= 0f)
        {
            Die();
            return;
        }

        NotifyChanged();
    }

    public int GetRepairCost()
    {
        if (isDestroyed) return 0;
        float missingFraction = 1f - HealthFraction;
        if (missingFraction <= 0.001f) return 0;

        float raw = Entry.repairFullCostGold * missingFraction * Mathf.Max(0.1f, UpgradeSystem.RepairCostMultiplier);
        return Mathf.Max(1, Mathf.CeilToInt(raw));
    }

    public bool NeedsRepair => !isDestroyed && GetRepairCost() > 0;

    public bool CanRepair()
    {
        if (!NeedsRepair) return false;
        EconomyManager economy = EconomyManager.Instance;
        return economy != null && economy.Gold >= GetRepairCost();
    }

    public bool TryRepair(out string failure)
    {
        failure = null;
        EnsureInitialized();

        int cost = GetRepairCost();
        if (cost <= 0)
        {
            failure = "Постройка не повреждена";
            return false;
        }

        EconomyManager economy = EconomyManager.Instance;
        if (economy == null || !economy.Spend(cost, 0, 0))
        {
            failure = "Не хватает ресурсов: " + cost + " зол.";
            return false;
        }

        currentHealth = MaxHealth;
        if (hpSlider != null) hpSlider.value = currentHealth;
        hideBarAt = Time.time + 1.2f;
        ApplyDamageTint();
        GameAudio.PlayBuild();
        NotifyChanged();
        return true;
    }

    public int GetUpgradeCost()
    {
        if (isDestroyed || level >= Entry.maxLevel) return 0;
        float raw = Entry.upgradeBaseCostGold * Mathf.Pow(Mathf.Max(1f, Entry.upgradeCostGrowth), Mathf.Max(0, level - 1));
        return Mathf.Max(1, Mathf.RoundToInt(raw));
    }

    public bool CanUpgrade()
    {
        if (isDestroyed || level >= Entry.maxLevel) return false;
        EconomyManager economy = EconomyManager.Instance;
        return economy != null && economy.Gold >= GetUpgradeCost();
    }

    public bool TryUpgrade(out string failure)
    {
        failure = null;
        EnsureInitialized();

        if (level >= Entry.maxLevel)
        {
            failure = "Максимальный уровень";
            return false;
        }

        int cost = GetUpgradeCost();
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null || !economy.Spend(cost, 0, 0))
        {
            failure = "Не хватает ресурсов: " + cost + " зол.";
            return false;
        }

        float oldMax = lastMaxHealth > 0f ? lastMaxHealth : MaxHealth;
        level++;
        float newMax = MaxHealth;
        lastMaxHealth = newMax;
        currentHealth = Mathf.Clamp(currentHealth + Mathf.Max(0f, newMax - oldMax), 1f, newMax);

        if (hpSlider != null)
        {
            hpSlider.maxValue = newMax;
            hpSlider.value = currentHealth;
        }

        CrossbowTurret turret = GetComponent<CrossbowTurret>();
        if (turret != null) turret.OnBuildingLevelChanged();

        SpikeTrap trap = GetComponent<SpikeTrap>();
        if (trap != null) trap.OnBuildingLevelChanged();

        ResourceProducer producer = GetComponent<ResourceProducer>();
        if (producer != null) producer.OnBuildingLevelChanged();

        ShowHealthBar();
        GameAudio.PlayUpgrade();
        NotifyChanged();
        return true;
    }

    /// <summary>Ремонт без платы (например, награда за просмотр рекламы).</summary>
    public void RepairFree()
    {
        if (isDestroyed) return;
        EnsureInitialized();
        currentHealth = MaxHealth;
        if (hpSlider != null) hpSlider.value = currentHealth;
        ApplyDamageTint();
        NotifyChanged();
    }

    /// <summary>Мгновенно восстанавливает долю недостающего здоровья (награда/карта).</summary>
    public void RepairMissingFraction(float fractionOfMissing)
    {
        if (isDestroyed) return;
        EnsureInitialized();
        float missing = MaxHealth - currentHealth;
        if (missing <= 0f) return;

        currentHealth = Mathf.Min(MaxHealth, currentHealth + missing * Mathf.Clamp01(fractionOfMissing));
        if (hpSlider != null) hpSlider.value = currentHealth;
        ApplyDamageTint();
        NotifyChanged();
    }

    /// <summary>Глобальное улучшение здоровья построек: добавляет разницу прочности.</summary>
    public void ApplyUpgradeHealth()
    {
        if (isDestroyed) return;
        EnsureInitialized();

        float oldMax = lastMaxHealth > 0f ? lastMaxHealth : MaxHealth;
        float newMax = MaxHealth;
        float diff = newMax - oldMax;
        if (diff > 0f) currentHealth += diff;
        lastMaxHealth = newMax;
        currentHealth = Mathf.Clamp(currentHealth, 0f, newMax);

        if (hpSlider != null)
        {
            hpSlider.maxValue = newMax;
            hpSlider.value = currentHealth;
        }

        ApplyDamageTint();
        NotifyChanged();
    }

    private void NotifyChanged()
    {
        Changed?.Invoke(this);
        AnyChanged?.Invoke(this);
    }

    private void Die()
    {
        if (isDestroyed) return;
        isDestroyed = true;

        // Сначала сообщаем подписчикам, пока объект ещё существует.
        AnyDestroyed?.Invoke(this);
        Changed?.Invoke(this);

        activeBuildings.Remove(this);
        gameObject.tag = "Untagged";

        Collider col = GetComponent<Collider>();
        if (col != null) col.enabled = false;
        if (navObstacle != null) navObstacle.enabled = false;

        if (destructionEffectPrefab != null)
        {
            GameObject fx = Instantiate(destructionEffectPrefab, transform.position, transform.rotation);
            Destroy(fx, 5f);
        }

        Debug.Log($"[Постройка] {gameObject.name} разрушена");
        GameAudio.PlayBuildingBreak();

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(0.3f);

        Destroy(gameObject);
    }

    // ==========================================================
    // Визуал
    // ==========================================================

    private static Color GetRendererBaseColor(Renderer renderer)
    {
        Material material = renderer.sharedMaterial;
        if (material == null) return Color.white;
        if (material.HasProperty(BaseColorId)) return material.GetColor(BaseColorId);
        if (material.HasProperty(ColorId)) return material.GetColor(ColorId);
        return material.color;
    }

    private void ApplyDamageTint()
    {
        if (tintRenderers.Count == 0) return;

        float fraction = !initialized ? 1f : Mathf.Clamp01(currentHealth / Mathf.Max(1f, MaxHealth));
        float darkness = Mathf.Lerp(0.42f, 1f, fraction);

        for (int i = 0; i < tintRenderers.Count; i++)
        {
            Renderer renderer = tintRenderers[i];
            if (renderer == null) continue;

            MaterialPropertyBlock block = tintBlocks[i];
            block.Clear();
            Color tinted = originalColors[i] * new Color(darkness, darkness, darkness, 1f);
            tinted.a = originalColors[i].a;
            block.SetColor(BaseColorId, tinted);
            block.SetColor(ColorId, tinted);
            renderer.SetPropertyBlock(block);
        }
    }

    private void ShowHealthBar()
    {
        if (canvasObject == null) return;
        if (!canvasObject.activeSelf) canvasObject.SetActive(true);
        if (hpSlider != null)
        {
            hpSlider.maxValue = MaxHealth;
            hpSlider.value = currentHealth;
        }
        hideBarAt = Time.time + 3f;
    }

    public void SetSelectedVisual(bool selected)
    {
        IsSelected = selected;
        if (canvasObject != null)
        {
            if (selected)
            {
                ShowHealthBar();
                hideBarAt = float.PositiveInfinity;
            }
            else
            {
                hideBarAt = Time.time + 0.8f;
            }
        }
    }

    private void CreateHealthBar()
    {
        canvasObject = new GameObject("HealthBar_Canvas");
        canvasObject.transform.SetParent(transform);
        canvasObject.transform.localPosition = new Vector3(0f, 2.5f, 0f);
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
        sliderRect.sizeDelta = new Vector2(120f, 15f);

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
        fillImage.color = new Color(0.35f, 0.82f, 0.4f, 1f);
        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.sizeDelta = Vector2.zero;

        hpSlider.fillRect = fillRect;
        hpSlider.targetGraphic = fillImage;
        hpSlider.maxValue = Mathf.Max(1f, MaxHealth);
        hpSlider.value = hpSlider.maxValue;
    }

    public static string GetDisplayName(BuildManager.BuildingType type)
    {
        switch (type)
        {
            case BuildManager.BuildingType.WoodenTower: return "Деревянная башня";
            case BuildManager.BuildingType.StoneBarricade: return "Каменная баррикада";
            case BuildManager.BuildingType.Ballista: return "Баллиста";
            case BuildManager.BuildingType.SpikeTrap: return "Шипы";
            case BuildManager.BuildingType.Sawmill: return "Лесопилка";
            case BuildManager.BuildingType.Quarry: return "Каменоломня";
            default: return "Постройка";
        }
    }
}
