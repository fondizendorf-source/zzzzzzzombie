using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD метательных ножей в правом нижнем углу: запас, подсказка и прогресс
/// до следующего ножа. Создаётся кодом и переживает перезагрузку сцены.
/// </summary>
public class ThrowingKnifeHUD : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        if (Object.FindFirstObjectByType<ThrowingKnifeHUD>() != null) return;

        GameObject holder = new GameObject("ThrowingKnifeHUD");
        holder.AddComponent<ThrowingKnifeHUD>();
    }

    private static ThrowingKnifeHUD instance;

    private Font uiFont;
    private Canvas canvas;
    private Image panelBackground;
    private Text titleText;
    private Text countText;
    private Text hintText;
    private readonly Image[] pips = new Image[3];

    private ThrowingKnifeSystem system;
    private int lastKnives = int.MinValue;
    private int lastMax = int.MinValue;
    private int lastProgress = int.MinValue;
    private int lastLanguageVersion = -1;
    private float flashUntil;

    private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.78f);
    private static readonly Color EmptyColor = new Color(1f, 0.38f, 0.34f);
    private static readonly Color ReadyColor = new Color(0.72f, 0.92f, 1f);
    private static readonly Color FlashColor = new Color(0.55f, 1f, 0.62f);

    /// <summary>Текст счётчика для автотестов, например «6 / 10».</summary>
    public string CountText => countText != null ? countText.text : string.Empty;

    public bool IsVisible => canvas != null && canvas.enabled;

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

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (system == null)
        {
            system = Object.FindFirstObjectByType<ThrowingKnifeSystem>();

            if (system != null)
            {
                lastKnives = int.MinValue;
                lastMax = int.MinValue;
                lastProgress = int.MinValue;
            }
        }

        if (system == null)
        {
            if (canvas != null) canvas.enabled = false;
            return;
        }

        if (canvas != null) canvas.enabled = true;

        if (lastLanguageVersion != Localization.Version)
        {
            lastLanguageVersion = Localization.Version;
            lastKnives = int.MinValue;
            lastMax = int.MinValue;
            lastProgress = int.MinValue;
            if (titleText != null) titleText.text = Localization.T("МЕТАТЕЛЬНЫЕ НОЖИ");
        }

        bool changed = system.Knives != lastKnives ||
                       system.MaxKnives != lastMax ||
                       system.KillProgress != lastProgress;

        if (changed)
        {
            if (lastKnives != int.MinValue && system.Knives > lastKnives)
            {
                flashUntil = Time.unscaledTime + 0.45f;
            }

            lastKnives = system.Knives;
            lastMax = system.MaxKnives;
            lastProgress = system.KillProgress;
            Refresh();
        }

        if (Time.unscaledTime < flashUntil && countText != null)
        {
            countText.color = Color.Lerp(FlashColor, ReadyColor,
                Mathf.PingPong(Time.unscaledTime * 14f, 1f));
        }
        else if (countText != null)
        {
            countText.color = system.Knives <= 0 ? EmptyColor : ReadyColor;
        }
    }

    private void Refresh()
    {
        if (system == null) return;

        bool empty = system.Knives <= 0;

        countText.text = system.Knives + " / " + system.MaxKnives;
        countText.color = empty ? EmptyColor : ReadyColor;

        if (empty)
        {
            hintText.text = Localization.T("Нет ножей — пополняй убийствами");
            hintText.color = new Color(1f, 0.55f, 0.5f, 0.95f);
        }
        else
        {
            hintText.text = Localization.T("ПКМ — бросок · колющий урон");
            hintText.color = new Color(1f, 1f, 1f, 0.62f);
        }

        titleText.color = empty
            ? new Color(1f, 0.55f, 0.5f, 0.95f)
            : new Color(0.72f, 0.88f, 1f, 0.95f);

        int perKnife = system.KillsPerKnife;
        int filled = Mathf.Clamp(system.KillProgress, 0, perKnife);

        for (int i = 0; i < pips.Length; i++)
        {
            if (pips[i] == null) continue;

            // Пипсов ровно три — при другом значении killsPerKnife показываем долю.
            float threshold = perKnife <= 0 ? 0f : (i + 1f) / pips.Length * perKnife;
            bool active = filled + 0.001f >= threshold;

            pips[i].color = active
                ? new Color(0.45f, 0.86f, 1f, 0.95f)
                : new Color(1f, 1f, 1f, 0.16f);
        }

        panelBackground.color = empty
            ? new Color(0.16f, 0.06f, 0.07f, 0.82f)
            : PanelColor;
    }

    private void Build()
    {
        GameObject canvasGo = new GameObject("Canvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 96;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform panel = CreateRect("KnifePanel", canvasGo.transform);
        panel.anchorMin = new Vector2(1f, 0f);
        panel.anchorMax = new Vector2(1f, 0f);
        panel.pivot = new Vector2(1f, 0f);
        panel.sizeDelta = new Vector2(330f, 118f);
        // Поднимаем панель над нижней строкой построек, иначе счётчик ножей
        // перекрывает кнопки баррикад и турелей.
        panel.anchoredPosition = new Vector2(-20f, 138f);

        panelBackground = panel.gameObject.AddComponent<Image>();
        panelBackground.color = PanelColor;

        RectTransform titleRect = CreateRect("Title", panel);
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(-28f, 26f);
        titleRect.anchoredPosition = new Vector2(0f, -8f);

        titleText = titleRect.gameObject.AddComponent<Text>();
        titleText.font = uiFont;
        titleText.fontSize = 15;
        titleText.fontStyle = FontStyle.Bold;
        titleText.alignment = TextAnchor.MiddleLeft;
        titleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        titleText.verticalOverflow = VerticalWrapMode.Overflow;
        titleText.text = Localization.T("МЕТАТЕЛЬНЫЕ НОЖИ");

        RectTransform countRect = CreateRect("Count", panel);
        countRect.anchorMin = new Vector2(0f, 0f);
        countRect.anchorMax = new Vector2(0f, 0f);
        countRect.pivot = new Vector2(0f, 0f);
        countRect.sizeDelta = new Vector2(190f, 58f);
        countRect.anchoredPosition = new Vector2(14f, 26f);

        countText = countRect.gameObject.AddComponent<Text>();
        countText.font = uiFont;
        countText.fontSize = 40;
        countText.fontStyle = FontStyle.Bold;
        countText.alignment = TextAnchor.MiddleLeft;
        countText.horizontalOverflow = HorizontalWrapMode.Overflow;
        countText.verticalOverflow = VerticalWrapMode.Overflow;
        countText.text = "0 / 0";

        RectTransform hintRect = CreateRect("Hint", panel);
        hintRect.anchorMin = new Vector2(0f, 0f);
        hintRect.anchorMax = new Vector2(1f, 0f);
        hintRect.pivot = new Vector2(0.5f, 0f);
        hintRect.sizeDelta = new Vector2(-28f, 22f);
        hintRect.anchoredPosition = new Vector2(0f, 5f);

        hintText = hintRect.gameObject.AddComponent<Text>();
        hintText.font = uiFont;
        hintText.fontSize = 13;
        hintText.alignment = TextAnchor.MiddleLeft;
        hintText.horizontalOverflow = HorizontalWrapMode.Overflow;
        hintText.verticalOverflow = VerticalWrapMode.Overflow;
        hintText.text = Localization.T("ПКМ — бросок · колющий урон");

        int pipCount = pips.Length;
        for (int i = 0; i < pipCount; i++)
        {
            RectTransform pip = CreateRect("Pip" + i, panel);
            pip.anchorMin = new Vector2(1f, 0f);
            pip.anchorMax = new Vector2(1f, 0f);
            pip.pivot = new Vector2(1f, 0f);
            pip.sizeDelta = new Vector2(20f, 6f);
            pip.anchoredPosition = new Vector2(-14f - (pipCount - 1 - i) * 24f, 58f);

            pips[i] = pip.gameObject.AddComponent<Image>();
            pips[i].color = new Color(1f, 1f, 1f, 0.16f);
        }

        canvas.enabled = false;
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
}
