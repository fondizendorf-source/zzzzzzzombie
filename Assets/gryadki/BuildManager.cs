using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

/// <summary>
/// Строительство в любом месте карты: выбор постройки цифрами 1–6,
/// призрак-превью следует за курсором, ЛКМ — поставить, ПКМ/Esc — отмена, Q/E — поворот.
/// Ресурсы списываются только в момент успешной установки. Меню строительства
/// не ставит игру на паузу.
/// </summary>
public class BuildManager : MonoBehaviour
{
    public static BuildManager Instance { get; private set; }

    public enum BuildingType
    {
        WoodenTower = 0,
        StoneBarricade = 1,
        Ballista = 2,
        SpikeTrap = 3,
        Sawmill = 4,
        Quarry = 5
    }

    public const int BuildingTypeCount = 6;

    [Header("Префабы построек")]
    [SerializeField] private GameObject woodenTowerPrefab;
    [SerializeField] private GameObject stoneBarricadePrefab;
    [SerializeField] private GameObject ballistaPrefab;
    [SerializeField] private GameObject spikeTrapPrefab;
    [SerializeField] private GameObject sawmillPrefab;
    [SerializeField] private GameObject quarryPrefab;

    [Header("Настройки строительства")]
    [Tooltip("Клавиша отмены/входа в режим строительства")]
    [SerializeField] private KeyCode buildKey = KeyCode.B;
    [Tooltip("Шаг поворота постройки по Q/E")]
    [SerializeField] private float rotationStep = 45f;
    [Tooltip("Максимальная дистанция луча от камеры до земли")]
    [SerializeField] private float maxRayDistance = 500f;
    [Tooltip("Минимальное расстояние от игрока до постройки")]
    [SerializeField] private float minDistanceToPlayer = 1.2f;
    [Tooltip("Запас над крышей, чтобы постройку нельзя было поставить на другое здание")]
    [SerializeField] private float roofClearance = 0.75f;

    private BuildingType currentType = BuildingType.WoodenTower;
    private Transform playerTransform;

    private bool isPlacing;
    private GameObject ghost;
    private float ghostYaw;
    private bool ghostValid;
    private bool ghostAreaFree;
    private bool ghostZoneOk;
    private bool ghostAffordable;
    private string ghostReason = string.Empty;
    private Vector3 ghostPosition;
    private Bounds ghostBounds;

    private Material ghostOkMaterial;
    private Material ghostBadMaterial;

    private readonly List<PlacedBuilding> placedBuildings = new List<PlacedBuilding>();
    private BuildingHealth selectedBuilding;

    private struct PlacedBuilding
    {
        public Transform Transform;
        public Bounds Bounds;
    }

    /// <summary>Сообщение о неудачной попытке постройки — для UI.</summary>
    public event Action<string> BuildFailed;

    /// <summary>Успешно построено здание — для UI.</summary>
    public event Action<GameObject> BuildingPlaced;

    /// <summary>Информационное сообщение (построено/отремонтировано/улучшено/склад).</summary>
    public event Action<string> StatusMessage;

    /// <summary>Игрок выбрал другой тип постройки — для UI.</summary>
    public event Action<BuildingType> SelectionChanged;

    /// <summary>Режим расстановки включён/выключен — для UI.</summary>
    public event Action<bool> PlacementModeChanged;

    /// <summary>Выбрана/снята выбранная постройка — для UI.</summary>
    public event Action<BuildingHealth> BuildingSelectionChanged;

