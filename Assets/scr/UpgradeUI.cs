using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using YandexGames;

/// <summary>
/// Награда между волнами: три карточки из разных категорий —
/// воин, инженер, экономика, выживание. Ресурсы в наградах не выдаются.
/// Пока панель открыта, игра стоит на паузе, курсор свободен.
/// Дополнительно можно посмотреть rewarded-рекламу и бесплатно отремонтировать
/// все постройки и вылечиться — без выдачи золота и ресурсов.
/// </summary>
public class UpgradeUI : MonoBehaviour
{
    private const int CardCount = 3;

    public const string CategoryWarrior = "ВОИН";
    public const string CategoryEngineer = "ИНЖЕНЕР";
    public const string CategoryEconomy = "ЭКОНОМИКА";
    public const string CategorySurvival = "ВЫЖИВАНИЕ";

    public static readonly string[] AllCategories =
    {
        CategoryWarrior, CategoryEngineer, CategoryEconomy, CategorySurvival
    };

    public static readonly string[] AllCardTitles =
    {
        "ТОЧНЫЙ УДАР",
        "БЫСТРЫЙ ВЗМАХ",
        "ШИРОКИЙ ЗАМАХ",
        "Крепкие укрепления",
        "Меткий расчёт",
        "Экстренный ремонт",
        "УСИЛЕННЫЕ БОЛТЫ",
        "Броня для построек",
        "Эффективное производство",
        "МАРОДЁР",
        "КРЕПКОЕ ТЕЛО",
        "РЕГЕНЕРАЦИЯ",
        "Стойкость"
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        if (FindFirstObjectByType<UpgradeUI>() != null) return;

        GameObject holder = new GameObject("UpgradeUI");
        DontDestroyOnLoad(holder);
        holder.AddComponent<UpgradeUI>();
    }

    private static UpgradeUI instance;

    private WaveManager waveManager;
    private bool subscribed;
    private bool isOpen;
    private int currentWave;

    private Font uiFont;
    private GameObject root;
    private Text titleText;
    private Text subtitleText;
    private Text footerText;
    private Button rewardedButton;
    private Text rewardedLabel;
    private bool rewardedBusy;
    private bool rewardedClaimed;

    private readonly RewardOption[] shownOptions = new RewardOption[CardCount];
    private readonly Text[] cardTitles = new Text[CardCount];
    private readonly Text[] cardDescriptions = new Text[CardCount];
    private readonly Text[] cardLevels = new Text[CardCount];
    private readonly Image[] cardBackgrounds = new Image[CardCount];

    private static readonly Color OverlayColor = new Color(0.02f, 0.025f, 0.04f, 0.82f);
    private static readonly Color PanelColor = new Color(0.07f, 0.08f, 0.11f, 0.96f);
    private static readonly Color CardColor = new Color(0.11f, 0.12f, 0.16f, 1f);
    private static readonly Color GoldColor = new Color(0.92f, 0.72f, 0.25f);
    private static readonly Color UpgradeColor = new Color(0.38f, 0.74f, 0.95f);
    private static readonly Color EngineerColor = new Color(0.9f, 0.62f, 0.34f);
    private static readonly Color HealthColor = new Color(0.45f, 0.85f, 0.5f);

    public static bool IsOpen => instance != null && instance.isOpen;

    /// <summary>Все возможные названия карточек (для автотестов).</summary>
    public static IReadOnlyList<string> AllCardTitlesForTests => AllCardTitles;

