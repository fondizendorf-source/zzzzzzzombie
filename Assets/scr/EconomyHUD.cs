using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Интерфейс экономики и строительства: золото, дерево и камень с лимитами
/// склада и скоростью добычи, кнопка улучшения склада, кнопка меню построек
/// (ПК), панель выбранной постройки (состояние, ремонт, улучшение, нехватка
/// ресурсов), подсказки управления и всплывающие сообщения. Без подсказок о связках.
/// </summary>
public class EconomyHUD : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        if (Object.FindFirstObjectByType<EconomyHUD>() != null) return;

        GameObject holder = new GameObject("EconomyHUD");
        holder.AddComponent<EconomyHUD>();
    }

    private static EconomyHUD instance;

    private Font uiFont;

    private Text goldText;
    private Text woodText;
    private Text stoneText;

    private Button storageButton;
    private Text storageButtonLabel;

    private Button buildButton;
    private Text buildButtonLabel;

    private Text toastText;
    private float toastHideTime;

    private Text hintText;
    private bool lastPlacing;
    private int lastWaveLockedState = -1;

    private BuildManager buildManager;
    private bool subscribed;

    // Панель выбранной постройки
    private GameObject selectedPanel;
    private Text selectedNameText;
    private Text selectedHpText;
    private Button repairButton;
    private Text repairButtonLabel;
    private Button upgradeButton;
    private Text upgradeButtonLabel;
    private Button selectedCloseButton;
    private Text selectedMissingText;

    private int lastGold = int.MinValue;
    private int lastWood = int.MinValue;
    private int lastStone = int.MinValue;
    private int lastWoodCap = int.MinValue;
    private int lastStoneCap = int.MinValue;
    private int lastTier = int.MinValue;
    private string lastWoodRate = string.Empty;
    private string lastStoneRate = string.Empty;
    private string lastStorageLabel = string.Empty;
    private int lastLanguageVersion = -1;

    // Кэш панели выбранной постройки, чтобы не собирать строки каждый кадр.
    private BuildingHealth cachedSelected;
    private int cachedLevel = int.MinValue;
    private int cachedHp = int.MinValue;
    private int cachedMaxHp = int.MinValue;
    private int cachedRepairCost = int.MinValue;
    private int cachedUpgradeCost = int.MinValue;
    private int cachedGold = int.MinValue;
    private bool cachedNeedsRepair;
    private bool cachedAtMaxLevel;
    private bool cachedPhaseLocked;

    private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.78f);
    private static readonly Color SelectedPanelColor = new Color(0.05f, 0.06f, 0.08f, 0.84f);
    private static readonly Color ButtonColor = new Color(0.16f, 0.22f, 0.32f, 0.95f);
    private static readonly Color ButtonDisabled = new Color(0.12f, 0.13f, 0.16f, 0.9f);
    private static readonly Color MissingColor = new Color(1f, 0.6f, 0.45f, 1f);

    private void Awake()
    {
        if (instance != null)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        uiFont = LoadFont();
        Build();
    }

    private void Update()
    {
        ResolveBuildManager();

        // Язык из SDK приходит асинхронно: пересобираем подписи при смене.
        if (lastLanguageVersion != Localization.Version)
        {
            lastLanguageVersion = Localization.Version;
            InvalidateCache();
            RefreshHint(true);
        }

        RefreshResources();
        RefreshStorageButton();
        RefreshHint(false);
        RefreshSelectedPanel();
        UpdateToast();
    }

    private void ResolveBuildManager()
    {
        BuildManager current = BuildManager.Instance;
        if (current == null) current = Object.FindFirstObjectByType<BuildManager>();
        if (current == buildManager) return;

        if (buildManager != null && subscribed)
        {
            buildManager.StatusMessage -= ShowToast;
            buildManager.BuildFailed -= ShowToast;
        }

        buildManager = current;
        subscribed = false;
        lastPlacing = false;

        if (buildManager != null)
        {
            buildManager.StatusMessage += ShowToast;
            buildManager.BuildFailed += ShowToast;
            subscribed = true;
        }
    }

    private void OnDestroy()
    {
        if (buildManager != null && subscribed)
        {
            buildManager.StatusMessage -= ShowToast;
            buildManager.BuildFailed -= ShowToast;
        }

        if (instance == this) instance = null;
    }

    private void InvalidateCache()
    {
        lastGold = lastWood = lastStone = int.MinValue;
        lastWoodCap = lastStoneCap = lastTier = int.MinValue;
        lastWoodRate = lastStoneRate = lastStorageLabel = string.Empty;
        cachedSelected = null;
        cachedLevel = cachedHp = cachedMaxHp = int.MinValue;
        cachedRepairCost = cachedUpgradeCost = cachedGold = int.MinValue;
        cachedPhaseLocked = false;
        lastWaveLockedState = -1;
        lastPlacing = buildManager != null && !buildManager.IsPlacing;
    }

    private static bool IsIntermissionPhase()
    {
        WaveManager wm = WaveManager.Instance;
        return wm == null || wm.CurrentPhase == WaveManager.Phase.Intermission || wm.CurrentPhase == WaveManager.Phase.Stopped;
    }

    // ---------- обновление данных ----------

    private static string FormatRate(float rate)
    {
        return Mathf.Max(0f, rate).ToString("0.0", CultureInfo.InvariantCulture);
    }

    private void RefreshResources()
    {
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null)
        {
            if (goldText != null && lastGold != -1)
            {
                lastGold = -1;
                goldText.text = Localization.T("Золото: ") + "0";
                woodText.text = Localization.T("Дерево: ") + "0/0";
                stoneText.text = Localization.T("Камень: ") + "0/0";
            }
            return;
        }

        if (economy.Gold != lastGold)
        {
            lastGold = economy.Gold;
            goldText.text = Localization.T("Золото: ") + economy.Gold;
        }

        string woodRate = FormatRate(economy.WoodPerSecond);
        if (economy.Wood != lastWood || economy.WoodCap != lastWoodCap || woodRate != lastWoodRate)
        {
            lastWood = economy.Wood;
            lastWoodCap = economy.WoodCap;
            lastWoodRate = woodRate;
            woodText.text = Localization.T("Дерево: " + economy.Wood + "/" + economy.WoodCap +
                                          " (+" + woodRate + "/с)");
        }

        string stoneRate = FormatRate(economy.StonePerSecond);
        if (economy.Stone != lastStone || economy.StoneCap != lastStoneCap || stoneRate != lastStoneRate)
        {
            lastStone = economy.Stone;
            lastStoneCap = economy.StoneCap;
            lastStoneRate = stoneRate;
            stoneText.text = Localization.T("Камень: " + economy.Stone + "/" + economy.StoneCap +
                                            " (+" + stoneRate + "/с)");
        }
    }

    private void RefreshStorageButton()
    {
        if (storageButton == null) return;

        EconomyManager economy = EconomyManager.Instance;
        if (economy == null)
        {
            if (storageButton.gameObject.activeSelf) storageButton.gameObject.SetActive(false);
            return;
        }

        if (!storageButton.gameObject.activeSelf) storageButton.gameObject.SetActive(true);

        int tier = economy.StorageTier;
        int gold = economy.Gold;
        bool atMax = economy.StorageAtMaxTier;
        bool phaseLocked = !IsIntermissionPhase();
        int cost = economy.GetStorageUpgradeCost();

        string label;
        if (atMax)
        {
            label = Localization.T("Склад: макс. ур. " + tier);
        }
        else if (phaseLocked)
        {
            label = Localization.T("Склад ур. " + tier + " • только между волнами");
        }
        else
        {
            label = Localization.T(MobileBuild.IsMobile
                ? "Склад ур. " + tier + " • " + cost + " зол."
                : "Склад ур. " + tier + " • " + cost + " зол. (H)");
        }

        if (label != lastStorageLabel)
        {
            lastStorageLabel = label;
            if (storageButtonLabel != null) storageButtonLabel.text = label;
        }

        bool canUpgrade = !atMax && !phaseLocked && gold >= cost;
        if (storageButton.interactable != canUpgrade) storageButton.interactable = canUpgrade;

        Image image = storageButton.targetGraphic as Image;
        if (image != null) image.color = canUpgrade ? ButtonColor : ButtonDisabled;
    }

    private void RefreshSelectedPanel()
    {
        if (selectedPanel == null) return;

        BuildingHealth selected = buildManager != null ? buildManager.SelectedBuilding : null;
        if (selected != null && selected.IsDestroyed) selected = null;

        bool visible = selected != null;
        if (selectedPanel.activeSelf != visible)
        {
            selectedPanel.SetActive(visible);
        }

        if (!visible)
        {
            cachedSelected = null;
            return;
        }

        EconomyManager economy = EconomyManager.Instance;
        int gold = economy != null ? economy.Gold : 0;
        int level = selected.Level;
        int maxLevel = selected.MaxLevel;
        int hp = Mathf.CeilToInt(selected.CurrentHealth);
        int maxHp = Mathf.CeilToInt(selected.MaxHealth);
        int repairCost = selected.NeedsRepair ? selected.GetRepairCost() : 0;
        int upgradeCost = level < maxLevel ? selected.GetUpgradeCost() : 0;
        bool needsRepair = repairCost > 0;
        bool atMaxLevel = level >= maxLevel;
        bool phaseLocked = !IsIntermissionPhase();

        bool changed = cachedSelected != selected || cachedLevel != level ||
                       cachedHp != hp || cachedMaxHp != maxHp ||
                       cachedRepairCost != repairCost || cachedUpgradeCost != upgradeCost ||
                       cachedGold != gold || cachedNeedsRepair != needsRepair ||
                       cachedAtMaxLevel != atMaxLevel || cachedPhaseLocked != phaseLocked;

        if (!changed) return;

        cachedSelected = selected;
        cachedLevel = level;
        cachedHp = hp;
        cachedMaxHp = maxHp;
        cachedRepairCost = repairCost;
        cachedUpgradeCost = upgradeCost;
        cachedGold = gold;
        cachedNeedsRepair = needsRepair;
        cachedAtMaxLevel = atMaxLevel;
        cachedPhaseLocked = phaseLocked;

        selectedNameText.text = Localization.T(selected.DisplayName) +
                                Localization.T(" • ур. " + level + "/" + maxLevel);
        selectedHpText.text = Localization.T("Прочность: " + hp + " / " + maxHp);

        // Ремонт
        if (!needsRepair)
        {
            repairButtonLabel.text = Localization.T("Ремонт не нужен");
            repairButton.interactable = false;
        }
        else if (phaseLocked)
        {
            repairButtonLabel.text = Localization.T(MobileBuild.IsMobile
                ? "Ремонт: после волны"
                : "Ремонт: только между волнами");
            repairButton.interactable = false;
        }
        else
        {
            repairButtonLabel.text = Localization.T(MobileBuild.IsMobile
                ? "Ремонт: " + repairCost + " зол."
                : "Ремонт: " + repairCost + " зол. (R)");
            repairButton.interactable = gold >= repairCost;
        }
        SetButtonTint(repairButton, repairButton.interactable);

        // Улучшение
        if (atMaxLevel)
        {
            upgradeButtonLabel.text = Localization.T("Макс. уровень");
            upgradeButton.interactable = false;
        }
        else if (phaseLocked)
        {
            upgradeButtonLabel.text = Localization.T(MobileBuild.IsMobile
                ? "Улучшение: после волны"
                : "Улучшение: только между волнами");
            upgradeButton.interactable = false;
        }
        else
        {
            upgradeButtonLabel.text = Localization.T(MobileBuild.IsMobile
                ? "Улучшить: " + upgradeCost + " зол."
                : "Улучшить: " + upgradeCost + " зол. (U)");
            upgradeButton.interactable = gold >= upgradeCost;
        }
        SetButtonTint(upgradeButton, upgradeButton.interactable);

        // Чего не хватает (во время волны ремонт и улучшение заблокированы фазой)
        string missing = string.Empty;
        if (!phaseLocked)
        {
            if (needsRepair && gold < repairCost)
            {
                missing = Localization.T("Ремонт: не хватает " + (repairCost - gold) + " зол.");
            }
            if (!atMaxLevel && gold < upgradeCost)
            {
                string upgradeMissing = Localization.T("Улучшение: не хватает " + (upgradeCost - gold) + " зол.");
                missing = string.IsNullOrEmpty(missing) ? upgradeMissing : missing + "\n" + upgradeMissing;
            }
        }

        selectedMissingText.text = missing;
        if (selectedMissingText.gameObject.activeSelf != !string.IsNullOrEmpty(missing))
        {
            selectedMissingText.gameObject.SetActive(!string.IsNullOrEmpty(missing));
        }
    }

    private static void SetButtonTint(Button button, bool enabled)
    {
        if (button == null) return;
        Image image = button.targetGraphic as Image;
        if (image != null) image.color = enabled ? ButtonColor : ButtonDisabled;
    }

    private void RefreshHint(bool force)
    {
        if (hintText == null || buildManager == null) return;

        bool placing = buildManager.IsPlacing;
        int waveLockedState = IsIntermissionPhase() ? 0 : 1;
        if (!force && placing == lastPlacing && waveLockedState == lastWaveLockedState) return;
        lastPlacing = placing;
        lastWaveLockedState = waveLockedState;
        if (MobileBuild.IsMobile) hintText.fontSize = MobileHintFontSize();

        if (placing)
        {
            hintText.text = Localization.T(MobileBuild.IsMobile
                ? "Кнопки — повернуть    •    «ОТМЕНА» — убрать"
                : "ЛКМ — поставить    •    Q / E — повернуть    •    ПКМ / Esc — отмена");
        }
        else if (waveLockedState == 1)
        {
            hintText.text = Localization.T(MobileBuild.IsMobile
                ? "Волна: можно строить только лесопилки и каменоломни"
                : "Волна: можно строить только лесопилки и каменоломни    •    Ремонт и улучшения — после волны");
        }
        else
        {
            hintText.text = Localization.T(MobileBuild.IsMobile
                ? "Джойстик — движение    •    Свайп — камера    •    «СТРОИТЬ» — постройки"
                : "B — меню построек    •    1–6 — выбор    •    ПКМ — выбрать постройку    •    G — метка");
        }
    }

    private static int MobileHintFontSize()
    {
        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1.78f;
        return aspect < 1.62f ? 22 : 26;
    }

    private void ShowToast(string message)
    {
        if (toastText == null || string.IsNullOrEmpty(message)) return;

        toastText.text = Localization.T(message);
        toastText.color = new Color(1f, 0.85f, 0.3f, 1f);
        toastHideTime = Time.unscaledTime + 1.8f;
    }

    private void UpdateToast()
    {
        if (toastText == null) return;

        float now = Time.unscaledTime;
        if (now < toastHideTime) return;

        Color c = toastText.color;
        if (c.a <= 0.01f) return;

        c.a = Mathf.Max(0f, c.a - Time.unscaledDeltaTime * 1.5f);
        toastText.color = c;
    }

    // ---------- действия кнопок ----------

    private void OnBuildClicked()
    {
        BuildRadialMenu.Show();
    }

    private void OnStorageClicked()
    {
        if (buildManager != null) buildManager.TryUpgradeStorage();
    }

    private void OnRepairClicked()
    {
        if (buildManager != null) buildManager.TryRepairSelected();
    }

    private void OnUpgradeClicked()
    {
        if (buildManager != null) buildManager.TryUpgradeSelected();
    }

    private void OnCloseSelectedClicked()
    {
        if (buildManager == null) buildManager = BuildManager.Instance;
        if (buildManager == null) buildManager = Object.FindFirstObjectByType<BuildManager>();
        if (buildManager != null) buildManager.DeselectBuilding();
    }

    // ---------- построение UI ----------

    private void Build()
    {
        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildResourcePanel(canvasGo.transform);
        BuildSelectedPanel(canvasGo.transform);
        BuildHint(canvasGo.transform);
        BuildToast(canvasGo.transform);
    }

    private void BuildResourcePanel(Transform parent)
    {
        bool mobile = MobileBuild.IsMobile;

        RectTransform panel = CreateRect("ResourcePanel", parent);
        panel.anchorMin = new Vector2(0f, 1f);
        panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.sizeDelta = mobile ? new Vector2(560f, 236f) : new Vector2(430f, 196f);
        panel.anchoredPosition = new Vector2(20f, -20f);

        panel.gameObject.AddComponent<Image>().color = PanelColor;

        goldText = CreateResourceRow(panel, 0, new Color(1f, 0.84f, 0.3f));
        woodText = CreateResourceRow(panel, 1, new Color(0.78f, 0.6f, 0.35f));
        stoneText = CreateResourceRow(panel, 2, new Color(0.78f, 0.82f, 0.9f));

        storageButton = CreatePanelButton(panel, "StorageButton", new Vector2(0f, 1f), new Vector2(0f, 1f),
            mobile ? new Vector2(16f, -138f) : new Vector2(16f, -140f),
            mobile ? new Vector2(528f, 84f) : new Vector2(398f, 42f),
            mobile ? 27 : 20, OnStorageClicked, out storageButtonLabel);

        // Кнопка меню построек для ПК (на телефоне есть экранная кнопка «СТРОИТЬ»).
        if (!mobile)
        {
            buildButton = CreatePanelButton(parent, "BuildButton", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -226f), new Vector2(300f, 52f), 24, OnBuildClicked, out buildButtonLabel);
            buildButtonLabel.text = Localization.T("ПОСТРОЙКИ (B)");
        }
    }

    private Text CreateResourceRow(RectTransform panel, int index, Color color)
    {
        bool mobile = MobileBuild.IsMobile;

        RectTransform row = CreateRect("Row" + index, panel);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.offsetMin = new Vector2(0f, 0f);
        row.offsetMax = new Vector2(0f, 0f);
        row.sizeDelta = new Vector2(-28f, mobile ? 40f : 36f);
        row.anchoredPosition = new Vector2(0f, (mobile ? -8f : -12f) - index * 41f);

        Text text = row.gameObject.AddComponent<Text>();
        text.font = uiFont;
        text.fontSize = mobile ? 29 : 25;
        text.color = color;
        text.alignment = TextAnchor.MiddleLeft;
        text.fontStyle = FontStyle.Bold;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.text = "0";
        return text;
    }

    private Button CreatePanelButton(Transform parent, string name, Vector2 anchor, Vector2 pivot,
        Vector2 position, Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick, out Text label)
    {
        RectTransform rect = CreateRect(name, parent);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Image image = rect.gameObject.AddComponent<Image>();
        image.color = ButtonColor;
        image.raycastTarget = true;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(onClick);

        label = CreateChildText(rect, fontSize, Color.white);
        return button;
    }

    private Text CreateChildText(RectTransform parent, int fontSize, Color color)
    {
        RectTransform rect = CreateRect("Label", parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(8f, 4f);
        rect.offsetMax = new Vector2(-8f, -4f);

        Text text = rect.gameObject.AddComponent<Text>();
        text.font = uiFont;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.fontStyle = FontStyle.Bold;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = string.Empty;
        return text;
    }

    private void BuildSelectedPanel(Transform parent)
    {
        bool mobile = MobileBuild.IsMobile;

        RectTransform panel = CreateRect("SelectedBuildingPanel", parent);
        if (mobile)
        {
            // На телефоне панель выбранной постройки — сверху по центру,
            // под подсказкой, с крупными кнопками в один ряд.
            panel.anchorMin = new Vector2(0.5f, 1f);
            panel.anchorMax = new Vector2(0.5f, 1f);
            panel.pivot = new Vector2(0.5f, 1f);
            panel.sizeDelta = new Vector2(860f, 270f);
            panel.anchoredPosition = new Vector2(0f, -164f);
        }
        else
        {
            panel.anchorMin = new Vector2(1f, 1f);
            panel.anchorMax = new Vector2(1f, 1f);
            panel.pivot = new Vector2(1f, 1f);
            panel.sizeDelta = new Vector2(460f, 252f);
            panel.anchoredPosition = new Vector2(-20f, -20f);
        }
        panel.gameObject.AddComponent<Image>().color = SelectedPanelColor;
        selectedPanel = panel.gameObject;

        if (mobile)
        {
            selectedNameText = CreatePanelText(panel, "Name", 34, FontStyle.Bold, Color.white,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -12f), new Vector2(736f, 44f));
            selectedHpText = CreatePanelText(panel, "Hp", 26, FontStyle.Normal, new Color(0.85f, 0.92f, 0.82f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -58f), new Vector2(812f, 34f));

            repairButton = CreatePanelButton(panel, "RepairButton", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-205f, -102f), new Vector2(402f, 80f), 28, OnRepairClicked, out repairButtonLabel);
            upgradeButton = CreatePanelButton(panel, "UpgradeButton", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(205f, -102f), new Vector2(402f, 80f), 28, OnUpgradeClicked, out upgradeButtonLabel);

            selectedMissingText = CreatePanelText(panel, "Missing", 24, FontStyle.Normal, MissingColor,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(812f, 66f));
            selectedMissingText.alignment = TextAnchor.UpperCenter;

            RectTransform closeRect = CreateRect("CloseButton", panel);
            closeRect.anchorMin = new Vector2(1f, 1f);
            closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-18f, -14f);
            closeRect.sizeDelta = new Vector2(68f, 68f);

            Image closeImage = closeRect.gameObject.AddComponent<Image>();
            closeImage.color = new Color(0.55f, 0.2f, 0.18f, 0.95f);
            closeImage.raycastTarget = true;

            selectedCloseButton = closeRect.gameObject.AddComponent<Button>();
            selectedCloseButton.targetGraphic = closeImage;
            selectedCloseButton.transition = Selectable.Transition.None;
            selectedCloseButton.onClick.AddListener(OnCloseSelectedClicked);

            Text closeLabel = CreateChildText(closeRect, 42, Color.white);
            closeLabel.text = "×";
        }
        else
        {
            selectedNameText = CreatePanelText(panel, "Name", 24, FontStyle.Bold, Color.white,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -10f), new Vector2(424f, 34f));
            selectedHpText = CreatePanelText(panel, "Hp", 20, FontStyle.Normal, new Color(0.85f, 0.92f, 0.82f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -46f), new Vector2(424f, 28f));

            repairButton = CreatePanelButton(panel, "RepairButton", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -84f), new Vector2(424f, 46f), 21, OnRepairClicked, out repairButtonLabel);
            upgradeButton = CreatePanelButton(panel, "UpgradeButton", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -136f), new Vector2(424f, 46f), 21, OnUpgradeClicked, out upgradeButtonLabel);

            selectedMissingText = CreatePanelText(panel, "Missing", 17, FontStyle.Normal, MissingColor,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -188f), new Vector2(424f, 54f));
            selectedMissingText.alignment = TextAnchor.UpperCenter;
        }

        selectedPanel.SetActive(false);
    }

    private Text CreatePanelText(RectTransform panel, string name, int size, FontStyle style, Color color,
        Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 rectSize)
    {
        RectTransform rect = CreateRect(name, panel);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = rectSize;

        Text text = rect.gameObject.AddComponent<Text>();
        text.font = uiFont;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAnchor.MiddleLeft;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = string.Empty;
        return text;
    }

    private void BuildHint(Transform parent)
    {
        RectTransform hint = CreateRect("Hint", parent);
        if (MobileBuild.IsMobile)
        {
            // На телефоне подсказка уходит под панель волн, правее панели
            // ресурсов (левый отступ 600) и левее кнопки паузы (справа 170).
            hint.anchorMin = new Vector2(0f, 1f);
            hint.anchorMax = new Vector2(1f, 1f);
            hint.pivot = new Vector2(0.5f, 1f);
            hint.sizeDelta = new Vector2(-770f, 32f);
            hint.anchoredPosition = new Vector2(215f, -124f);
        }
        else
        {
            hint.anchorMin = new Vector2(0.5f, 0f);
            hint.anchorMax = new Vector2(0.5f, 0f);
            hint.pivot = new Vector2(0.5f, 0f);
            hint.sizeDelta = new Vector2(1700f, 32f);
            hint.anchoredPosition = new Vector2(0f, 128f);
        }

        hintText = hint.gameObject.AddComponent<Text>();
        hintText.font = uiFont;
        hintText.fontSize = MobileBuild.IsMobile ? MobileHintFontSize() : 21;
        hintText.alignment = TextAnchor.MiddleCenter;
        hintText.color = new Color(1f, 1f, 1f, MobileBuild.IsMobile ? 0.85f : 0.7f);
        hintText.raycastTarget = false;
        hintText.text = string.Empty;
        hintText.horizontalOverflow = HorizontalWrapMode.Overflow;

        if (MobileBuild.IsMobile)
        {
            // На телефоне подсказка лежит на траве и должна оставаться читаемой.
            Outline hintOutline = hintText.gameObject.AddComponent<Outline>();
            hintOutline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            hintOutline.effectDistance = new Vector2(1.5f, -1.5f);
        }
    }

    private void BuildToast(Transform parent)
    {
        RectTransform toastRect = CreateRect("Toast", parent);
        toastRect.anchorMin = new Vector2(0.5f, 0f);
        toastRect.anchorMax = new Vector2(0.5f, 0f);
        toastRect.pivot = new Vector2(0.5f, 0f);
        toastRect.sizeDelta = MobileBuild.IsMobile ? new Vector2(1020f, 64f) : new Vector2(1100f, 48f);
        // На телефоне тост поднят над нижней подсказкой «Тап по земле — поставить».
        toastRect.anchoredPosition = MobileBuild.IsMobile ? new Vector2(0f, 240f) : new Vector2(0f, 176f);

        toastText = toastRect.gameObject.AddComponent<Text>();
        toastText.font = uiFont;
        toastText.fontSize = 30;
        toastText.alignment = TextAnchor.MiddleCenter;
        toastText.color = new Color(1f, 0.85f, 0.3f, 0f);
        toastText.raycastTarget = false;
        toastText.text = "";
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static Font LoadFont()
    {
        return UIFont.Get();
    }

#if UNITY_EDITOR
    public string GoldTextForTests => goldText != null ? goldText.text : string.Empty;
    public string WoodTextForTests => woodText != null ? woodText.text : string.Empty;
    public string StoneTextForTests => stoneText != null ? stoneText.text : string.Empty;
    public string StorageButtonTextForTests => storageButtonLabel != null ? storageButtonLabel.text : string.Empty;
    public string HintTextForTests => hintText != null ? hintText.text : string.Empty;
    public string ToastTextForTests => toastText != null ? toastText.text : string.Empty;
    public bool SelectedPanelVisibleForTests => selectedPanel != null && selectedPanel.activeSelf;
    public string SelectedNameTextForTests => selectedNameText != null ? selectedNameText.text : string.Empty;
    public string SelectedHpTextForTests => selectedHpText != null ? selectedHpText.text : string.Empty;
    public string RepairButtonTextForTests => repairButtonLabel != null ? repairButtonLabel.text : string.Empty;
    public string UpgradeButtonTextForTests => upgradeButtonLabel != null ? upgradeButtonLabel.text : string.Empty;
    public string SelectedMissingTextForTests => selectedMissingText != null ? selectedMissingText.text : string.Empty;
    public bool HasBuildButtonForTests => buildButton != null && buildButton.gameObject.activeInHierarchy;
    public bool HasStorageButtonForTests => storageButton != null;
    public bool StorageButtonInteractableForTests => storageButton != null && storageButton.interactable;
    public bool RepairButtonInteractableForTests => repairButton != null && repairButton.interactable;
    public bool UpgradeButtonInteractableForTests => upgradeButton != null && upgradeButton.interactable;

    public void OpenBuildMenuForTests()
    {
        OnBuildClicked();
    }

    public void ClickStorageForTests()
    {
        OnStorageClicked();
    }

    public void ClickRepairForTests()
    {
        OnRepairClicked();
    }

    public void ClickUpgradeForTests()
    {
        OnUpgradeClicked();
    }

    public void ShowToastForTests(string message)
    {
        ShowToast(message);
    }
#endif
}