    public BuildingType CurrentType => currentType;
    public KeyCode BuildKey => buildKey;
    public bool IsPlacing => isPlacing;
    public BuildingHealth SelectedBuilding => selectedBuilding;
    public bool GhostValid => ghostValid;
    public string GhostReason => ghostReason;

    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null) playerTransform = playerObj.transform;

        BuildingHealth[] existing = FindObjectsByType<BuildingHealth>(FindObjectsSortMode.None);
        foreach (BuildingHealth building in existing)
        {
            if (building == null) continue;
            placedBuildings.Add(new PlacedBuilding
            {
                Transform = building.transform,
                Bounds = CalculateBounds(building.gameObject)
            });
        }

        BuildingHealth.AnyDestroyed += OnBuildingDestroyed;
    }

    private void OnDestroy()
    {
        BuildingHealth.AnyDestroyed -= OnBuildingDestroyed;
        if (Instance == this) Instance = null;
    }

    private void OnBuildingDestroyed(BuildingHealth building)
    {
        if (building == null) return;

        placedBuildings.RemoveAll(record => record.Transform == null || record.Transform == building.transform);

        if (selectedBuilding == building)
        {
            selectedBuilding = null;
            BuildingSelectionChanged?.Invoke(null);
        }
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;

        if (BuildRadialMenu.IsOpen || BuildRadialMenu.ClosedThisFrame) return;

        HandleHotkeys();

        if (!isPlacing)
        {
            HandleSelectionClick();
            if (MobileBuild.IsMobile) MobileInput.ClearPlaceTap();
            return;
        }

        if (MobileBuild.IsMobile)
        {
            HandleMobilePlacement();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Q)) RotateGhost(-rotationStep);
        else if (Input.GetKeyDown(KeyCode.E)) RotateGhost(rotationStep);

        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
        {
            CancelPlacement();
            return;
        }

        UpdateGhost();

        if (Input.GetMouseButtonDown(0) && !IsPointerOverUI())
        {
            TryPlaceAtGhost();
        }
    }

    private static bool IsPointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    /// <summary>Установка постройки касанием: короткий тап по земле.</summary>
    private void HandleMobilePlacement()
    {
        if (MobileInput.ConsumePlaceTap(out Vector2 screenPosition))
        {
            if (IsPointerOverUI()) return;
            UpdateGhost(screenPosition);
            TryPlaceAtGhost();
            return;
        }

        if (MobileInput.HasPointer)
        {
            UpdateGhost(MobileInput.PointerPosition);
        }
    }

    private void HandleSelectionClick()
    {
        if (Input.GetMouseButtonDown(1) && !IsPointerOverUI())
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Ray ray = cam.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, BuildRayMask(), QueryTriggerInteraction.Ignore))
                {
                    BuildingHealth building = hit.collider.GetComponentInParent<BuildingHealth>();
                    if (building != null && !building.IsDestroyed)
                    {
                        SelectBuilding(building);
                    }
                }
            }
        }
    }

    private void HandleHotkeys()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) SelectOrToggle(BuildingType.WoodenTower);
        else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) SelectOrToggle(BuildingType.StoneBarricade);
        else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) SelectOrToggle(BuildingType.Ballista);
        else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) SelectOrToggle(BuildingType.SpikeTrap);
        else if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Keypad5)) SelectOrToggle(BuildingType.Sawmill);
        else if (Input.GetKeyDown(KeyCode.Alpha6) || Input.GetKeyDown(KeyCode.Keypad6)) SelectOrToggle(BuildingType.Quarry);
        else if (Input.GetKeyDown(buildKey))
        {
            if (isPlacing) CancelPlacement();
        }
        else if (Input.GetKeyDown(KeyCode.T))
        {
            CycleSelection();
        }
        else if (Input.GetKeyDown(KeyCode.R))
        {
            TryRepairSelected();
        }
        else if (Input.GetKeyDown(KeyCode.U))
        {
            TryUpgradeSelected();
        }
        else if (Input.GetKeyDown(KeyCode.H))
        {
            TryUpgradeStorage();
        }
    }

    public void SelectOrToggle(BuildingType type)
    {
        if (isPlacing && currentType == type)
        {
            CancelPlacement();
            return;
        }

        if (currentType != type)
        {
            currentType = type;
            SelectionChanged?.Invoke(type);
        }

        BeginPlacement(type);
    }

    // ==========================================================
    // Выбор и обслуживание построек
    // ==========================================================

    public void SelectBuilding(BuildingHealth building)
    {
        if (selectedBuilding == building) return;

        if (selectedBuilding != null) selectedBuilding.SetSelectedVisual(false);
        selectedBuilding = building;
        if (selectedBuilding != null) selectedBuilding.SetSelectedVisual(true);

        BuildingSelectionChanged?.Invoke(selectedBuilding);
    }

    public void DeselectBuilding()
    {
        SelectBuilding(null);
    }

    public void CycleSelection()
    {
        var buildings = BuildingHealth.ActiveBuildings;
        if (buildings.Count == 0)
        {
            SetStatus("Нет построек");
            return;
        }

        int currentIndex = -1;
        for (int i = 0; i < buildings.Count; i++)
        {
            if (buildings[i] == selectedBuilding)
            {
                currentIndex = i;
                break;
            }
        }

        int nextIndex = (currentIndex + 1) % buildings.Count;
        SelectBuilding(buildings[nextIndex]);
    }

    public bool TryRepairSelected()
    {
        if (selectedBuilding == null)
        {
            Fail("Постройка не выбрана");
            return false;
        }

        if (!selectedBuilding.NeedsRepair)
        {
            SetStatus("Постройка не повреждена");
            return false;
        }

        if (selectedBuilding.TryRepair(out string failure))
        {
            SetStatus("Отремонтировано: " + selectedBuilding.DisplayName);
            return true;
        }

        Fail(failure ?? "Не удалось отремонтировать");
        return false;
    }

    public bool TryUpgradeSelected()
    {
        if (selectedBuilding == null)
        {
            Fail("Постройка не выбрана");
            return false;
        }

        if (selectedBuilding.Level >= selectedBuilding.MaxLevel)
        {
            Fail("Максимальный уровень");
            return false;
        }

        if (selectedBuilding.TryUpgrade(out string failure))
        {
            SetStatus("Улучшено: " + selectedBuilding.DisplayName + " (ур. " + selectedBuilding.Level + ")");
            return true;
        }

        Fail(failure ?? "Не удалось улучшить");
        return false;
    }

    public bool TryUpgradeStorage()
    {
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null) return false;

        if (economy.TryUpgradeStorage(out string failure))
        {
            SetStatus("Склад улучшен: ур. " + economy.StorageTier);
            return true;
        }

        Fail(failure ?? "Не удалось улучшить склад");
        return false;
    }

    // ==========================================================
    // Режим расстановки
    // ==========================================================

    public void BeginPlacement(BuildingType type)
    {
        currentType = type;

        GameObject prefab = GetPrefab(type);
        if (prefab == null)
        {
            Fail("Префаб постройки не назначен: " + GetDisplayName(type));
            return;
        }

        CancelPlacement(false);

        ghost = CreateGhost(prefab);
        ghostYaw = 0f;
        isPlacing = true;

        UpdateGhost();
        PlacementModeChanged?.Invoke(true);
    }

    public void CancelPlacement()
    {
        CancelPlacement(true);
    }

    private void CancelPlacement(bool notify)
    {
        if (ghost != null) Destroy(ghost);
        ghost = null;
        ghostValid = false;
        ghostReason = string.Empty;

        bool wasPlacing = isPlacing;
        isPlacing = false;

        if (notify && wasPlacing) PlacementModeChanged?.Invoke(false);
    }

    private void RotateGhost(float delta)
    {
        ghostYaw = Mathf.Repeat(ghostYaw + delta, 360f);
        if (ghost != null) ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);
    }

    /// <summary>Поворот призрака постройки кнопками на экране телефона.</summary>
    public void RotatePlacement(int direction)
    {
        if (!isPlacing) return;

        RotateGhost(direction >= 0 ? rotationStep : -rotationStep);
    }

    private void UpdateGhost()
    {
        UpdateGhost(Input.mousePosition);
    }

    private void UpdateGhost(Vector2 screenPosition)
    {
        if (ghost == null) return;

        Camera cam = Camera.main;
        if (cam == null)
        {
            ghost.SetActive(false);
            ghostValid = false;
            ghostReason = string.Empty;
            return;
        }

        int mask = BuildRayMask();
        Ray ray = cam.ScreenPointToRay(screenPosition);

        if (!Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, mask, QueryTriggerInteraction.Ignore)
            || hit.normal.y < 0.55f)
        {
            ghost.SetActive(false);
            ghostValid = false;
            ghostReason = MobileBuild.IsMobile ? "Нажми на землю" : "Наведите курсор на землю";
            return;
        }

        ghost.SetActive(true);
        ghostPosition = hit.point + Vector3.up * 0.02f;
        ghost.transform.position = ghostPosition;
        ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);

        ghostBounds = CalculateBounds(ghost);

        ghostAreaFree = IsPositionFree(ghostBounds, ghostPosition);
        ghostZoneOk = IsZoneValid(currentType, ghostPosition);
        ghostAffordable = CanAfford(currentType);
        ghostValid = ghostAreaFree && ghostZoneOk && ghostAffordable;
        ghostReason = GetPlacementFailureReason(ghostBounds, ghostPosition);

        ApplyGhostMaterial(ghostValid ? ghostOkMaterial : ghostBadMaterial);
    }

    private int BuildRayMask()
    {
        int mask = ~0;

        int playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer != -1) mask &= ~(1 << playerLayer);

        int enemyLayer = LayerMask.NameToLayer("Enemy");
        if (enemyLayer != -1) mask &= ~(1 << enemyLayer);

        int ragdollLayer = LayerMask.NameToLayer("Ragdoll");
        if (ragdollLayer != -1) mask &= ~(1 << ragdollLayer);

        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer != -1) mask &= ~(1 << uiLayer);

        return mask;
    }

    private bool IsPositionFree(Bounds bounds, Vector3 position)
    {
        for (int i = placedBuildings.Count - 1; i >= 0; i--)
        {
            PlacedBuilding record = placedBuildings[i];
            if (record.Transform == null)
            {
                placedBuildings.RemoveAt(i);
                continue;
            }

            Bounds existing = record.Bounds;
            existing.Expand(0.1f);
            Vector3 existingMax = existing.max;
            existingMax.y += Mathf.Max(0.1f, roofClearance);
            existing.max = existingMax;

            Bounds check = bounds;
            check.size = new Vector3(
                Mathf.Max(0.1f, check.size.x - 0.2f),
                check.size.y,
                Mathf.Max(0.1f, check.size.z - 0.2f));

            if (existing.Intersects(check)) return false;
        }

        if (playerTransform != null)
        {
            Vector3 playerFlat = new Vector3(playerTransform.position.x, 0f, playerTransform.position.z);
            Vector3 ghostFlat = new Vector3(position.x, 0f, position.z);

            if (Vector3.Distance(playerFlat, ghostFlat) < Mathf.Max(0.1f, minDistanceToPlayer)) return false;
        }

        return true;
    }

    public bool IsZoneValid(BuildingType type, Vector3 position)
    {
        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        if (entry.requiresForestZone) return BuildZone.ContainsKind(BuildZoneKind.Forest, position);
        if (entry.requiresRockyZone) return BuildZone.ContainsKind(BuildZoneKind.Rocky, position);
        return true;
    }

    private string GetZoneFailureMessage(BuildingType type)
    {
        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        if (entry.requiresForestZone) return "Лесопилку можно строить только в лесной зоне";
        if (entry.requiresRockyZone) return "Каменоломню можно строить только в скальной зоне";
        return null;
    }

    /// <summary>Причина, по которой нельзя поставить постройку в точке (null — можно).</summary>
    public string GetPlacementFailureReason(Bounds bounds, Vector3 position)
    {
        if (!IsZoneValid(currentType, position)) return GetZoneFailureMessage(currentType);
        if (!IsPositionFree(bounds, position)) return "Здесь уже что-то стоит";
        if (!CanAfford(currentType)) return "Не хватает ресурсов: " + GetMissingResourcesText(currentType);
        return null;
    }

    private void TryPlaceAtGhost()
    {
        if (ghost == null || !ghost.activeSelf)
        {
            Fail(MobileBuild.IsMobile ? "Нажми на землю" : "Наведите курсор на землю");
            return;
        }

        if (!IsZoneValid(currentType, ghostPosition))
        {
            Fail(GetZoneFailureMessage(currentType));
            return;
        }

        if (!CanAfford(currentType))
        {
            Fail("Не хватает ресурсов: " + GetMissingResourcesText(currentType));
            return;
        }

        if (!IsPositionFree(ghostBounds, ghostPosition))
        {
            Fail("Здесь уже что-то стоит");
            return;
        }

        GameObject newBuilding = PlaceBuilding(currentType, ghostPosition, Quaternion.Euler(0f, ghostYaw, 0f));
        if (newBuilding == null) return;

        if (MobileBuild.IsMobile && MobileInput.HasPointer) UpdateGhost(MobileInput.PointerPosition);
        else UpdateGhost();
    }

    private GameObject PlaceBuilding(BuildingType type, Vector3 position, Quaternion rotation)
    {
        GameObject prefab = GetPrefab(type);
        if (prefab == null)
        {
            Fail("Префаб постройки не назначен: " + GetDisplayName(type));
            return null;
        }

        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null || !economy.Spend(entry.costGold, entry.costWood, entry.costStone))
        {
            Fail("Не хватает ресурсов: " + GetMissingResourcesText(type));
            return null;
        }

        GameObject newBuilding = Instantiate(prefab, position, rotation);
        newBuilding.name = GetDisplayName(type);

        BuildingHealth health = newBuilding.GetComponentInChildren<BuildingHealth>();
        if (health != null)
        {
            health.ConfigureKind(type);
            health.EnsureInitialized();
        }

        placedBuildings.Add(new PlacedBuilding
        {
            Transform = newBuilding.transform,
            Bounds = CalculateBounds(newBuilding)
        });

        Debug.Log($"[BuildManager] Построено: {GetDisplayName(type)} за {GetCostText(type)}");
        GameAudio.PlayBuild();
        BuildingPlaced?.Invoke(newBuilding);
        SetStatus("Построено: " + GetDisplayName(type));
        return newBuilding;
    }

    // ==========================================================
    // Ресурсы
    // ==========================================================

    public bool CanAfford(BuildingType type)
    {
        EconomyManager e = EconomyManager.Instance;
        if (e == null) return false;

        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        return e.CanAfford(entry.costGold, entry.costWood, entry.costStone);
    }

    public BuildingCost GetCost(BuildingType type)
    {
        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        return new BuildingCost { gold = entry.costGold, wood = entry.costWood, stone = entry.costStone };
    }

    public string GetCostText(BuildingType type)
    {
        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        List<string> parts = new List<string>(3);
        if (entry.costGold > 0) parts.Add(entry.costGold + " зол.");
        if (entry.costWood > 0) parts.Add(entry.costWood + " дер.");
        if (entry.costStone > 0) parts.Add(entry.costStone + " кам.");
        return string.Join(" + ", parts);
    }

    /// <summary>Чего не хватает для постройки (пустая строка — хватает всего).</summary>
    public string GetMissingResourcesText(BuildingType type)
    {
        EconomyManager e = EconomyManager.Instance;
        if (e == null) return string.Empty;

        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        List<string> parts = new List<string>(3);
        int missingGold = Mathf.Max(0, entry.costGold - e.Gold);
        int missingWood = Mathf.Max(0, entry.costWood - e.Wood);
        int missingStone = Mathf.Max(0, entry.costStone - e.Stone);
        if (missingGold > 0) parts.Add(missingGold + " зол.");
        if (missingWood > 0) parts.Add(missingWood + " дер.");
        if (missingStone > 0) parts.Add(missingStone + " кам.");
        return string.Join(" + ", parts);
    }

    // ==========================================================
    // Призрак постройки
    // ==========================================================

    private GameObject CreateGhost(GameObject prefab)
    {
        GameObject instance = Instantiate(prefab);
        instance.name = "BuildGhost_" + prefab.name;

        foreach (Collider c in instance.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (MonoBehaviour mb in instance.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;

        foreach (NavMeshObstacle obstacle in instance.GetComponentsInChildren<NavMeshObstacle>(true))
        {
            obstacle.enabled = false;
            Destroy(obstacle);
        }

        foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        foreach (Canvas canvas in instance.GetComponentsInChildren<Canvas>(true))
        {
            canvas.gameObject.SetActive(false);
        }

        EnsureGhostMaterials();
        ApplyGhostMaterial(ghostOkMaterial);
        SetGhostShadows(instance);

        return instance;
    }

    private void EnsureGhostMaterials()
    {
        if (ghostOkMaterial != null && ghostBadMaterial != null) return;

        ghostOkMaterial = CreateGhostMaterial(new Color(0.35f, 1f, 0.45f, 0.45f));
        ghostBadMaterial = CreateGhostMaterial(new Color(1f, 0.3f, 0.3f, 0.45f));
    }

    private Material CreateGhostMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        Material material = new Material(shader);
        material.name = "BuildGhostMaterial";

        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else material.color = color;

        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_AlphaClip")) material.SetFloat("_AlphaClip", 0f);

        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;

        return material;
    }

    private void ApplyGhostMaterial(Material material)
    {
        if (ghost == null || material == null) return;

        foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++) mats[i] = material;
            renderer.sharedMaterials = mats;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    private void SetGhostShadows(GameObject instance)
    {
        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    // ==========================================================
    // Информация для UI
    // ==========================================================

    public GameObject GetPrefab(BuildingType type)
    {
        switch (type)
        {
            case BuildingType.WoodenTower: return woodenTowerPrefab;
            case BuildingType.StoneBarricade: return stoneBarricadePrefab;
            case BuildingType.Ballista: return ballistaPrefab;
            case BuildingType.SpikeTrap: return spikeTrapPrefab;
            case BuildingType.Sawmill: return sawmillPrefab;
            case BuildingType.Quarry: return quarryPrefab;
            default: return null;
        }
    }

    public string GetDisplayName(BuildingType type)
    {
        return BuildingHealth.GetDisplayName(type);
    }

    public string GetResourceName(BuildingType type)
    {
        switch (type)
        {
            case BuildingType.Sawmill: return "дерево";
            case BuildingType.Quarry: return "камень";
            default: return "";
        }
    }

    public string GetZoneRequirementText(BuildingType type)
    {
        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        if (entry.requiresForestZone) return "Только в лесной зоне";
        if (entry.requiresRockyZone) return "Только в скальной зоне";
        return string.Empty;
    }

    public string GetHotkeyText(BuildingType type)
    {
        return ((int)type + 1).ToString();
    }

    // ==========================================================
    // Служебное
    // ==========================================================

    private void SetStatus(string message)
    {
        StatusMessage?.Invoke(message);
    }

    private void Fail(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        Debug.Log("[BuildManager] " + message);
        BuildFailed?.Invoke(message);
        StatusMessage?.Invoke(message);
    }

    public static Bounds CalculateBounds(GameObject go)
    {
        bool hasBounds = false;
        Bounds result = new Bounds(go.transform.position, Vector3.one);

        foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null) continue;

            if (!hasBounds)
            {
                result = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                result.Encapsulate(renderer.bounds);
            }
        }

        foreach (Collider collider in go.GetComponentsInChildren<Collider>(true))
        {
            if (collider == null || !collider.enabled) continue;

            if (!hasBounds)
            {
                result = collider.bounds;
                hasBounds = true;
            }
            else
            {
                result.Encapsulate(collider.bounds);
            }
        }

        return result;
    }

    // ==========================================================
    // Проверки для Play Mode автотестов
    // ==========================================================