    /// <summary>Все категории карточек (для автотестов).</summary>
    public static IReadOnlyList<string> AllCategoriesForTests => AllCategories;

#if UNITY_EDITOR
    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public int OptionCount => CardCount;

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public string GetOptionKind(int index)
    {
        if (shownOptions[index] == null) return string.Empty;
        return shownOptions[index].Kind;
    }

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public string GetOptionTitleForTests(int index)
    {
        if (shownOptions[index] == null) return string.Empty;
        return shownOptions[index].Title;
    }

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public string GetOptionDescriptionForTests(int index)
    {
        if (shownOptions[index] == null) return string.Empty;
        return shownOptions[index].Description;
    }

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public void SelectOptionForTests(int index)
    {
        Select(index);
    }

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public void OpenForTests(int wave)
    {
        Open(wave);
    }

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public void CloseForTests()
    {
        Close();
    }
#endif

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
    }

    private void OnDestroy()
    {
        Unsubscribe();
        if (isOpen) GameTime.Resume(this);
        if (instance == this) instance = null;
    }

    private void Update()
    {
        BindWaveManager();
        if (YandexAds.IsShowing) return;
    }

    private void BindWaveManager()
    {
        WaveManager current = WaveManager.Instance;
        if (current == waveManager && subscribed) return;

        Unsubscribe();
        waveManager = current;

        if (waveManager != null)
        {
            waveManager.WaveCompleted += OnWaveCompleted;
            subscribed = true;
        }
    }

    private void Unsubscribe()
    {
        if (waveManager != null && subscribed)
        {
            waveManager.WaveCompleted -= OnWaveCompleted;
        }

        subscribed = false;
    }

    private void OnWaveCompleted(int wave)
    {
        if (wave <= 0) return;

        PlayerHealth player = FindFirstObjectByType<PlayerHealth>();
        if (player != null && player.IsDead) return;

        Open(wave);
    }

    // ==========================================================
    // Панель
    // ==========================================================

    private void Open(int wave)
    {
        if (root == null) Build();

        currentWave = wave;

        // Три разные категории из четырёх, в каждой — случайная карточка.
        List<string> categories = new List<string>(AllCategories);
        Shuffle(categories);

        for (int i = 0; i < CardCount; i++)
        {
            string category = categories[i % categories.Count];
            List<RewardOption> pool = BuildCategoryPool(category);
            shownOptions[i] = pool[UnityEngine.Random.Range(0, pool.Count)];
        }

        titleText.text = Localization.T("ВОЛНА " + wave + " ОТБИТА");
        subtitleText.text = Localization.T(wave % 10 == 0
            ? (MobileBuild.IsMobile
                ? "Выбери улучшение. После этого можно сменить оружие кнопкой «ОРУЖИЕ»"
                : "Выбери улучшение. После этого можно сменить оружие: Z/X/C/V/F")
            : "Выбери одно улучшение");

        for (int i = 0; i < CardCount; i++) RefreshCard(i);

        footerText.text = Localization.T("Улучшений за забег: " + UpgradeSystem.TotalUpgrades +
                                        "   •   Урон +" + Mathf.RoundToInt((UpgradeSystem.DamageMultiplier - 1f) * 100f) + "%" +
                                        "   •   Здоровье +" + UpgradeSystem.MaxHealthBonus);

        RefreshRewardedButton();

        root.SetActive(true);
        isOpen = true;
        GameTime.Pause(this);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (BuildManager.Instance != null && BuildManager.Instance.IsPlacing)
        {
            BuildManager.Instance.CancelPlacement();
        }

        GameAudio.PlayWaveEnd();
    }

    private void RefreshCard(int index)
    {
        RewardOption option = shownOptions[index];
        cardTitles[index].text = Localization.T(option.Title);
        cardTitles[index].color = option.Tint;
        cardDescriptions[index].text = Localization.T(option.Description);
        cardDescriptions[index].color = new Color(0.86f, 0.9f, 0.96f);
        cardLevels[index].text = Localization.T(option.Kind);
        cardLevels[index].color = new Color(option.Tint.r, option.Tint.g, option.Tint.b, 0.85f);
        cardBackgrounds[index].color = CardColor;
    }

    private void Select(int index)
    {
        if (!isOpen || index < 0 || index >= CardCount) return;

        RewardOption option = shownOptions[index];
        if (option == null) return;

        option.Apply?.Invoke();
        YandexGamesManager.NotifyUpgradeChosen(option.Title, currentWave);
        YandexSaveSystem.SaveNow("upgrade_chosen");
        GameAudio.PlayUpgrade();
        ShowConfirmation(option);
    }

    private void ShowConfirmation(RewardOption option)
    {
        GameAudio.PlayClick();
        Close();
    }

    private void Close()
    {
        if (!isOpen) return;

        isOpen = false;
        if (root != null) root.SetActive(false);
        GameTime.Resume(this);
        YandexSaveSystem.SaveNow("upgrade_close");
    }

    // ==========================================================
    // Бесплатный ремонт и лечение за рекламу (без ресурсов и золота)
    // ==========================================================

    /// <summary>Бесплатно чинит все постройки. Возвращает число отремонтированных.</summary>
    public static int RepairAllBuildingsFree()
    {
        int repaired = 0;
        IReadOnlyList<BuildingHealth> buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth building = buildings[i];
            if (building == null || building.IsDestroyed) continue;
            building.RepairFree();
            repaired++;
        }

        return repaired;
    }

    /// <summary>Награда за рекламу: полный бесплатный ремонт построек и лечение игрока.</summary>
    public static void ApplyFreeRepairAndHeal()
    {
        RepairAllBuildingsFree();

        PlayerHealth player = FindFirstObjectByType<PlayerHealth>();
        if (player != null && !player.IsDead)
        {
            player.Heal(player.EffectiveMaxHealth);
        }
    }

    private void RefreshRewardedButton()
    {
        if (rewardedButton == null) return;

        rewardedBusy = false;
        rewardedClaimed = false;

        YandexSettings settings = YandexGamesManager.Settings;
        bool available = settings != null && settings.enableWaveBonus && YandexAds.IsRewardedAvailable;

        rewardedButton.gameObject.SetActive(available);
        rewardedButton.interactable = true;

        if (rewardedLabel != null) rewardedLabel.text = Localization.T("РЕКЛАМА: РЕМОНТ И ЛЕЧЕНИЕ");
    }

    private void OnRewardedClicked()
    {
        if (rewardedBusy || rewardedClaimed) return;

        rewardedBusy = true;
        if (rewardedButton != null) rewardedButton.interactable = false;
        if (rewardedLabel != null) rewardedLabel.text = Localization.T("Загружаем рекламу...");

        bool started = YandexAds.TryShowRewarded("wave_bonus", OnRewarded, OnRewardedFailed);
        if (!started) OnRewardedFailed("unavailable");
    }

    private void OnRewarded()
    {
        rewardedBusy = false;
        rewardedClaimed = true;
        YandexGamesManager.NotifyRewardedResult("wave_bonus", true);

        ApplyFreeRepairAndHeal();

        if (rewardedLabel != null) rewardedLabel.text = Localization.T("РЕМОНТ И ЛЕЧЕНИЕ ПОЛУЧЕНЫ");
        GameAudio.PlayUpgrade();
        YandexSaveSystem.SaveNow("wave_bonus", true);
    }

    private void OnRewardedFailed(string error)
    {
        rewardedBusy = false;
        YandexGamesManager.NotifyRewardedResult("wave_bonus", false);
        if (rewardedButton != null) rewardedButton.interactable = true;

        if (rewardedLabel != null) rewardedLabel.text = Localization.T("РЕКЛАМА: РЕМОНТ И ЛЕЧЕНИЕ");

        Debug.LogWarning("[UpgradeUI] Rewarded bonus failed: " + error);
    }

