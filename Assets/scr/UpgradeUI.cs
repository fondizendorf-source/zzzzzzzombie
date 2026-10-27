using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Награда между волнами: три карточки — ресурсы или одно из улучшений.
/// Пока панель открыта, игра стоит на паузе, курсор свободен.
/// Появляется автоматически после каждой отбитой волны.
/// </summary>
public class UpgradeUI : MonoBehaviour
{
    private const int CardCount = 3;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<UpgradeUI>() != null) return;

        GameObject holder = new GameObject("UpgradeUI");
        DontDestroyOnLoad(holder);
        holder.AddComponent<UpgradeUI>();
    }

    private static UpgradeUI instance;

    private WaveManager waveManager;
    private bool subscribed;
    private bool isOpen;

    private Font uiFont;
    private GameObject root;
    private Text titleText;
    private Text subtitleText;
    private Text footerText;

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
    private static readonly Color HealthColor = new Color(0.45f, 0.85f, 0.5f);

    public static bool IsOpen => instance != null && instance.isOpen;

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
    public void SelectOptionForTests(int index)
    {
        Select(index);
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

        shownOptions[0] = CreateResourceReward(wave);
        List<RewardOption> pool = BuildUpgradePool();
        Shuffle(pool);

        for (int i = 1; i < CardCount; i++)
        {
            shownOptions[i] = i - 1 < pool.Count ? pool[i - 1] : CreateResourceReward(wave);
        }

        titleText.text = "ВОЛНА " + wave + " ОТБИТА";
        subtitleText.text = wave % 10 == 0
            ? "Выбери награду. После этого можно сменить оружие: F1–F4"
            : "Выбери одну награду — ресурсы или улучшение";

        for (int i = 0; i < CardCount; i++) RefreshCard(i);

        footerText.text = "Улучшений за забег: " + UpgradeSystem.TotalUpgrades +
                          "   •   Урон +" + Mathf.RoundToInt((UpgradeSystem.DamageMultiplier - 1f) * 100f) + "%" +
                          "   •   Здоровье +" + UpgradeSystem.MaxHealthBonus;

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
        cardTitles[index].text = option.Title;
        cardTitles[index].color = option.Tint;
        cardDescriptions[index].text = option.Description;
        cardDescriptions[index].color = new Color(0.86f, 0.9f, 0.96f);
        cardLevels[index].text = option.Kind;
        cardLevels[index].color = new Color(option.Tint.r, option.Tint.g, option.Tint.b, 0.85f);
        cardBackgrounds[index].color = CardColor;
    }

    private void Select(int index)
    {
        if (!isOpen || index < 0 || index >= CardCount) return;

        RewardOption option = shownOptions[index];
        if (option == null) return;

        option.Apply?.Invoke();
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
    }

    // ==========================================================
    // Награды
    // ==========================================================

    private class RewardOption
    {
        public string Title;
        public string Description;
        public string Kind;
        public Color Tint;
        public Action Apply;
    }

    private RewardOption CreateResourceReward(int wave)
    {
        int gold = 60 + wave * 20;
        int food = 30 + wave * 8;
        int wood = 30 + wave * 8;
        int stone = 20 + wave * 6;

        return new RewardOption
        {
            Title = "ПРИПАСЫ",
            Description = $"+{gold} золота\n+{food} еды\n+{wood} дерева\n+{stone} камня",
            Kind = "РЕСУРСЫ",
            Tint = GoldColor,
            Apply = () =>
            {
                EconomyManager economy = EconomyManager.Instance;
                if (economy == null) return;

                economy.AddResource("gold", gold);
                economy.AddResource("food", food);
                economy.AddResource("wood", wood);
                economy.AddResource("stone", stone);
            }
        };
    }

    private static List<RewardOption> BuildUpgradePool()
    {
        List<RewardOption> pool = new List<RewardOption>
        {
            new RewardOption
            {
                Title = "ТОЧНЫЙ УДАР",
                Description = "Урон оружия\n+18%",
                Kind = "УЛУЧШЕНИЕ",
                Tint = UpgradeColor,
                Apply = () => UpgradeSystem.AddDamage()
            },
            new RewardOption
            {
                Title = "БЫСТРЫЙ ВЗМАХ",
                Description = "Скорость атаки\n+10%",
                Kind = "УЛУЧШЕНИЕ",
                Tint = UpgradeColor,
                Apply = () => UpgradeSystem.AddAttackSpeed()
            },
            new RewardOption
            {
                Title = "ШИРОКИЙ ЗАМАХ",
                Description = "Радиус удара\n+8%",
                Kind = "УЛУЧШЕНИЕ",
                Tint = UpgradeColor,
                Apply = () => UpgradeSystem.AddHitRadius()
            },
            new RewardOption
            {
                Title = "КРЕПКОЕ ТЕЛО",
                Description = "Максимум здоровья\n+25 и лечение",
                Kind = "УЛУЧШЕНИЕ",
                Tint = HealthColor,
                Apply = () => UpgradeSystem.AddMaxHealth()
            },
            new RewardOption
            {
                Title = "РЕГЕНЕРАЦИЯ",
                Description = "Восстановление HP\n+50%",
                Kind = "УЛУЧШЕНИЕ",
                Tint = HealthColor,
                Apply = () => UpgradeSystem.AddRegen()
            },
            new RewardOption
            {
                Title = "ЛЁГКИЕ НОГИ",
                Description = "Скорость бега\n+6%",
                Kind = "УЛУЧШЕНИЕ",
                Tint = new Color(0.65f, 0.85f, 0.45f),
                Apply = () => UpgradeSystem.AddMoveSpeed()
            },
            new RewardOption
            {
                Title = "ХОЗЯЙСТВЕННОСТЬ",
                Description = "Добыча построек\n+20%",
                Kind = "УЛУЧШЕНИЕ",
                Tint = GoldColor,
                Apply = () => UpgradeSystem.AddIncome()
            },
            new RewardOption
            {
                Title = "МАРОДЁР",
                Description = "Золото с зомби\n+20%",
                Kind = "УЛУЧШЕНИЕ",
                Tint = GoldColor,
                Apply = () => UpgradeSystem.AddGold()
            },
            new RewardOption
            {
                Title = "КРЕПКИЕ СТЕНЫ",
                Description = "Здоровье построек\n+20% и ремонт",
                Kind = "УЛУЧШЕНИЕ",
                Tint = new Color(0.8f, 0.65f, 0.45f),
                Apply = () => UpgradeSystem.AddBuildingHealth()
            },
            new RewardOption
            {
                Title = "УСИЛЕННЫЕ БОЛТЫ",
                Description = "Урон башен\n+20%",
                Kind = "УЛУЧШЕНИЕ",
                Tint = new Color(0.75f, 0.7f, 0.95f),
                Apply = () => UpgradeSystem.AddTurretDamage()
            }
        };

        return pool;
    }

    private static void Shuffle(List<RewardOption> list)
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

        Text kind = CreateText("Kind", card, 18, FontStyle.Bold, Color.white);
        SetRect(kind.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(340f, 28f));
        cardLevels[index] = kind;

        Text title = CreateText("Title", card, 36, FontStyle.Bold, Color.white);
        SetRect(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -66f), new Vector2(340f, 68f));
        cardTitles[index] = title;

        Text description = CreateText("Description", card, 25, FontStyle.Normal, Color.white);
        description.alignment = TextAnchor.MiddleCenter;
        description.lineSpacing = 1.15f;
        SetRect(description.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(340f, 170f));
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
        label.text = "ВЗЯТЬ";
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
        Font font = null;

        try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (font == null) { try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }

        if (font == null)
        {
            Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
            if (fonts != null && fonts.Length > 0) font = fonts[0];
        }

        return font;
    }
}
