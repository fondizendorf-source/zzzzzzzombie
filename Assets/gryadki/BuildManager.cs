using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Строительство в любом месте карты: выбор постройки цифрами 1–7,
/// призрак-превью следует за курсором, ЛКМ — поставить, ПКМ/Esc — отмена, Q/E — поворот.
/// Ресурсы списываются только в момент успешной установки.
/// </summary>
public class BuildManager : MonoBehaviour
{
    public static BuildManager Instance { get; private set; }

    public enum BuildingType
    {
        Farm = 0,
        Sawmill = 1,
        Quarry = 2,
        WoodBarricade = 3,
        ReinforcedBarricade = 4,
        StoneBarricade = 5,
        CrossbowTurret = 6
    }

    public const int BuildingTypeCount = 7;

    [Header("Префабы построек")]
    [SerializeField] private GameObject farmPrefab;
    [SerializeField] private GameObject sawmillPrefab;
    [SerializeField] private GameObject quarryPrefab;
    [SerializeField] private GameObject woodBarricadePrefab;
    [SerializeField] private GameObject reinforcedBarricadePrefab;
    [SerializeField] private GameObject stoneBarricadePrefab;
    [SerializeField] private GameObject crossbowTurretPrefab;

    [Header("Стоимость: ферма")]
    [SerializeField] private int farmGoldCost = 50;

    [Header("Стоимость: лесопилка")]
    [SerializeField] private int sawmillGoldCost = 100;
    [SerializeField] private int sawmillFoodCost = 30;

    [Header("Стоимость: каменоломня")]
    [SerializeField] private int quarryGoldCost = 200;
    [SerializeField] private int quarryFoodCost = 80;
    [SerializeField] private int quarryWoodCost = 50;

    [Header("Стоимость: баррикады")]
    [SerializeField] private int woodBarricadeWoodCost = 20;
    [SerializeField] private int reinforcedBarricadeWoodCost = 40;
    [SerializeField] private int reinforcedBarricadeStoneCost = 20;
    [SerializeField] private int stoneBarricadeStoneCost = 60;
    [SerializeField] private int stoneBarricadeWoodCost = 20;

    [Header("Стоимость: арбалетная башня")]
    [SerializeField] private int crossbowGoldCost = 150;
    [SerializeField] private int crossbowWoodCost = 60;
    [SerializeField] private int crossbowStoneCost = 40;

    [Header("Настройки строительства")]
    [Tooltip("Клавиша входа/выхода из режима строительства")]
    [SerializeField] private KeyCode buildKey = KeyCode.B;
    [Tooltip("Шаг поворота постройки по Q/E")]
    [SerializeField] private float rotationStep = 45f;
    [Tooltip("Максимальная дистанция луча от камеры до земли")]
    [SerializeField] private float maxRayDistance = 500f;
    [Tooltip("Минимальное расстояние от игрока до постройки")]
    [SerializeField] private float minDistanceToPlayer = 1.2f;
    [Tooltip("Запас над крышей, чтобы постройку нельзя было поставить на другое здание")]
    [SerializeField] private float roofClearance = 0.75f;

    private BuildingType currentType = BuildingType.Farm;
    private Transform playerTransform;

    private bool isPlacing;
    private GameObject ghost;
    private float ghostYaw;
    private bool ghostValid;
    private Vector3 ghostPosition;
    private Bounds ghostBounds;

    private Material ghostOkMaterial;
    private Material ghostBadMaterial;

    private readonly List<PlacedBuilding> placedBuildings = new List<PlacedBuilding>();

    private struct PlacedBuilding
    {
        public Transform Transform;
        public Bounds Bounds;
    }

    /// <summary>Сообщение о неудачной попытке постройки — для UI.</summary>
    public event Action<string> BuildFailed;

    /// <summary>Успешно построено здание — для UI.</summary>
    public event Action<GameObject> BuildingPlaced;

    /// <summary>Игрок выбрал другой тип постройки — для UI.</summary>
    public event Action<BuildingType> SelectionChanged;

