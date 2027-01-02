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

    [Header("\u041F\u0440\u0435\u0444\u0430\u0431\u044B \u043F\u043E\u0441\u0442\u0440\u043E\u0435\u043A")]
    [SerializeField] private GameObject woodenTowerPrefab;
    [SerializeField] private GameObject stoneBarricadePrefab;
    [SerializeField] private GameObject ballistaPrefab;
    [SerializeField] private GameObject spikeTrapPrefab;
    [SerializeField] private GameObject sawmillPrefab;
    [SerializeField] private GameObject quarryPrefab;

    [Header("\u041D\u0430\u0441\u0442\u0440\u043E\u0439\u043A\u0438 \u0441\u0442\u0440\u043E\u0438\u0442\u0435\u043B\u044C\u0441\u0442\u0432\u0430")]
    [Tooltip("\u041A\u043B\u0430\u0432\u0438\u0448\u0430 \u043E\u0442\u043C\u0435\u043D\u044B/\u0432\u0445\u043E\u0434\u0430 \u0432 \u0440\u0435\u0436\u0438\u043C \u0441\u0442\u0440\u043E\u0438\u0442\u0435\u043B\u044C\u0441\u0442\u0432\u0430")]
    [SerializeField] private KeyCode buildKey = KeyCode.B;
    [Tooltip("\u0428\u0430\u0433 \u043F\u043E\u0432\u043E\u0440\u043E\u0442\u0430 \u043F\u043E\u0441\u0442\u0440\u043E\u0439\u043A\u0438 \u043F\u043E Q/E")]
    [SerializeField] private float rotationStep = 45f;
    [Tooltip("\u041C\u0430\u043A\u0441\u0438\u043C\u0430\u043B\u044C\u043D\u0430\u044F \u0434\u0438\u0441\u0442\u0430\u043D\u0446\u0438\u044F \u043B\u0443\u0447\u0430 \u043E\u0442 \u043A\u0430\u043C\u0435\u0440\u044B \u0434\u043E \u0437\u0435\u043C\u043B\u0438")]
    [SerializeField] private float maxRayDistance = 500f;
    [Tooltip("\u041C\u0438\u043D\u0438\u043C\u0430\u043B\u044C\u043D\u043E\u0435 \u0440\u0430\u0441\u0441\u0442\u043E\u044F\u043D\u0438\u0435 \u043E\u0442 \u0438\u0433\u0440\u043E\u043A\u0430 \u0434\u043E \u043F\u043E\u0441\u0442\u0440\u043E\u0439\u043A\u0438")]
    [SerializeField] private float minDistanceToPlayer = 1.2f;
    [Tooltip("\u0417\u0430\u043F\u0430\u0441 \u043D\u0430\u0434 \u043A\u0440\u044B\u0448\u0435\u0439, \u0447\u0442\u043E\u0431\u044B \u043F\u043E\u0441\u0442\u0440\u043E\u0439\u043A\u0443 \u043D\u0435\u043B\u044C\u0437\u044F \u0431\u044B\u043B\u043E \u043F\u043E\u0441\u0442\u0430\u0432\u0438\u0442\u044C \u043D\u0430 \u0434\u0440\u0443\u0433\u043E\u0435 \u0437\u0434\u0430\u043D\u0438\u0435")]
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
    private Vector2 lastGhostScreen;
    private bool hasLastGhostScreen;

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
        if (WeaponSystem.IsAnyBranchChoicePending) return;

        if (BuildRadialMenu.IsOpen || BuildRadialMenu.ClosedThisFrame) return;

        HandleHotkeys();

        if (!isPlacing)
        {
            if (MobileBuild.IsMobile)
            {
                HandleMobileSelectionTap();
                MobileInput.ClearPlaceTap();
            }
            else
            {
                HandleSelectionClick();
            }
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
            // Тап приходит только из области обзора (MobileTouchArea): кнопки и
            // панели HUD перехватывают касание раньше, поэтому проверка
            // IsPointerOverUI() здесь только блокировала установку.
            UpdateGhost(screenPosition);
            TryPlaceAtGhost();
            return;
        }

        if (MobileInput.HasPointer)
        {
            UpdateGhost(MobileInput.PointerPosition);
        }
        else if (hasLastGhostScreen)
        {
            // После поворота экрана пересчитываем призрак в той же точке
            // (с ограничением по новым границам), чтобы он не «залипал».
            UpdateGhost(ClampScreenPosition(lastGhostScreen));
        }
    }

    /// <summary>Тап по постройке выбирает её, тап по пустой земле снимает выбор.</summary>
    private void HandleMobileSelectionTap()
    {
        if (!MobileInput.ConsumePlaceTap(out Vector2 screenPosition)) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(screenPosition);
        if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, BuildRayMask(), QueryTriggerInteraction.Ignore))
        {
            BuildingHealth building = hit.collider.GetComponentInParent<BuildingHealth>();
            if (building != null && !building.IsDestroyed)
            {
                SelectBuilding(building);
                return;
            }
        }

        DeselectBuilding();
    }

    private static Vector2 ClampScreenPosition(Vector2 position)
    {
        position.x = Mathf.Clamp(position.x, 4f, Mathf.Max(4f, Screen.width - 4f));
        position.y = Mathf.Clamp(position.y, 4f, Mathf.Max(4f, Screen.height - 4f));
        return position;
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
            SetStatus("\u041D\u0435\u0442 \u043F\u043E\u0441\u0442\u0440\u043E\u0435\u043A");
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
        if (ServiceLockedByWave()) return false;

        if (selectedBuilding == null)
        {
            Fail("\u041F\u043E\u0441\u0442\u0440\u043E\u0439\u043A\u0430 \u043D\u0435 \u0432\u044B\u0431\u0440\u0430\u043D\u0430");
            return false;
        }

        if (!selectedBuilding.NeedsRepair)
        {
            SetStatus("\u041F\u043E\u0441\u0442\u0440\u043E\u0439\u043A\u0430 \u043D\u0435 \u043F\u043E\u0432\u0440\u0435\u0436\u0434\u0435\u043D\u0430");
            return false;
        }

        if (selectedBuilding.TryRepair(out string failure))
        {
            SetStatus("\u041E\u0442\u0440\u0435\u043C\u043E\u043D\u0442\u0438\u0440\u043E\u0432\u0430\u043D\u043E: " + selectedBuilding.DisplayName);
            return true;
        }

        Fail(failure ?? "\u041D\u0435 \u0443\u0434\u0430\u043B\u043E\u0441\u044C \u043E\u0442\u0440\u0435\u043C\u043E\u043D\u0442\u0438\u0440\u043E\u0432\u0430\u0442\u044C");
        return false;
    }

    public bool TryUpgradeSelected()
    {
        if (ServiceLockedByWave()) return false;

        if (selectedBuilding == null)
        {
            Fail("\u041F\u043E\u0441\u0442\u0440\u043E\u0439\u043A\u0430 \u043D\u0435 \u0432\u044B\u0431\u0440\u0430\u043D\u0430");
            return false;
        }

        if (selectedBuilding.Level >= selectedBuilding.MaxLevel)
        {
            Fail("\u041C\u0430\u043A\u0441\u0438\u043C\u0430\u043B\u044C\u043D\u044B\u0439 \u0443\u0440\u043E\u0432\u0435\u043D\u044C");
            return false;
        }

        if (selectedBuilding.TryUpgrade(out string failure))
        {
            SetStatus("\u0423\u043B\u0443\u0447\u0448\u0435\u043D\u043E: " + selectedBuilding.DisplayName + " (\u0443\u0440. " + selectedBuilding.Level + ")");
            return true;
        }

        Fail(failure ?? "\u041D\u0435 \u0443\u0434\u0430\u043B\u043E\u0441\u044C \u0443\u043B\u0443\u0447\u0448\u0438\u0442\u044C");
        return false;
    }

    public bool TryUpgradeStorage()
    {
        if (ServiceLockedByWave()) return false;

        EconomyManager economy = EconomyManager.Instance;
        if (economy == null) return false;

        if (economy.TryUpgradeStorage(out string failure))
        {
            SetStatus("\u0421\u043A\u043B\u0430\u0434 \u0443\u043B\u0443\u0447\u0448\u0435\u043D: \u0443\u0440. " + economy.StorageTier);
            return true;
        }

        Fail(failure ?? "\u041D\u0435 \u0443\u0434\u0430\u043B\u043E\u0441\u044C \u0443\u043B\u0443\u0447\u0448\u0438\u0442\u044C \u0441\u043A\u043B\u0430\u0434");
        return false;
    }

    // ==========================================================
    // Режим расстановки
    // ==========================================================

    /// <summary>Постройка по запросу LAN-игрока: те же правила зоны, места, фазы волны и стоимости.</summary>
    public bool TryPlaceFor(BuildingType type, Vector3 position, float yaw, out string failure)
    {
        failure = null;
        if (!CanPlaceDuringCurrentPhase(type)) { failure = WavePlacementDenied; return false; }
        if (!IsZoneValid(type, position)) { failure = GetZoneFailureMessage(type); return false; }
        if (!CanAfford(type)) { failure = "Не хватает ресурсов: " + GetMissingResourcesText(type); return false; }

        GameObject prefab = GetPrefab(type);
        if (prefab == null) { failure = "Префаб постройки не назначен: " + GetDisplayName(type); return false; }

        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        Vector3 groundPosition = position + Vector3.up * 0.02f;
        GameObject probe = CreateGhost(prefab);
        probe.transform.SetPositionAndRotation(groundPosition, rotation);
        Bounds bounds = CalculateBounds(probe);
        Destroy(probe);

        if (!IsPositionFree(bounds, groundPosition)) { failure = "Здесь уже что-то стоит"; return false; }

        return PlaceBuilding(type, position, rotation) != null;
    }

    public bool TryRepairBuilding(BuildingHealth building, out string failure)
    {
        failure = null;
        if (IsWaveActive()) { failure = WaveServiceDenied; return false; }
        if (building == null || building.IsDestroyed) { failure = "Постройка не найдена"; return false; }
        if (!building.NeedsRepair) { failure = "Постройка не повреждена"; return false; }
        return building.TryRepair(out failure);
    }

    public bool TryUpgradeBuilding(BuildingHealth building, out string failure)
    {
        failure = null;
        if (IsWaveActive()) { failure = WaveServiceDenied; return false; }
        if (building == null || building.IsDestroyed) { failure = "Постройка не найдена"; return false; }
        if (building.Level >= building.MaxLevel) { failure = "Максимальный уровень"; return false; }
        return building.TryUpgrade(out failure);
    }

    public bool TryUpgradeStorageFor(out string failure)
    {
        failure = null;
        if (IsWaveActive()) { failure = WaveServiceDenied; return false; }
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null) { failure = "Экономика ещё не готова"; return false; }
        return economy.TryUpgradeStorage(out failure);
    }

    private const string WavePlacementDenied = "Во время волны можно поставить только лесопилку или каменоломню";
    private const string WaveServiceDenied = "Во время волны нельзя ремонтировать и улучшать постройки, а также улучшать склад";

    private bool IsWaveActive()
    {
        WaveManager wm = WaveManager.Instance;
        return wm != null && (wm.CurrentPhase == WaveManager.Phase.Spawning || wm.CurrentPhase == WaveManager.Phase.Fighting);
    }

    public bool IsWaveActiveNow => IsWaveActive();

    public string WavePlacementDeniedMessage => WavePlacementDenied;

    public void NotifyWavePlacementDenied()
    {
        Fail(WavePlacementDenied);
    }

    private bool ServiceLockedByWave()
    {
        if (!IsWaveActive()) return false;
        Fail(WaveServiceDenied);
        return true;
    }

    public bool CanPlaceDuringCurrentPhase(BuildingType type)
    {
        if (!IsWaveActive()) return true;
        return type == BuildingType.Sawmill || type == BuildingType.Quarry;
    }

    public void BeginPlacement(BuildingType type)
    {
        if (!CanPlaceDuringCurrentPhase(type))
        {
            Fail(WavePlacementDenied);
            return;
        }

        currentType = type;

        GameObject prefab = GetPrefab(type);
        if (prefab == null)
        {
            Fail("\u041F\u0440\u0435\u0444\u0430\u0431 \u043F\u043E\u0441\u0442\u0440\u043E\u0439\u043A\u0438 \u043D\u0435 \u043D\u0430\u0437\u043D\u0430\u0447\u0435\u043D: " + GetDisplayName(type));
            return;
        }

        CancelPlacement(false);

        ghost = CreateGhost(prefab);
        ghostYaw = 0f;
        isPlacing = true;

        if (MobileBuild.IsMobile)
        {
            Vector2 startScreen = MobileInput.HasPointer
                ? MobileInput.PointerPosition
                : hasLastGhostScreen
                    ? ClampScreenPosition(lastGhostScreen)
                    : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            UpdateGhost(startScreen);
        }
        else
        {
            UpdateGhost();
        }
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

    /// <summary>Подтверждение установки отдельной экранной кнопкой на телефоне.</summary>
    public void ConfirmMobilePlacement()
    {
        if (!MobileBuild.IsMobile || !isPlacing) return;

        if (hasLastGhostScreen)
            UpdateGhost(ClampScreenPosition(lastGhostScreen));

        TryPlaceAtGhost();
    }

    private void UpdateGhost()
    {
        UpdateGhost(Input.mousePosition);
    }

    private void UpdateGhost(Vector2 screenPosition)
    {
        if (ghost == null) return;

        lastGhostScreen = screenPosition;
        hasLastGhostScreen = true;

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
            ghostReason = MobileBuild.IsMobile ? "\u041D\u0430\u0436\u043C\u0438 \u043D\u0430 \u0437\u0435\u043C\u043B\u044E" : "\u041D\u0430\u0432\u0435\u0434\u0438\u0442\u0435 \u043A\u0443\u0440\u0441\u043E\u0440 \u043D\u0430 \u0437\u0435\u043C\u043B\u044E";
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
        ghostValid = ghostAreaFree && ghostZoneOk && ghostAffordable && CanPlaceDuringCurrentPhase(currentType);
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
        if (entry.requiresForestZone) return "\u041B\u0435\u0441\u043E\u043F\u0438\u043B\u043A\u0443 \u043C\u043E\u0436\u043D\u043E \u0441\u0442\u0440\u043E\u0438\u0442\u044C \u0442\u043E\u043B\u044C\u043A\u043E \u0432 \u043B\u0435\u0441\u043D\u043E\u0439 \u0437\u043E\u043D\u0435";
        if (entry.requiresRockyZone) return "\u041A\u0430\u043C\u0435\u043D\u043E\u043B\u043E\u043C\u043D\u044E \u043C\u043E\u0436\u043D\u043E \u0441\u0442\u0440\u043E\u0438\u0442\u044C \u0442\u043E\u043B\u044C\u043A\u043E \u0432 \u0441\u043A\u0430\u043B\u044C\u043D\u043E\u0439 \u0437\u043E\u043D\u0435";
        return null;
    }

    /// <summary>Причина, по которой нельзя поставить постройку в точке (null — можно).</summary>
    public string GetPlacementFailureReason(Bounds bounds, Vector3 position)
    {
        if (!CanPlaceDuringCurrentPhase(currentType)) return WavePlacementDenied;
        if (!IsZoneValid(currentType, position)) return GetZoneFailureMessage(currentType);
        if (!IsPositionFree(bounds, position)) return "\u0417\u0434\u0435\u0441\u044C \u0443\u0436\u0435 \u0447\u0442\u043E-\u0442\u043E \u0441\u0442\u043E\u0438\u0442";
        if (!CanAfford(currentType)) return "\u041D\u0435 \u0445\u0432\u0430\u0442\u0430\u0435\u0442 \u0440\u0435\u0441\u0443\u0440\u0441\u043E\u0432: " + GetMissingResourcesText(currentType);
        return null;
    }

    private void TryPlaceAtGhost()
    {
        if (!CanPlaceDuringCurrentPhase(currentType))
        {
            Fail(WavePlacementDenied);
            return;
        }

        if (ghost == null || !ghost.activeSelf)
        {
            Fail(MobileBuild.IsMobile ? "\u041D\u0430\u0436\u043C\u0438 \u043D\u0430 \u0437\u0435\u043C\u043B\u044E" : "\u041D\u0430\u0432\u0435\u0434\u0438\u0442\u0435 \u043A\u0443\u0440\u0441\u043E\u0440 \u043D\u0430 \u0437\u0435\u043C\u043B\u044E");
            return;
        }

        if (!IsZoneValid(currentType, ghostPosition))
        {
            Fail(GetZoneFailureMessage(currentType));
            return;
        }

        if (!CanAfford(currentType))
        {
            Fail("\u041D\u0435 \u0445\u0432\u0430\u0442\u0430\u0435\u0442 \u0440\u0435\u0441\u0443\u0440\u0441\u043E\u0432: " + GetMissingResourcesText(currentType));
            return;
        }

        if (!IsPositionFree(ghostBounds, ghostPosition))
        {
            Fail("\u0417\u0434\u0435\u0441\u044C \u0443\u0436\u0435 \u0447\u0442\u043E-\u0442\u043E \u0441\u0442\u043E\u0438\u0442");
            return;
        }

        GameObject newBuilding = PlaceBuilding(currentType, ghostPosition, Quaternion.Euler(0f, ghostYaw, 0f));
        if (newBuilding == null) return;

        if (MobileBuild.IsMobile)
        {
            if (MobileInput.HasPointer) UpdateGhost(MobileInput.PointerPosition);
            else if (hasLastGhostScreen) UpdateGhost(ClampScreenPosition(lastGhostScreen));
            else UpdateGhost(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
        }
        else UpdateGhost();
    }

    private GameObject PlaceBuilding(BuildingType type, Vector3 position, Quaternion rotation)
    {
        GameObject prefab = GetPrefab(type);
        if (prefab == null)
        {
            Fail("\u041F\u0440\u0435\u0444\u0430\u0431 \u043F\u043E\u0441\u0442\u0440\u043E\u0439\u043A\u0438 \u043D\u0435 \u043D\u0430\u0437\u043D\u0430\u0447\u0435\u043D: " + GetDisplayName(type));
            return null;
        }

        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null || !economy.Spend(entry.costGold, entry.costWood, entry.costStone))
        {
            Fail("\u041D\u0435 \u0445\u0432\u0430\u0442\u0430\u0435\u0442 \u0440\u0435\u0441\u0443\u0440\u0441\u043E\u0432: " + GetMissingResourcesText(type));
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

        Debug.Log($"[BuildManager] \u041F\u043E\u0441\u0442\u0440\u043E\u0435\u043D\u043E: {GetDisplayName(type)} \u0437\u0430 {GetCostText(type)}");
        GameAudio.PlayBuild();
        BuildingPlaced?.Invoke(newBuilding);
        SetStatus("\u041F\u043E\u0441\u0442\u0440\u043E\u0435\u043D\u043E: " + GetDisplayName(type));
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
        if (entry.costGold > 0) parts.Add(entry.costGold + " \u0437\u043E\u043B.");
        if (entry.costWood > 0) parts.Add(entry.costWood + " \u0434\u0435\u0440.");
        if (entry.costStone > 0) parts.Add(entry.costStone + " \u043A\u0430\u043C.");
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
        if (missingGold > 0) parts.Add(missingGold + " \u0437\u043E\u043B.");
        if (missingWood > 0) parts.Add(missingWood + " \u0434\u0435\u0440.");
        if (missingStone > 0) parts.Add(missingStone + " \u043A\u0430\u043C.");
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
            case BuildingType.Sawmill: return "\u0434\u0435\u0440\u0435\u0432\u043E";
            case BuildingType.Quarry: return "\u043A\u0430\u043C\u0435\u043D\u044C";
            default: return "";
        }
    }

    public string GetZoneRequirementText(BuildingType type)
    {
        GameBalanceConfig.BuildingBalance entry = Config.GetBuilding(type);
        if (entry.requiresForestZone) return "\u0422\u043E\u043B\u044C\u043A\u043E \u0432 \u043B\u0435\u0441\u043D\u043E\u0439 \u0437\u043E\u043D\u0435";
        if (entry.requiresRockyZone) return "\u0422\u043E\u043B\u044C\u043A\u043E \u0432 \u0441\u043A\u0430\u043B\u044C\u043D\u043E\u0439 \u0437\u043E\u043D\u0435";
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
            ghostReason = "\u041F\u0440\u0438\u0437\u0440\u0430\u043A \u043D\u0435 \u0441\u043E\u0437\u0434\u0430\u043D";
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
        ghostValid = ghostAreaFree && ghostZoneOk && ghostAffordable && CanPlaceDuringCurrentPhase(currentType);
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
            failure = "\u041F\u0440\u0438\u0437\u0440\u0430\u043A \u043D\u0435 \u0441\u043E\u0437\u0434\u0430\u043D";
            return null;
        }

        ghostPosition = position + Vector3.up * 0.02f;
        ghost.transform.position = ghostPosition;
        ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);
        ghostBounds = CalculateBounds(ghost);

        if (!CanPlaceDuringCurrentPhase(currentType))
        {
            failure = WavePlacementDenied;
            return null;
        }

        if (!IsZoneValid(currentType, ghostPosition))
        {
            failure = GetZoneFailureMessage(currentType);
            return null;
        }

        if (!CanAfford(currentType))
        {
            failure = "\u041D\u0435 \u0445\u0432\u0430\u0442\u0430\u0435\u0442 \u0440\u0435\u0441\u0443\u0440\u0441\u043E\u0432: " + GetMissingResourcesText(currentType);
            return null;
        }

        if (!IsPositionFree(ghostBounds, ghostPosition))
        {
            failure = "\u0417\u0434\u0435\u0441\u044C \u0443\u0436\u0435 \u0447\u0442\u043E-\u0442\u043E \u0441\u0442\u043E\u0438\u0442";
            return null;
        }

        GameObject placed = PlaceBuilding(currentType, ghostPosition, Quaternion.Euler(0f, ghostYaw, 0f));
        if (placed == null) failure = "\u041D\u0435 \u0443\u0434\u0430\u043B\u043E\u0441\u044C \u043F\u043E\u0441\u0442\u0440\u043E\u0438\u0442\u044C";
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