#if UNITY_EDITOR
    public int PlacedBuildingCountForTests => placedBuildings.Count;

    /// <summary>Текущий призрак постройки — для Play Mode автотестов.</summary>
    public GameObject GhostForTests => ghost;

    public BuildingHealth SelectedBuildingForTests => selectedBuilding;

    public Bounds CalculateBoundsForTests(GameObject go)
    {
        return CalculateBounds(go);
    }

    public bool IsPositionFreeForTests(Bounds bounds, Vector3 position)
    {
        return IsPositionFree(bounds, position);
    }

    public void RegisterBuildingForTests(GameObject building)
    {
        if (building == null) return;

        placedBuildings.Add(new PlacedBuilding
        {
            Transform = building.transform,
            Bounds = CalculateBounds(building)
        });
    }

    public void UnregisterBuildingForTests(GameObject building)
    {
        if (building == null) return;
        placedBuildings.RemoveAll(record => record.Transform == building.transform);
    }

    public GameObject PlaceAtForTests(BuildingType type, Vector3 position, float yaw = 0f)
    {
        return PlaceBuilding(type, position, Quaternion.Euler(0f, yaw, 0f));
    }

    /// <summary>
    /// Проверка призрака в заданной точке (как при наведении курсора) — для Play Mode автотестов.
    /// </summary>
    public bool EvaluateGhostAtForTests(Vector3 position, out string reason)
    {
        if (ghost == null)
        {
            ghostValid = false;
            ghostReason = "Призрак не создан";
            reason = ghostReason;
            return false;
        }

        ghost.SetActive(true);
        ghostPosition = position + Vector3.up * 0.02f;
        ghost.transform.position = ghostPosition;
        ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);

        ghostBounds = CalculateBounds(ghost);
        ghostAreaFree = IsPositionFree(ghostBounds, ghostPosition);
        ghostZoneOk = IsZoneValid(currentType, ghostPosition);
        ghostAffordable = CanAfford(currentType);
        ghostValid = ghostAreaFree && ghostZoneOk && ghostAffordable;
        reason = GetPlacementFailureReason(ghostBounds, ghostPosition) ?? string.Empty;
        ghostReason = reason;
        EnsureGhostMaterials();
        ApplyGhostMaterial(ghostValid ? ghostOkMaterial : ghostBadMaterial);
        return ghostValid;
    }

    /// <summary>
    /// Попытка поставить выбранную постройку в точке (с теми же проверками, что и в бою).
    /// </summary>
    public GameObject TryPlaceAtForTests(Vector3 position, out string failure)
    {
        failure = null;
        if (ghost == null)
        {
            failure = "Призрак не создан";
            return null;
        }

        ghostPosition = position + Vector3.up * 0.02f;
        ghost.transform.position = ghostPosition;
        ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);
        ghostBounds = CalculateBounds(ghost);

        if (!IsZoneValid(currentType, ghostPosition))
        {
            failure = GetZoneFailureMessage(currentType);
            return null;
        }

        if (!CanAfford(currentType))
        {
            failure = "Не хватает ресурсов: " + GetMissingResourcesText(currentType);
            return null;
        }

        if (!IsPositionFree(ghostBounds, ghostPosition))
        {
            failure = "Здесь уже что-то стоит";
            return null;
        }

        GameObject placed = PlaceBuilding(currentType, ghostPosition, Quaternion.Euler(0f, ghostYaw, 0f));
        if (placed == null) failure = "Не удалось построить";
        return placed;
    }

#endif

    // Совместимость с внешними скриптами
    public GameObject GetBuildingToBuild() => GetPrefab(currentType);
    public void Select(BuildingType type) => BeginPlacement(type);
    public void SelectWoodenTower() => BeginPlacement(BuildingType.WoodenTower);
    public void SelectStoneBarricade() => BeginPlacement(BuildingType.StoneBarricade);
    public void SelectBallista() => BeginPlacement(BuildingType.Ballista);
    public void SelectSpikeTrap() => BeginPlacement(BuildingType.SpikeTrap);
    public void SelectSawmill() => BeginPlacement(BuildingType.Sawmill);
    public void SelectQuarry() => BeginPlacement(BuildingType.Quarry);
}

/// <summary>Стоимость постройки в трёх ресурсах (для UI и тестов).</summary>
public struct BuildingCost
{
    public int gold;
    public int wood;
    public int stone;
}
