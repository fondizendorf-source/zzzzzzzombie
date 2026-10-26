using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Интерфейс экономики: ресурсы сверху слева, палитра построек снизу,
/// всплывающие сообщения об ошибках. Создаётся автоматически в любой сцене.
/// </summary>
public class EconomyHUD : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Object.FindFirstObjectByType<EconomyHUD>() != null) return;

        GameObject holder = new GameObject("EconomyHUD");
        holder.AddComponent<EconomyHUD>();
    }

    private static EconomyHUD instance;

    private Font uiFont;

    private Text goldText;
    private Text foodText;
    private Text woodText;
    private Text stoneText;

    private Text toastText;
    private float toastHideTime;
    private float toastFadeStart;

    private Text hintText;
    private bool lastPlacing;

    private readonly Dictionary<int, Text> paletteTitles = new Dictionary<int, Text>();
    private readonly Dictionary<int, Text> paletteCosts = new Dictionary<int, Text>();
    private readonly Dictionary<int, Image> paletteBackgrounds = new Dictionary<int, Image>();
    private readonly Dictionary<int, Text> paletteKeys = new Dictionary<int, Text>();

    private BuildManager buildManager;
    private bool subscribed;

    private int lastGold = int.MinValue;
    private int lastFood = int.MinValue;
    private int lastWood = int.MinValue;
    private int lastStone = int.MinValue;
    private int lastSelected = int.MinValue;

    private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.72f);
    private static readonly Color SelectedColor = new Color(0.16f, 0.48f, 0.24f, 0.95f);
    private static readonly Color NormalColor = new Color(0.10f, 0.11f, 0.14f, 0.85f);
    private static readonly Color AffordableText = new Color(0.95f, 0.97f, 1f);
    private static readonly Color UnaffordableText = new Color(0.85f, 0.42f, 0.42f);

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
        // После перезагрузки сцены BuildManager создаётся заново: переподписываемся.
        if (buildManager == null)
        {
            buildManager = BuildManager.Instance;
            if (buildManager == null) buildManager = Object.FindFirstObjectByType<BuildManager>();
            if (buildManager == null) return;

            subscribed = false;
            lastSelected = int.MinValue;
            lastPlacing = false;
        }

        if (!subscribed)
        {
            buildManager.BuildFailed += ShowToast;
            buildManager.BuildingPlaced += OnBuildingPlaced;
            subscribed = true;
        }

        RefreshResources();
        RefreshPalette();
        RefreshHint();
        UpdateToast();
    }

    private void RefreshHint()
    {
        if (hintText == null || buildManager == null) return;

        bool placing = buildManager.IsPlacing;
        if (placing == lastPlacing) return;
        lastPlacing = placing;

        hintText.text = placing
            ? "ЛКМ — поставить    •    Q / E — повернуть    •    ПКМ / Esc — отмена"
            : "1–7 — выбрать постройку    •    B — режим строительства    •    Shift — бег";
    }

    private void OnDestroy()
    {
        if (buildManager != null && subscribed)
        {
            buildManager.BuildFailed -= ShowToast;
            buildManager.BuildingPlaced -= OnBuildingPlaced;
        }

        if (instance == this) instance = null;
    }

    // ---------- обновление данных ----------

    private void RefreshResources()
    {
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null) return;

        if (economy.Gold != lastGold)
        {
            lastGold = economy.Gold;
            goldText.text = "Золото: " + economy.Gold;
        }

        if (economy.Food != lastFood)
        {
            lastFood = economy.Food;
            foodText.text = "Еда: " + economy.Food;
        }

        if (economy.Wood != lastWood)
        {
            lastWood = economy.Wood;
            woodText.text = "Дерево: " + economy.Wood;
        }

        if (economy.Stone != lastStone)
        {
            lastStone = economy.Stone;
            stoneText.text = "Камень: " + economy.Stone;
        }
    }

    private void RefreshPalette()
    {
        if (buildManager == null) return;

        bool selectionChanged = (int)buildManager.CurrentType != lastSelected;
        lastSelected = (int)buildManager.CurrentType;

        int count = BuildManager.BuildingTypeCount;

        for (int i = 0; i < count; i++)
        {
            BuildManager.BuildingType type = (BuildManager.BuildingType)i;
            bool selected = buildManager.CurrentType == type;
            bool affordable = buildManager.CanAfford(type);

            if (selectionChanged || selected)
            {
                paletteBackgrounds[i].color = selected ? SelectedColor : NormalColor;
                paletteKeys[i].color = selected ? Color.white : new Color(1f, 1f, 1f, 0.55f);
            }

            paletteTitles[i].text = buildManager.GetDisplayName(type);
            paletteTitles[i].color = affordable ? AffordableText : UnaffordableText;
            paletteCosts[i].text = buildManager.GetCostText(type);
            paletteCosts[i].color = affordable ? AffordableText : UnaffordableText;
        }
    }

    private void OnBuildingPlaced(GameObject building)
    {
        if (building == null) return;
        ShowToast("Построено: " + buildManager.GetDisplayName(buildManager.CurrentType));
    }

    private void ShowToast(string message)
    {
        if (toastText == null) return;

        toastText.text = message;
        toastText.color = new Color(1f, 0.85f, 0.3f, 1f);
        toastHideTime = Time.unscaledTime + 1.6f;
        toastFadeStart = toastHideTime;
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
        BuildPalette(canvasGo.transform);
        BuildToast(canvasGo.transform);
    }

    private void BuildResourcePanel(Transform parent)
    {
        RectTransform panel = CreateRect("ResourcePanel", parent);
        panel.anchorMin = new Vector2(0f, 1f);
        panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.sizeDelta = new Vector2(300f, 200f);
        panel.anchoredPosition = new Vector2(20f, -20f);

        panel.gameObject.AddComponent<Image>().color = PanelColor;

        goldText = CreateResourceRow(panel, 0, new Color(1f, 0.84f, 0.3f));
        foodText = CreateResourceRow(panel, 1, new Color(0.55f, 0.9f, 0.45f));
        woodText = CreateResourceRow(panel, 2, new Color(0.78f, 0.6f, 0.35f));
        stoneText = CreateResourceRow(panel, 3, new Color(0.75f, 0.78f, 0.85f));
    }

    private Text CreateResourceRow(RectTransform panel, int index, Color color)
    {
        RectTransform row = CreateRect("Row" + index, panel);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.offsetMin = new Vector2(0f, 0f);
        row.offsetMax = new Vector2(0f, 0f);
        row.sizeDelta = new Vector2(-24f, 40f);
        row.anchoredPosition = new Vector2(0f, -16f - index * 44f);

        Text text = row.gameObject.AddComponent<Text>();
        text.font = uiFont;
        text.fontSize = 30;
        text.color = color;
        text.alignment = TextAnchor.MiddleLeft;
        text.fontStyle = FontStyle.Bold;
        text.text = "0";
        return text;
    }

    private void BuildPalette(Transform parent)
    {
        const float width = 250f;
        const float height = 96f;
        const float gap = 10f;

        int count = BuildManager.BuildingTypeCount;
        float totalWidth = width * count + gap * (count - 1);

        RectTransform container = CreateRect("Palette", parent);
        container.anchorMin = new Vector2(0.5f, 0f);
        container.anchorMax = new Vector2(0.5f, 0f);
        container.pivot = new Vector2(0.5f, 0f);
        container.sizeDelta = new Vector2(totalWidth, height);
        container.anchoredPosition = new Vector2(0f, 24f);

        for (int i = 0; i < count; i++)
        {
            BuildManager.BuildingType type = (BuildManager.BuildingType)i;

            float x = -totalWidth / 2f + width / 2f + i * (width + gap);

            RectTransform card = CreateRect("Card" + i, container);
            card.anchorMin = new Vector2(0.5f, 0f);
            card.anchorMax = new Vector2(0.5f, 0f);
            card.pivot = new Vector2(0.5f, 0f);
            card.sizeDelta = new Vector2(width, height);
            card.anchoredPosition = new Vector2(x, 0f);

            Image bg = card.gameObject.AddComponent<Image>();
            bg.color = NormalColor;
            paletteBackgrounds[i] = bg;

            RectTransform keyRect = CreateRect("Key", card);
            keyRect.anchorMin = new Vector2(0f, 1f);
            keyRect.anchorMax = new Vector2(0f, 1f);
            keyRect.pivot = new Vector2(0f, 1f);
            keyRect.sizeDelta = new Vector2(32f, 32f);
            keyRect.anchoredPosition = new Vector2(8f, -8f);

            Text keyText = keyRect.gameObject.AddComponent<Text>();
            keyText.font = uiFont;
            keyText.fontSize = 22;
            keyText.alignment = TextAnchor.MiddleCenter;
            keyText.fontStyle = FontStyle.Bold;
            keyText.color = Color.white;
            keyText.text = (i + 1).ToString();
            paletteKeys[i] = keyText;

            RectTransform titleRect = CreateRect("Title", card);
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.sizeDelta = new Vector2(-52f, 40f);
            titleRect.anchoredPosition = new Vector2(24f, -6f);

            Text title = titleRect.gameObject.AddComponent<Text>();
            title.font = uiFont;
            title.fontSize = 18;
            title.alignment = TextAnchor.MiddleLeft;
            title.fontStyle = FontStyle.Bold;
            title.color = AffordableText;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            title.text = buildManager != null ? buildManager.GetDisplayName(type) : "Постройка";
            paletteTitles[i] = title;

            RectTransform costRect = CreateRect("Cost", card);
            costRect.anchorMin = new Vector2(0f, 0f);
            costRect.anchorMax = new Vector2(1f, 0f);
            costRect.pivot = new Vector2(0.5f, 0f);
            costRect.sizeDelta = new Vector2(-20f, 34f);
            costRect.anchoredPosition = new Vector2(0f, 8f);

            Text cost = costRect.gameObject.AddComponent<Text>();
            cost.font = uiFont;
            cost.fontSize = 15;
            cost.alignment = TextAnchor.MiddleLeft;
            cost.color = AffordableText;
            cost.horizontalOverflow = HorizontalWrapMode.Overflow;
            cost.text = "";
            paletteCosts[i] = cost;
        }

        RectTransform hint = CreateRect("Hint", parent);
        hint.anchorMin = new Vector2(0.5f, 0f);
        hint.anchorMax = new Vector2(0.5f, 0f);
        hint.pivot = new Vector2(0.5f, 0f);
        hint.sizeDelta = new Vector2(1500f, 32f);
        hint.anchoredPosition = new Vector2(0f, 128f);

        hintText = hint.gameObject.AddComponent<Text>();
        hintText.font = uiFont;
        hintText.fontSize = 21;
        hintText.alignment = TextAnchor.MiddleCenter;
        hintText.color = new Color(1f, 1f, 1f, 0.7f);
        hintText.text = "1–7 — выбрать постройку    •    B — режим строительства    •    Shift — бег";
        hintText.horizontalOverflow = HorizontalWrapMode.Overflow;
    }

    private void BuildToast(Transform parent)
    {
        RectTransform toastRect = CreateRect("Toast", parent);
        toastRect.anchorMin = new Vector2(0.5f, 0f);
        toastRect.anchorMax = new Vector2(0.5f, 0f);
        toastRect.pivot = new Vector2(0.5f, 0f);
        toastRect.sizeDelta = new Vector2(900f, 48f);
        toastRect.anchoredPosition = new Vector2(0f, 176f);

        toastText = toastRect.gameObject.AddComponent<Text>();
        toastText.font = uiFont;
        toastText.fontSize = 30;
        toastText.alignment = TextAnchor.MiddleCenter;
        toastText.color = new Color(1f, 0.85f, 0.3f, 0f);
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