    /// <summary>Режим расстановки включён/выключен — для UI.</summary>
    public event Action<bool> PlacementModeChanged;

    public BuildingType CurrentType => currentType;
    public KeyCode BuildKey => buildKey;
    public bool IsPlacing => isPlacing;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null) playerTransform = playerObj.transform;

        // Запоминаем уже стоящие на сцене здания, чтобы не строить в них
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

        if (EconomyManager.Instance != null)
        {
            // Стартовый набор, чтобы баррикады можно было строить с первых минут
            if (EconomyManager.Instance.Wood < 60) EconomyManager.Instance.Wood = 60;
            if (EconomyManager.Instance.Stone < 30) EconomyManager.Instance.Stone = 30;
        }
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;

        HandleHotkeys();

        if (!isPlacing) return;

        if (Input.GetKeyDown(KeyCode.Q)) RotateGhost(-rotationStep);
        else if (Input.GetKeyDown(KeyCode.E)) RotateGhost(rotationStep);

        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
        {
            CancelPlacement();
            return;
        }

        UpdateGhost();

        if (Input.GetMouseButtonDown(0))
        {
            TryPlaceAtGhost();
        }
    }

    private void HandleHotkeys()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) SelectOrToggle(BuildingType.Farm);
        else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) SelectOrToggle(BuildingType.Sawmill);
        else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) SelectOrToggle(BuildingType.Quarry);
        else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) SelectOrToggle(BuildingType.WoodBarricade);
        else if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Keypad5)) SelectOrToggle(BuildingType.ReinforcedBarricade);
        else if (Input.GetKeyDown(KeyCode.Alpha6) || Input.GetKeyDown(KeyCode.Keypad6)) SelectOrToggle(BuildingType.StoneBarricade);
        else if (Input.GetKeyDown(KeyCode.Alpha7) || Input.GetKeyDown(KeyCode.Keypad7)) SelectOrToggle(BuildingType.CrossbowTurret);
        else if (Input.GetKeyDown(buildKey))
        {
            if (isPlacing) CancelPlacement();
            else BeginPlacement(currentType);
        }
    }

    private void SelectOrToggle(BuildingType type)
    {
        // Повторное нажатие той же цифры выключает режим строительства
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

        bool wasPlacing = isPlacing;
        isPlacing = false;

        if (notify && wasPlacing) PlacementModeChanged?.Invoke(false);
        else if (notify) PlacementModeChanged?.Invoke(false);
    }

    private void RotateGhost(float delta)
    {
        ghostYaw = Mathf.Repeat(ghostYaw + delta, 360f);
        if (ghost != null) ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);
    }

    private void UpdateGhost()
    {
        if (ghost == null) return;

        Camera cam = Camera.main;
        if (cam == null)
        {
            ghost.SetActive(false);
            ghostValid = false;
            return;
        }

        int mask = BuildRayMask();
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);

        if (!Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, mask, QueryTriggerInteraction.Ignore)
            || hit.normal.y < 0.55f)
        {
            ghost.SetActive(false);
            ghostValid = false;
            return;
        }

        ghost.SetActive(true);
        ghostPosition = hit.point + Vector3.up * 0.02f;
        ghost.transform.position = ghostPosition;
        ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);

        ghostBounds = CalculateBounds(ghost);

        ghostValid = IsPositionFree(ghostBounds, ghostPosition) && CanAfford(currentType);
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

            // Полные габариты здания плюс запас сверху: призрак, поставленный
            // на крышу, должен считаться пересекающимся с этим зданием.
            existing.Expand(0.1f);
            Vector3 existingMax = existing.max;
            existingMax.y += Mathf.Max(0.1f, roofClearance);
            existing.max = existingMax;

            // Немного уменьшаем призрак, чтобы баррикады можно было ставить вплотную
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

    private void TryPlaceAtGhost()
    {
        if (ghost == null || !ghost.activeSelf)
        {
            Fail("Наведите курсор на землю");
            return;
        }

        if (!CanAfford(currentType))
        {
            Fail("Не хватает ресурсов: " + GetCostText(currentType));
            return;
        }

        if (!IsPositionFree(ghostBounds, ghostPosition))
        {
            Fail("Здесь уже что-то стоит");
            return;
        }

        GameObject prefab = GetPrefab(currentType);
        if (prefab == null)
        {
            Fail("Префаб постройки не назначен: " + GetDisplayName(currentType));
            return;
        }

        // Списываем ресурсы только когда всё проверено
        if (!SpendResources(currentType)) return;

        Quaternion rotation = Quaternion.Euler(0f, ghostYaw, 0f);
        GameObject newBuilding = Instantiate(prefab, ghostPosition, rotation);
        newBuilding.name = GetDisplayName(currentType);

        placedBuildings.Add(new PlacedBuilding
        {
            Transform = newBuilding.transform,
            Bounds = CalculateBounds(newBuilding)
        });

        Debug.Log($"[BuildManager] Построено: {GetDisplayName(currentType)} за {GetCostText(currentType)}");
        GameAudio.PlayBuild();
        BuildingPlaced?.Invoke(newBuilding);

        // Остаёмся в режиме расстановки: удобно строить линию баррикад
        UpdateGhost();
    }

    // ==========================================================
    // Ресурсы
    // ==========================================================

    public bool CanAfford(BuildingType type)
    {
        EconomyManager e = EconomyManager.Instance;
        if (e == null) return false;

        switch (type)
        {
            case BuildingType.Farm:
                return e.Gold >= farmGoldCost;

            case BuildingType.Sawmill:
                return e.Gold >= sawmillGoldCost && e.Food >= sawmillFoodCost;

            case BuildingType.Quarry:
                return e.Gold >= quarryGoldCost && e.Food >= quarryFoodCost && e.Wood >= quarryWoodCost;

            case BuildingType.WoodBarricade:
                return e.Wood >= woodBarricadeWoodCost;

            case BuildingType.ReinforcedBarricade:
                return e.Wood >= reinforcedBarricadeWoodCost && e.Stone >= reinforcedBarricadeStoneCost;

            case BuildingType.StoneBarricade:
                return e.Stone >= stoneBarricadeStoneCost && e.Wood >= stoneBarricadeWoodCost;

            case BuildingType.CrossbowTurret:
                return e.Gold >= crossbowGoldCost && e.Wood >= crossbowWoodCost && e.Stone >= crossbowStoneCost;

            default:
                return false;
        }
    }

    private bool SpendResources(BuildingType type)
    {
        EconomyManager e = EconomyManager.Instance;
        if (e == null || !CanAfford(type)) return false;

        switch (type)
        {
            case BuildingType.Farm:
                e.Gold -= farmGoldCost;
                break;

            case BuildingType.Sawmill:
                e.Gold -= sawmillGoldCost;
                e.Food -= sawmillFoodCost;
                break;

            case BuildingType.Quarry:
                e.Gold -= quarryGoldCost;
                e.Food -= quarryFoodCost;
                e.Wood -= quarryWoodCost;
                break;

            case BuildingType.WoodBarricade:
                e.Wood -= woodBarricadeWoodCost;
                break;

            case BuildingType.ReinforcedBarricade:
                e.Wood -= reinforcedBarricadeWoodCost;
                e.Stone -= reinforcedBarricadeStoneCost;
                break;

            case BuildingType.StoneBarricade:
                e.Stone -= stoneBarricadeStoneCost;
                e.Wood -= stoneBarricadeWoodCost;
                break;

            case BuildingType.CrossbowTurret:
                e.Gold -= crossbowGoldCost;
                e.Wood -= crossbowWoodCost;
                e.Stone -= crossbowStoneCost;
                break;
        }

        return true;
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
            case BuildingType.Farm: return farmPrefab;
            case BuildingType.Sawmill: return sawmillPrefab;
            case BuildingType.Quarry: return quarryPrefab;
            case BuildingType.WoodBarricade: return woodBarricadePrefab;
            case BuildingType.ReinforcedBarricade: return reinforcedBarricadePrefab;
            case BuildingType.StoneBarricade: return stoneBarricadePrefab;
            case BuildingType.CrossbowTurret: return crossbowTurretPrefab;
            default: return null;
        }
    }

    public string GetDisplayName(BuildingType type)
    {
        switch (type)
        {
            case BuildingType.Farm: return "Ферма";
            case BuildingType.Sawmill: return "Лесопилка";
            case BuildingType.Quarry: return "Каменоломня";
            case BuildingType.WoodBarricade: return "Деревянная баррикада";
            case BuildingType.ReinforcedBarricade: return "Укреплённая баррикада";
            case BuildingType.StoneBarricade: return "Каменная баррикада";
            case BuildingType.CrossbowTurret: return "Арбалетная башня";
            default: return "?";
        }
    }

    public string GetResourceName(BuildingType type)
    {
        switch (type)
        {
            case BuildingType.Farm: return "еда";
            case BuildingType.Sawmill: return "дерево";
            case BuildingType.Quarry: return "камень";
            case BuildingType.WoodBarricade: return "дерево";
            case BuildingType.ReinforcedBarricade: return "дерево";
            case BuildingType.StoneBarricade: return "камень";
            case BuildingType.CrossbowTurret: return "защита";
            default: return "";
        }
    }

    public string GetCostText(BuildingType type)
    {
        switch (type)
        {
            case BuildingType.Farm:
                return farmGoldCost + " зол.";

            case BuildingType.Sawmill:
                return sawmillGoldCost + " зол. + " + sawmillFoodCost + " еды";

            case BuildingType.Quarry:
                return quarryGoldCost + " зол. + " + quarryFoodCost + " еды + " + quarryWoodCost + " дер.";

            case BuildingType.WoodBarricade:
                return woodBarricadeWoodCost + " дер.";

            case BuildingType.ReinforcedBarricade:
                return reinforcedBarricadeWoodCost + " дер. + " + reinforcedBarricadeStoneCost + " кам.";

            case BuildingType.StoneBarricade:
                return stoneBarricadeStoneCost + " кам. + " + stoneBarricadeWoodCost + " дер.";

            case BuildingType.CrossbowTurret:
                return crossbowGoldCost + " зол. + " + crossbowWoodCost + " дер. + " + crossbowStoneCost + " кам.";

            default:
                return "";
        }
    }

    public string GetHotkeyText(BuildingType type)
    {
        return ((int)type + 1).ToString();
    }

    // ==========================================================
    // Служебное
    // ==========================================================

    private void Fail(string message)
    {
        Debug.Log("[BuildManager] " + message);
        BuildFailed?.Invoke(message);
    }

    private static Bounds CalculateBounds(GameObject go)
    {
        bool hasBounds = false;
        Bounds result = new Bounds(go.transform.position, Vector3.one);

        // Учитываем и рендеры, и коллайдеры: у части зданий невидимые
        // коллайдеры выше/шире моделей, и по одним рендерам их можно было
        // поставить друг на друга.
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
#endif

    // Совместимость с внешними скриптами
    public GameObject GetBuildingToBuild() => GetPrefab(currentType);

    public void SelectFarm() => BeginPlacement(BuildingType.Farm);
    public void SelectSawmill() => BeginPlacement(BuildingType.Sawmill);
    public void SelectQuarry() => BeginPlacement(BuildingType.Quarry);
    public void SelectWoodBarricade() => BeginPlacement(BuildingType.WoodBarricade);
    public void SelectReinforcedBarricade() => BeginPlacement(BuildingType.ReinforcedBarricade);
    public void SelectStoneBarricade() => BeginPlacement(BuildingType.StoneBarricade);
    public void SelectCrossbowTurret() => BeginPlacement(BuildingType.CrossbowTurret);

    public void Select(BuildingType type) => BeginPlacement(type);
}