#if UNITY_EDITOR
    public void ApplyRewardedForTests()
    {
        OnRewarded();
    }
#endif

    // ==========================================================
    // Карточки по категориям
    // ==========================================================

    private class RewardOption
    {
        public string Title;
        public string Description;
        public string Kind;
        public Color Tint;
        public Action Apply;
    }

    private static List<RewardOption> BuildCategoryPool(string category)
    {
        switch (category)
        {
            case CategoryEngineer:
                return new List<RewardOption>
                {
                    new RewardOption
                    {
                        Title = "Крепкие укрепления",
                        Description = "Здоровье построек\n+20% и ремонт",
                        Kind = CategoryEngineer,
                        Tint = EngineerColor,
                        Apply = () => UpgradeSystem.AddBuildingHealth(0.2f)
                    },
                    new RewardOption
                    {
                        Title = "Меткий расчёт",
                        Description = "Урон башен +20%\nСкорость стрельбы +8%",
                        Kind = CategoryEngineer,
                        Tint = EngineerColor,
                        Apply = () =>
                        {
                            UpgradeSystem.AddTurretDamage(0.2f);
                            UpgradeSystem.AddTurretFireRate(0.08f);
                        }
                    },
                    new RewardOption
                    {
                        Title = "Экстренный ремонт",
                        Description = "Ремонт дешевле на 20%\nВосстановление 25% прочности",
                        Kind = CategoryEngineer,
                        Tint = EngineerColor,
                        Apply = () => UpgradeSystem.AddRepairEfficiency(0.2f, 0.25f)
                    },
                    new RewardOption
                    {
                        Title = "УСИЛЕННЫЕ БОЛТЫ",
                        Description = "Урон башен\n+20%",
                        Kind = CategoryEngineer,
                        Tint = EngineerColor,
                        Apply = () => UpgradeSystem.AddTurretDamage(0.2f)
                    },
                    new RewardOption
                    {
                        Title = "Броня для построек",
                        Description = "Сопротивление урону\n+10%",
                        Kind = CategoryEngineer,
                        Tint = EngineerColor,
                        Apply = () => UpgradeSystem.AddBuildingResistance(0.1f)
                    }
                };

            case CategoryEconomy:
                return new List<RewardOption>
                {
                    new RewardOption
                    {
                        Title = "Эффективное производство",
                        Description = "Добыча дерева и камня\n+25%",
                        Kind = CategoryEconomy,
                        Tint = GoldColor,
                        Apply = () => UpgradeSystem.AddProduction(0.25f)
                    },
                    new RewardOption
                    {
                        Title = "МАРОДЁР",
                        Description = "Золото с зомби\n+20%",
                        Kind = CategoryEconomy,
                        Tint = GoldColor,
                        Apply = () => UpgradeSystem.AddGold(0.2f)
                    }
                };

            case CategorySurvival:
                return new List<RewardOption>
                {
                    new RewardOption
                    {
                        Title = "КРЕПКОЕ ТЕЛО",
                        Description = "Максимум здоровья\n+25 и лечение",
                        Kind = CategorySurvival,
                        Tint = HealthColor,
                        Apply = () => UpgradeSystem.AddMaxHealth(25)
                    },
                    new RewardOption
                    {
                        Title = "РЕГЕНЕРАЦИЯ",
                        Description = "Восстановление HP\n+50%",
                        Kind = CategorySurvival,
                        Tint = HealthColor,
                        Apply = () => UpgradeSystem.AddRegen(0.5f)
                    },
                    new RewardOption
                    {
                        Title = "Стойкость",
                        Description = "Получаемый урон\n-8%",
                        Kind = CategorySurvival,
                        Tint = HealthColor,
                        Apply = () => UpgradeSystem.AddPlayerResistance(0.08f)
                    }
                };

            default:
                return new List<RewardOption>
                {
                    new RewardOption
                    {
                        Title = "ТОЧНЫЙ УДАР",
                        Description = "Урон оружия\n+18%",
                        Kind = CategoryWarrior,
                        Tint = UpgradeColor,
                        Apply = () => UpgradeSystem.AddDamage(0.18f)
                    },
                    new RewardOption
                    {
                        Title = "БЫСТРЫЙ ВЗМАХ",
                        Description = "Скорость атаки\n+10%",
                        Kind = CategoryWarrior,
                        Tint = UpgradeColor,
                        Apply = () => UpgradeSystem.AddAttackSpeed(0.1f)
                    },
                    new RewardOption
                    {
                        Title = "ШИРОКИЙ ЗАМАХ",
                        Description = "Радиус удара\n+8%",
                        Kind = CategoryWarrior,
                        Tint = UpgradeColor,
                        Apply = () => UpgradeSystem.AddHitRadius(0.08f)
                    }
                };
        }
    }

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // ==========================================================
    // Построение UI
    // ==========================================================

    private void Build()
    {
        EnsureEventSystem();

        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        root = new GameObject("UpgradeRoot", typeof(RectTransform));
        root.transform.SetParent(canvasGo.transform, false);
        Stretch(root.GetComponent<RectTransform>());

        RectTransform overlay = CreateRect("Overlay", root.transform);
        Stretch(overlay);
        overlay.gameObject.AddComponent<Image>().color = OverlayColor;

        RectTransform panel = CreateRect("Panel", root.transform);
        panel.anchorMin = new Vector2(0.5f, 0.5f);
        panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(1560f, 780f);
        panel.anchoredPosition = Vector2.zero;
        panel.gameObject.AddComponent<Image>().color = PanelColor;

        titleText = CreateText("Title", panel, 64, FontStyle.Bold, Color.white);
        SetRect(titleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(1400f, 92f));

        subtitleText = CreateText("Subtitle", panel, 28, FontStyle.Normal, new Color(0.82f, 0.87f, 0.94f));
        SetRect(subtitleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -132f), new Vector2(1400f, 48f));

        for (int i = 0; i < CardCount; i++)
        {
            BuildCard(panel, i);
        }

        BuildRewardedButton(panel);

        footerText = CreateText("Footer", panel, 22, FontStyle.Normal, new Color(1f, 1f, 1f, 0.6f));
        SetRect(footerText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(1400f, 40f));

        root.SetActive(false);
    }

    private void BuildCard(RectTransform panel, int index)
    {
        float x = (index - 1) * 430f;

        RectTransform card = CreateRect("Card" + index, panel);
        card.anchorMin = new Vector2(0.5f, 0.5f);
        card.anchorMax = new Vector2(0.5f, 0.5f);
        card.pivot = new Vector2(0.5f, 0.5f);
        card.sizeDelta = new Vector2(400f, 430f);
        card.anchoredPosition = new Vector2(x, -20f);

        Image background = card.gameObject.AddComponent<Image>();
        background.color = CardColor;
        cardBackgrounds[index] = background;

        Text kind = CreateText("Kind", card, 20, FontStyle.Bold, Color.white);
        SetRect(kind.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(340f, 30f));
        cardLevels[index] = kind;

        Text title = CreateText("Title", card, 34, FontStyle.Bold, Color.white);
        SetRect(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -74f), new Vector2(350f, 112f));
        cardTitles[index] = title;

        Text description = CreateText("Description", card, 25, FontStyle.Normal, Color.white);
        description.alignment = TextAnchor.MiddleCenter;
        description.lineSpacing = 1.15f;
        SetRect(description.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(340f, 150f));
        cardDescriptions[index] = description;

        RectTransform buttonRect = CreateRect("Button", card);
        buttonRect.anchorMin = new Vector2(0.5f, 0f);
        buttonRect.anchorMax = new Vector2(0.5f, 0f);
        buttonRect.pivot = new Vector2(0.5f, 0f);
        buttonRect.sizeDelta = new Vector2(300f, 72f);
        buttonRect.anchoredPosition = new Vector2(0f, 24f);

        Image buttonImage = buttonRect.gameObject.AddComponent<Image>();
        buttonImage.color = new Color(0.18f, 0.55f, 0.28f, 1f);

        Button button = buttonRect.gameObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;
        int captured = index;
        button.onClick.AddListener(() => Select(captured));

        Text label = CreateText("Label", buttonRect, 28, FontStyle.Bold, Color.white);
        Stretch(label.rectTransform);
        label.text = Localization.T("ВЗЯТЬ");
    }

    private void BuildRewardedButton(RectTransform panel)
    {
        RectTransform rect = CreateRect("RewardedButton", panel);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(680f, 64f);
        rect.anchoredPosition = new Vector2(0f, -287f);

        Image background = rect.gameObject.AddComponent<Image>();
        background.color = new Color(0.55f, 0.38f, 0.12f, 1f);

        rewardedButton = rect.gameObject.AddComponent<Button>();
        rewardedButton.targetGraphic = background;
        rewardedButton.onClick.AddListener(OnRewardedClicked);

        rewardedLabel = CreateText("Label", rect, 24, FontStyle.Bold, Color.white);
        Stretch(rewardedLabel.rectTransform);
        rewardedLabel.text = string.Empty;
        rewardedButton.gameObject.SetActive(false);
    }

    private static Text CreateText(string name, Transform parent, int size, FontStyle style, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        Text text = go.AddComponent<Text>();
        text.font = instance.uiFont;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = string.Empty;
        return text;
    }

    private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current != null) return;

        GameObject holder = new GameObject("EventSystem",
            typeof(UnityEngine.EventSystems.EventSystem),
            typeof(UnityEngine.EventSystems.StandaloneInputModule));
        DontDestroyOnLoad(holder);
    }

    private static Font LoadFont()
    {
        return UIFont.Get();
    }
}
