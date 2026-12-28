using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Круговое меню построек. Открывается по B на ПК и кнопкой «СТРОИТЬ» на
/// телефоне. НЕ ставит игру на паузу: бой продолжается, пока игрок выбирает
/// постройку. Выбранная постройка сразу передаётся в BuildManager.
/// </summary>
[DefaultExecutionOrder(-250)]
public class BuildRadialMenu : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindAnyObjectByType<BuildRadialMenu>() != null) return;

        GameObject holder = new GameObject("BuildRadialMenu");
        DontDestroyOnLoad(holder);
        holder.AddComponent<BuildRadialMenu>();
    }

    private const int CanvasSortingOrder = 400;
    private const float InnerRadius = 96f;
    private const float OuterRadius = 372f;
    private const float LabelRadius = 234f;
    private const float OpenDuration = 0.12f;

    private static readonly Color OverlayColor = new Color(0.02f, 0.03f, 0.05f, 0.42f);
    private static readonly Color CenterColor = new Color(0.06f, 0.075f, 0.105f, 0.94f);
    private static readonly Color AffordableSector = new Color(0.10f, 0.20f, 0.14f, 0.98f);
    private static readonly Color UnaffordableSector = new Color(0.22f, 0.11f, 0.12f, 0.98f);
    private static readonly Color SelectedSector = new Color(0.18f, 0.42f, 0.24f, 0.99f);
    private static readonly Color NameColor = new Color(0.95f, 0.97f, 1f, 1f);
    private static readonly Color AffordableCost = new Color(0.72f, 0.95f, 0.72f, 1f);
    private static readonly Color UnaffordableCost = new Color(1f, 0.55f, 0.5f, 1f);
    private static readonly Color NoteColor = new Color(1f, 0.85f, 0.45f, 1f);

    private static BuildRadialMenu instance;

    private Font uiFont;
    private Sprite circleSprite;

    private GameObject root;
    private RectTransform wheel;
    private CanvasGroup canvasGroup;
    private Text centerTitle;
    private Text centerResources;
    private Text closeLabel;
    private Text hintLabel;
    private Text mobileResourcesText;
    private Text mobileMessageText;

    private BuildRadialSector[] sectorGraphics;
    private Text[] sectorNames;
    private Text[] sectorCosts;
    private Text[] sectorMissing;
    private Text[] sectorZone;
    private Text[] sectorPhase;
    private Image[] mobileCardBackgrounds;
    private string mobileMessage = string.Empty;

    private BuildManager buildManager;
    private bool isOpen;
    private bool pendingOutsideClose;
    private float openTime;
    private int lastClosedFrame = -1;
    private int lastLanguageVersion = -1;
    private int lastSelected = int.MinValue;
    private int lastGold = int.MinValue;
    private int lastWood = int.MinValue;
    private int lastStone = int.MinValue;
    private int lastWoodCap = int.MinValue;
    private int lastStoneCap = int.MinValue;
    private int lastTier = int.MinValue;
    private int lastWaveLocked = -1;

    public static bool IsOpen => instance != null && instance.isOpen;

    /// <summary>Меню закрылось в этом кадре: ввод боя не должен сработать тем же кликом.</summary>
    public static bool ClosedThisFrame =>
        instance != null && instance.lastClosedFrame == Time.frameCount;

    public static void Show()
    {
        if (instance != null) instance.OpenInternal();
    }

    public static void Hide()
    {
        if (instance != null) instance.CloseInternal();
    }

    private void Awake()
    {
        if (instance != null)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        uiFont = UIFont.Get();
        Build();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        CloseImmediate();
    }

    private void OnDestroy()
    {
        CloseImmediate();
        if (instance == this) instance = null;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        CloseImmediate();
    }

    private void Update()
    {
        if (instance != this) return;

        if (WeaponSystem.IsAnyBranchChoicePending)
        {
            if (isOpen) CloseInternal();
            return;
        }

        if (isOpen)
        {
            AnimateOpen();
            RefreshSectors();

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                CloseInternal();
                return;
            }

            ResolveBuildManager();
            if (buildManager != null && Input.GetKeyDown(buildManager.BuildKey))
            {
                CloseInternal();
                return;
            }

            if (TrySelectHotkey()) return;

            // На телефоне меню закрывается тапом по фону (кнопка на Overlay),
            // а не по отпусканию касания: иначе меню тут же закрывалось бы
            // тем же тапом, которым игрок нажал экранную кнопку «СТРОИТЬ».
            if (!MobileBuild.IsMobile && Input.GetMouseButtonUp(0) && !IsPointerOverWheel())
            {
                pendingOutsideClose = true;
            }

            if (pendingOutsideClose)
            {
                pendingOutsideClose = false;
                // Закрываем только если клик был вне колеса.
                if (!IsPointerOverWheel()) CloseInternal();
            }

            return;
        }

        if (GameTime.IsPaused) return;

        ResolveBuildManager();
        if (buildManager == null) return;
        if (!Input.GetKeyDown(buildManager.BuildKey)) return;

        // Во время расстановки B отменяет её в BuildManager, меню не открывается.
        if (buildManager.IsPlacing) return;

        OpenInternal();
    }

    private void OpenInternal()
    {
        if (isOpen) return;
        if (GameTime.IsPaused) return;
        if (WeaponSystem.IsAnyBranchChoicePending) return;

        ResolveBuildManager();
        if (buildManager == null) return;

        if (buildManager.IsPlacing) buildManager.CancelPlacement();
        if (MobileBuild.IsMobile) MobileInput.Reset();

        if (root == null) Build();

        isOpen = true;
        pendingOutsideClose = false;
        lastLanguageVersion = -1;
        lastSelected = int.MinValue;
        lastGold = int.MinValue;
        lastWood = int.MinValue;
        lastStone = int.MinValue;
        lastWoodCap = int.MinValue;
        lastStoneCap = int.MinValue;
        lastTier = int.MinValue;
        lastWaveLocked = -1;
        mobileMessage = string.Empty;
        if (mobileMessageText != null) mobileMessageText.text = string.Empty;

        root.SetActive(true);
        if (canvasGroup != null) canvasGroup.alpha = 0f;
        if (wheel != null) wheel.localScale = Vector3.one * 0.92f;
        openTime = Time.unscaledTime;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        RefreshSectors(true);

        // Важно: пауза НЕ ставится — бой продолжается.
    }

    private void CloseInternal()
    {
        if (!isOpen) return;

        isOpen = false;
        pendingOutsideClose = false;
        lastClosedFrame = Time.frameCount;

        if (root != null) root.SetActive(false);
    }

    private void CloseImmediate()
    {
        if (root != null && root.activeSelf) root.SetActive(false);

        isOpen = false;
        pendingOutsideClose = false;
    }

    private void Choose(BuildManager.BuildingType type)
    {
        if (!isOpen) return;

        CloseInternal();

        if (buildManager != null) buildManager.SelectOrToggle(type);
    }

    private bool TrySelectHotkey()
    {
        int count = BuildManager.BuildingTypeCount;

        for (int i = 0; i < count; i++)
        {
            KeyCode alpha = (KeyCode)((int)KeyCode.Alpha1 + i);
            KeyCode keypad = (KeyCode)((int)KeyCode.Keypad1 + i);

            if (Input.GetKeyDown(alpha) || Input.GetKeyDown(keypad))
            {
                Choose((BuildManager.BuildingType)i);
                return true;
            }
        }

        return false;
    }

    private bool IsPointerOverWheel()
    {
        if (wheel == null) return false;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                wheel, Input.mousePosition, null, out Vector2 local)) return false;

        return local.magnitude <= OuterRadius + 8f;
    }

    private void ResolveBuildManager()
    {
        if (buildManager != null) return;

        buildManager = BuildManager.Instance;
        if (buildManager == null) buildManager = FindAnyObjectByType<BuildManager>();
    }

    private void AnimateOpen()
    {
        if (canvasGroup == null) return;

        float t = Mathf.Clamp01((Time.unscaledTime - openTime) / OpenDuration);

        if (t >= 1f)
        {
            canvasGroup.alpha = 1f;
            if (wheel != null) wheel.localScale = Vector3.one;
            return;
        }

        float eased = 1f - Mathf.Pow(1f - t, 3f);
        canvasGroup.alpha = eased;
        if (wheel != null) wheel.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, eased);
    }

    private void ChooseMobileCard(BuildManager.BuildingType type)
    {
        if (!isOpen) return;

        ResolveBuildManager();
        if (buildManager == null) return;

        if (!buildManager.CanPlaceDuringCurrentPhase(type))
        {
            // Фаза волны: показываем сообщение прямо в меню и не закрываем его.
            ShowMobileMessage(Localization.T(buildManager.WavePlacementDeniedMessage));
            buildManager.NotifyWavePlacementDenied();
            return;
        }

        Choose(type);
    }

    private void ShowMobileMessage(string message)
    {
        mobileMessage = message ?? string.Empty;
        if (mobileMessageText != null) mobileMessageText.text = mobileMessage;
    }

    private void RefreshSectors(bool force = false)
    {
        if (buildManager == null) return;

        if (MobileBuild.IsMobile)
        {
            RefreshMobileCards(force);
            return;
        }

        if (sectorNames == null) return;

        EconomyManager economy = EconomyManager.Instance;
        int gold = economy != null ? economy.Gold : 0;
        int wood = economy != null ? economy.Wood : 0;
        int stone = economy != null ? economy.Stone : 0;
        int woodCap = economy != null ? economy.WoodCap : 0;
        int stoneCap = economy != null ? economy.StoneCap : 0;
        int tier = economy != null ? economy.StorageTier : 0;

        bool languageChanged = lastLanguageVersion != Localization.Version;
        bool resourcesChanged = gold != lastGold || wood != lastWood || stone != lastStone ||
                                woodCap != lastWoodCap || stoneCap != lastStoneCap || tier != lastTier;
        bool selectionChanged = lastSelected != (int)buildManager.CurrentType;

        if (!force && !languageChanged && !resourcesChanged && !selectionChanged) return;

        lastLanguageVersion = Localization.Version;
        lastGold = gold;
        lastWood = wood;
        lastStone = stone;
        lastWoodCap = woodCap;
        lastStoneCap = stoneCap;
        lastTier = tier;
        lastSelected = (int)buildManager.CurrentType;

        int count = BuildManager.BuildingTypeCount;

        for (int i = 0; i < count; i++)
        {
            BuildManager.BuildingType type = (BuildManager.BuildingType)i;
            bool affordable = buildManager.CanAfford(type);
            bool selected = buildManager.CurrentType == type;

            sectorNames[i].text = buildManager.GetHotkeyText(type) + ". " +
                                  Localization.T(buildManager.GetDisplayName(type));

            string costText = Localization.T(buildManager.GetCostText(type));
            string missingText = buildManager.GetMissingResourcesText(type);
            string zoneText = buildManager.GetZoneRequirementText(type);

            string details = costText;
            if (!affordable && !string.IsNullOrEmpty(missingText))
            {
                details += "\n" + Localization.T("Не хватает: ") + Localization.T(missingText);
            }
            if (!string.IsNullOrEmpty(zoneText))
            {
                details += "\n" + Localization.T(zoneText);
            }

            sectorCosts[i].text = details;
            sectorCosts[i].color = affordable ? AffordableCost : UnaffordableCost;

            sectorGraphics[i].SetBaseColor(selected
                ? SelectedSector
                : affordable ? AffordableSector : UnaffordableSector);
        }

        if (centerTitle != null) centerTitle.text = Localization.T("ПОСТРОЙКИ");
        if (closeLabel != null) closeLabel.text = Localization.T("ЗАКРЫТЬ");
        if (hintLabel != null) hintLabel.text = Localization.T(GetHintText());

        if (centerResources != null)
        {
            string storageLine = economy == null
                ? ""
                : (economy.StorageAtMaxTier
                    ? Localization.T("Склад: макс. ур. ") + tier
                    : Localization.T("Склад ур. ") + tier + " • " + economy.GetStorageUpgradeCost() + Localization.T(" зол. (H)"));

            centerResources.text = Localization.T("Золото: ") + gold +
                                   "\n" + Localization.T("Дерево: ") + wood + "/" + woodCap +
                                   "\n" + Localization.T("Камень: ") + stone + "/" + stoneCap +
                                   "\n" + storageLine;
        }
    }

    private void RefreshMobileCards(bool force)
    {
        EconomyManager economy = EconomyManager.Instance;
        int gold = economy != null ? economy.Gold : 0;
        int wood = economy != null ? economy.Wood : 0;
        int stone = economy != null ? economy.Stone : 0;
        int woodCap = economy != null ? economy.WoodCap : 0;
        int stoneCap = economy != null ? economy.StoneCap : 0;
        int tier = economy != null ? economy.StorageTier : 0;
        int waveLocked = buildManager.IsWaveActiveNow ? 1 : 0;

        bool languageChanged = lastLanguageVersion != Localization.Version;
        bool resourcesChanged = gold != lastGold || wood != lastWood || stone != lastStone ||
                                woodCap != lastWoodCap || stoneCap != lastStoneCap || tier != lastTier ||
                                waveLocked != lastWaveLocked;
        bool selectionChanged = lastSelected != (int)buildManager.CurrentType;

        if (!force && !languageChanged && !resourcesChanged && !selectionChanged) return;

        if (waveLocked != lastWaveLocked && lastWaveLocked != -1)
        {
            ShowMobileMessage(string.Empty);
        }

        lastLanguageVersion = Localization.Version;
        lastGold = gold;
        lastWood = wood;
        lastStone = stone;
        lastWoodCap = woodCap;
        lastStoneCap = stoneCap;
        lastTier = tier;
        lastWaveLocked = waveLocked;
        lastSelected = (int)buildManager.CurrentType;

        int count = BuildManager.BuildingTypeCount;
        for (int i = 0; i < count; i++)
        {
            BuildManager.BuildingType type = (BuildManager.BuildingType)i;
            bool affordable = buildManager.CanAfford(type);
            bool selected = buildManager.CurrentType == type;
            bool lockedByPhase = !buildManager.CanPlaceDuringCurrentPhase(type);

            if (sectorNames[i] != null)
            {
                sectorNames[i].text = Localization.T(buildManager.GetDisplayName(type));
            }

            if (sectorCosts[i] != null)
            {
                string details = Localization.T(buildManager.GetCostText(type));
                string missingText = buildManager.GetMissingResourcesText(type);
                string zoneText = buildManager.GetZoneRequirementText(type);
                if (!affordable && !string.IsNullOrEmpty(missingText))
                    details += "\\n" + Localization.T("Не хватает: ") + Localization.T(missingText);
                if (!string.IsNullOrEmpty(zoneText))
                    details += "\\n" + Localization.T(zoneText);
                if (lockedByPhase)
                    details += "\\n" + Localization.T("Только между волнами");
                sectorCosts[i].text = details;
                sectorCosts[i].color = affordable && !lockedByPhase ? AffordableCost : UnaffordableCost;
            }

            if (sectorMissing != null && sectorMissing[i] != null)
            {
                string missingText = buildManager.GetMissingResourcesText(type);
                bool hasMissing = !affordable && !string.IsNullOrEmpty(missingText);
                sectorMissing[i].text = hasMissing
                    ? Localization.T("Не хватает: ") + Localization.T(missingText)
                    : string.Empty;
            }

            if (sectorZone != null && sectorZone[i] != null)
            {
                string zoneText = buildManager.GetZoneRequirementText(type);
                sectorZone[i].text = string.IsNullOrEmpty(zoneText) ? string.Empty : Localization.T(zoneText);
            }

            if (sectorPhase != null && sectorPhase[i] != null)
            {
                sectorPhase[i].text = lockedByPhase
                    ? Localization.T("Только между волнами")
                    : Localization.T("Можно строить");
                sectorPhase[i].color = lockedByPhase ? UnaffordableCost : AffordableCost;
            }

            Color stateColor = selected
                ? SelectedSector
                : lockedByPhase ? UnaffordableSector
                : affordable ? AffordableSector : UnaffordableSector;

            if (sectorGraphics != null && sectorGraphics[i] != null)
                sectorGraphics[i].SetBaseColor(stateColor);

            if (mobileCardBackgrounds != null && mobileCardBackgrounds[i] != null)
                mobileCardBackgrounds[i].color = stateColor;
        }

        string storageLine = economy == null
            ? ""
            : (economy.StorageAtMaxTier
                ? Localization.T("Склад ур. ") + tier
                : Localization.T("Склад ур. ") + tier + " • " + economy.GetStorageUpgradeCost() + Localization.T(" зол."));
        string resourceText = Localization.T("Золото: ") + gold +
                              "\\n" + Localization.T("Дерево: ") + wood + "/" + woodCap +
                              "\\n" + Localization.T("Камень: ") + stone + "/" + stoneCap;
        if (mobileResourcesText != null)
            mobileResourcesText.text = resourceText;
        if (centerResources != null)
            centerResources.text = resourceText + (string.IsNullOrEmpty(storageLine) ? "" : "\\n" + storageLine);

        if (hintLabel != null) hintLabel.text = Localization.T(GetHintText());
        if (mobileMessageText != null) mobileMessageText.text = mobileMessage;
    }

    private static string GetHintText()
    {
        return MobileBuild.IsMobile
            ? "Коснись постройки    •    Тап вне карточек — закрыть"
            : "ЛКМ — выбрать    •    1–6 — быстрый выбор    •    B / Esc / ПКМ — закрыть";
    }

    // ==========================================================
    // Построение интерфейса
    // ==========================================================

    private void Build()
    {
        EnsureEventSystem();

        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform rootRect = CreateRect("Root", canvasGo.transform);
        Stretch(rootRect);
        root = rootRect.gameObject;

        canvasGroup = root.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 1f;
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;

        RectTransform overlay = CreateRect("Overlay", root.transform);
        Stretch(overlay);
        Image overlayImage = overlay.gameObject.AddComponent<Image>();
        overlayImage.color = OverlayColor;
        overlayImage.raycastTarget = true;

        if (MobileBuild.IsMobile)
        {
            Button overlayButton = overlay.gameObject.AddComponent<Button>();
            overlayButton.targetGraphic = overlayImage;
            overlayButton.transition = Selectable.Transition.None;
            overlayButton.onClick.AddListener(CloseInternal);

            BuildMobileWheel();
        }
        else
        {
            BuildDesktopWheel();
        }

        BuildHint();

        root.SetActive(false);
    }

    private void BuildDesktopWheel()
    {
        RectTransform wheelRect = CreateRect("Wheel", root.transform);
        Place(wheelRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(800f, 800f), Vector2.zero);
        wheel = wheelRect;

        int count = BuildManager.BuildingTypeCount;
        sectorGraphics = new BuildRadialSector[count];
        sectorNames = new Text[count];
        sectorCosts = new Text[count];

        float step = 360f / count;
        const float gap = 1.8f;

        for (int i = 0; i < count; i++)
        {
            float centerAngle = 90f - i * step;
            float start = centerAngle + step * 0.5f - gap * 0.5f;
            float end = centerAngle - step * 0.5f + gap * 0.5f;

            RectTransform sectorRect = CreateRect("Sector" + i, wheel);
            Place(sectorRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(800f, 800f), Vector2.zero);

            if (sectorRect.gameObject.GetComponent<CanvasRenderer>() == null)
                sectorRect.gameObject.AddComponent<CanvasRenderer>();

            BuildRadialSector graphic = sectorRect.gameObject.AddComponent<BuildRadialSector>();
            graphic.innerRadius = InnerRadius;
            graphic.outerRadius = OuterRadius;
            graphic.startAngle = start;
            graphic.endAngle = end;
            graphic.raycastTarget = true;
            graphic.SetBaseColor(AffordableSector);
            sectorGraphics[i] = graphic;

            Button button = sectorRect.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            button.transition = Selectable.Transition.None;

            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            int index = i;
            button.onClick.AddListener(() => Choose((BuildManager.BuildingType)index));

            float radians = centerAngle * Mathf.Deg2Rad;
            Vector2 labelPosition = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * LabelRadius;

            RectTransform label = CreateRect("Label" + i, wheel);
            Place(label, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(230f, 150f), labelPosition);

            Text name = CreateText(label, "Name", "", 20, NameColor, TextAnchor.MiddleCenter);
            name.fontStyle = FontStyle.Bold;
            Place(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(230f, 56f), new Vector2(0f, 38f));
            sectorNames[i] = name;

            Text cost = CreateText(label, "Cost", "", 14, AffordableCost, TextAnchor.UpperCenter);
            Place(cost.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(230f, 90f), new Vector2(0f, -34f));
            sectorCosts[i] = cost;
        }

        BuildCenter();
    }


    /// <summary>
    /// Компактное радиальное меню для телефона: шесть крупных секторов,
    /// ресурсы в центре, выбор одним касанием.
    /// </summary>
    private void BuildMobileWheel()
    {
        RectTransform wheelRect = CreateRect("MobileWheel", root.transform);
        Place(wheelRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(800f, 800f), new Vector2(0f, 8f));
        wheel = wheelRect;

        int count = BuildManager.BuildingTypeCount;
        sectorGraphics = new BuildRadialSector[count];
        sectorNames = new Text[count];
        sectorCosts = new Text[count];

        float step = 360f / count;
        const float gap = 2.8f;

        for (int i = 0; i < count; i++)
        {
            float centerAngle = 90f - i * step;
            float start = centerAngle + step * 0.5f - gap * 0.5f;
            float end = centerAngle - step * 0.5f + gap * 0.5f;

            RectTransform sectorRect = CreateRect("MobileSector" + i, wheel);
            Place(sectorRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(800f, 800f), Vector2.zero);

            BuildRadialSector graphic = sectorRect.gameObject.AddComponent<BuildRadialSector>();
            graphic.innerRadius = 112f;
            graphic.outerRadius = 372f;
            graphic.startAngle = start;
            graphic.endAngle = end;
            graphic.raycastTarget = true;
            graphic.SetBaseColor(AffordableSector);
            sectorGraphics[i] = graphic;

            Button button = sectorRect.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            button.transition = Selectable.Transition.None;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            BuildManager.BuildingType type = (BuildManager.BuildingType)i;
            button.onClick.AddListener(() => ChooseMobileCard(type));

            float radians = centerAngle * Mathf.Deg2Rad;
            Vector2 labelPosition = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * 250f;

            RectTransform label = CreateRect("MobileLabel" + i, wheel);
            Place(label, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(224f, 132f), labelPosition);

            Text name = CreateText(label, "Name", "", 22, NameColor, TextAnchor.MiddleCenter);
            name.fontStyle = FontStyle.Bold;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 15;
            name.resizeTextMaxSize = 24;
            Place(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(224f, 54f), new Vector2(0f, 30f));
            sectorNames[i] = name;

            Text cost = CreateText(label, "Cost", "", 16, AffordableCost, TextAnchor.MiddleCenter);
            cost.resizeTextForBestFit = true;
            cost.resizeTextMinSize = 12;
            cost.resizeTextMaxSize = 18;
            Place(cost.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(224f, 70f), new Vector2(0f, -24f));
            sectorCosts[i] = cost;
        }

        BuildCenter();
        if (centerTitle != null) centerTitle.fontSize = 19;
        if (centerResources != null) centerResources.fontSize = 14;
        if (closeLabel != null) closeLabel.fontSize = 16;

        mobileMessageText = CreateText(root.transform, "MobileMessage", "", 22,
            new Color(1f, 0.82f, 0.35f, 1f), TextAnchor.MiddleCenter);
        mobileMessageText.fontStyle = FontStyle.Bold;
        mobileMessageText.horizontalOverflow = HorizontalWrapMode.Overflow;
        mobileMessageText.raycastTarget = false;
        Place(mobileMessageText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(1500f, 42f), new Vector2(0f, 68f));
    }

    private void BuildMobileGrid()
    {
        int count = BuildManager.BuildingTypeCount;
        sectorNames = new Text[count];
        sectorCosts = new Text[count];
        sectorMissing = new Text[count];
        sectorZone = new Text[count];
        sectorPhase = new Text[count];
        mobileCardBackgrounds = new Image[count];

        Text title = CreateText(root.transform, "MobileTitle", "ПОСТРОЙКИ", 40, Color.white, TextAnchor.MiddleLeft);
        title.fontStyle = FontStyle.Bold;
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(700f, 52f), new Vector2(28f, -14f));

        mobileResourcesText = CreateText(root.transform, "MobileResources", "", 28,
            new Color(0.9f, 0.95f, 1f, 0.95f), TextAnchor.MiddleLeft);
        mobileResourcesText.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(mobileResourcesText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(1800f, 42f), new Vector2(28f, -66f));

        RectTransform closeRect = CreateRect("MobileCloseButton", root.transform);
        Place(closeRect, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(80f, 80f), new Vector2(-24f, -14f));
        Image closeImage = closeRect.gameObject.AddComponent<Image>();
        closeImage.color = new Color(0.68f, 0.22f, 0.19f, 0.95f);
        closeImage.raycastTarget = true;
        Button mobileClose = closeRect.gameObject.AddComponent<Button>();
        mobileClose.targetGraphic = closeImage;
        mobileClose.transition = Selectable.Transition.None;
        mobileClose.onClick.AddListener(CloseInternal);
        Text closeText = CreateText(closeRect, "Label", "×", 46, Color.white, TextAnchor.MiddleCenter);
        closeText.fontStyle = FontStyle.Bold;
        Stretch(closeText.rectTransform);

        // 2 ряда по 3 карточки: в альбомной ориентации это крупные
        // читаемые кнопки между заголовком и подсказкой.
        const float cardWidth = 550f;
        const float cardHeight = 232f;
        const float gapX = 24f;
        const float gapY = 24f;

        for (int i = 0; i < count; i++)
        {
            int col = i % 3;
            int row = i / 3;
            float x = (col - 1) * (cardWidth + gapX);
            float y = (row == 0 ? 1f : -1f) * (cardHeight + gapY) * 0.5f;

            RectTransform card = CreateRect("Card" + i, root.transform);
            Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(cardWidth, cardHeight), new Vector2(x, y));

            Image background = card.gameObject.AddComponent<Image>();
            background.color = AffordableSector;
            background.raycastTarget = true;
            mobileCardBackgrounds[i] = background;

            Button button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.9f, 0.95f, 0.9f, 1f);
            colors.pressedColor = new Color(0.78f, 0.82f, 0.78f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 1f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.06f;
            button.colors = colors;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            BuildManager.BuildingType type = (BuildManager.BuildingType)i;
            button.onClick.AddListener(() => ChooseMobileCard(type));

            Text name = CreateText(card, "Name", "", 31, NameColor, TextAnchor.MiddleLeft);
            name.fontStyle = FontStyle.Bold;
            Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(cardWidth - 32f, 42f), new Vector2(16f, -10f));
            sectorNames[i] = name;

            Text cost = CreateText(card, "Cost", "", 26, AffordableCost, TextAnchor.MiddleLeft);
            cost.fontStyle = FontStyle.Bold;
            Place(cost.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(cardWidth - 32f, 34f), new Vector2(16f, -54f));
            sectorCosts[i] = cost;

            Text missing = CreateText(card, "Missing", "", 22, UnaffordableCost, TextAnchor.MiddleLeft);
            Place(missing.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(cardWidth - 32f, 30f), new Vector2(16f, -89f));
            sectorMissing[i] = missing;

            Text zone = CreateText(card, "Zone", "", 22, NoteColor, TextAnchor.MiddleLeft);
            Place(zone.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(cardWidth - 32f, 30f), new Vector2(16f, -121f));
            sectorZone[i] = zone;

            Text phase = CreateText(card, "Phase", "", 24, AffordableCost, TextAnchor.MiddleLeft);
            phase.fontStyle = FontStyle.Bold;
            Place(phase.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(cardWidth - 32f, 36f), new Vector2(16f, -170f));
            sectorPhase[i] = phase;
        }

        mobileMessageText = CreateText(root.transform, "MobileMessage", "", 28,
            new Color(1f, 0.82f, 0.35f, 1f), TextAnchor.MiddleCenter);
        mobileMessageText.fontStyle = FontStyle.Bold;
        mobileMessageText.horizontalOverflow = HorizontalWrapMode.Overflow;
        Outline messageOutline = mobileMessageText.gameObject.AddComponent<Outline>();
        messageOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        messageOutline.effectDistance = new Vector2(2f, -2f);
        Place(mobileMessageText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(1600f, 44f), new Vector2(0f, 70f));
    }

    private void BuildCenter()
    {
        RectTransform centerRect = CreateRect("Center", wheel);
        Place(centerRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(184f, 184f), Vector2.zero);

        Image image = centerRect.gameObject.AddComponent<Image>();
        image.sprite = GetCircleSprite();
        image.color = CenterColor;
        image.raycastTarget = true;
        image.alphaHitTestMinimumThreshold = 0.2f;

        Button button = centerRect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        button.onClick.AddListener(CloseInternal);

        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;

        centerTitle = CreateText(centerRect, "Title", Localization.T("ПОСТРОЙКИ"),
            16, new Color(1f, 1f, 1f, 0.7f), TextAnchor.MiddleCenter);
        centerTitle.fontStyle = FontStyle.Bold;
        centerTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(centerTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(170f, 24f), new Vector2(0f, 66f));

        centerResources = CreateText(centerRect, "Resources", "",
            12, new Color(0.9f, 0.95f, 1f, 0.92f), TextAnchor.MiddleCenter);
        centerResources.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(centerResources.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(176f, 74f), new Vector2(0f, 8f));

        closeLabel = CreateText(centerRect, "Close", Localization.T("ЗАКРЫТЬ"),
            19, Color.white, TextAnchor.MiddleCenter);
        closeLabel.fontStyle = FontStyle.Bold;
        closeLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(closeLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(160f, 32f), new Vector2(0f, -56f));
    }

    private void BuildHint()
    {
        bool mobile = MobileBuild.IsMobile;
        hintLabel = CreateText(root.transform, "Hint", Localization.T(GetHintText()),
            mobile ? 28 : 21,
            new Color(1f, 1f, 1f, mobile ? 0.85f : 0.82f), TextAnchor.MiddleCenter);
        hintLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(hintLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(mobile ? 1700f : 1500f, mobile ? 46f : 44f),
            new Vector2(0f, mobile ? 16f : 48f));

        Outline outline = hintLabel.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
    }

    private Text CreateText(Transform parent, string name, string value, int size,
        Color color, TextAnchor alignment)
    {
        RectTransform rect = CreateRect(name, parent);

        Text text = rect.gameObject.AddComponent<Text>();
        text.font = uiFont;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.text = value;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        return text;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot,
        Vector2 size, Vector2 position)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private Sprite GetCircleSprite()
    {
        if (circleSprite != null) return circleSprite;

        const int size = 128;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "BuildRadialCircle";
        texture.wrapMode = TextureWrapMode.Clamp;

        float center = size * 0.5f;
        Color clear = new Color(1f, 1f, 1f, 0f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - center;
                float dy = y + 0.5f - center;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(center - distance);
                texture.SetPixel(x, y, alpha <= 0f ? clear : new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        circleSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f), 100f);
        circleSprite.name = "BuildRadialCircleSprite";
        return circleSprite;
    }

    private static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;

        GameObject eventSystem = new GameObject("EventSystem",
            typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(eventSystem);
    }

#if UNITY_EDITOR
    public int SectorCountForTests => sectorNames != null ? sectorNames.Length : 0;
    public string GetSectorTextForTests(int index)
    {
        if (sectorNames == null || sectorCosts == null || index < 0 || index >= sectorNames.Length) return string.Empty;
        return sectorNames[index].text + " | " + sectorCosts[index].text;
    }

    public string CenterResourcesTextForTests => centerResources != null ? centerResources.text : string.Empty;
#endif
}
