using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD активного баффа: название, описание и полоса оставшегося времени.
/// Отдельная плашка на пару секунд показывает только что подобранный бафф.
/// </summary>
public class BuffHUD : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        if (FindFirstObjectByType<BuffHUD>() != null) return;

        GameObject holder = new GameObject("BuffHUD");
        holder.AddComponent<BuffHUD>();
    }

    private static BuffHUD instance;

    private Font uiFont;
    private GameObject activePanel;
    private Image activeBackground;
    private Image activeAccent;
    private Text activeTitle;
    private Text activeTimer;
    private Text activeDescription;
    private Image timerFill;
    private Text pickupText;
    private CanvasGroup pickupGroup;
    private float pickupHideAt;

    private PlayerBuffs buffs;
    private int lastVersion = -1;
    private BuffType lastType = BuffType.None;

    private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.8f);

    /// <summary>Плашка активного баффа сейчас на экране — для автотестов.</summary>
    public bool IsPanelVisible => activePanel != null && activePanel.activeSelf;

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
        SetActivePanelVisible(false);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (buffs == null || PlayerBuffs.Instance != buffs)
        {
            buffs = PlayerBuffs.Instance;
            lastVersion = -1;
        }

        if (buffs != null)
        {
            if (lastVersion != PlayerBuffs.Version || lastType != buffs.ActiveType)
            {
                lastVersion = PlayerBuffs.Version;
                lastType = buffs.ActiveType;
                RefreshActivePanel();
            }

            if (buffs.HasBuff) RefreshTimer();
        }
        else if (activePanel != null && activePanel.activeSelf)
        {
            // Игрок исчез (смерть/рестарт сцены) — убираем устаревшую плашку.
            SetActivePanelVisible(false);
        }

        if (pickupGroup != null && pickupGroup.alpha > 0f)
        {
            if (Time.unscaledTime >= pickupHideAt)
            {
                pickupGroup.alpha = Mathf.MoveTowards(pickupGroup.alpha, 0f,
                    Time.unscaledDeltaTime / 0.55f);
            }
        }
    }

    /// <summary>Показывает короткую плашку о подобранном баффе.</summary>
    public static void ShowPickup(BuffType type)
    {
        if (type == BuffType.None) return;

        if (instance == null)
        {
            GameObject holder = new GameObject("BuffHUD");
            holder.AddComponent<BuffHUD>();
        }

        if (instance != null) instance.DisplayPickup(type);
    }

    private void DisplayPickup(BuffType type)
    {
        if (pickupText == null || pickupGroup == null) return;

        Color color = PlayerBuffs.GetColor(type);
        pickupText.text = Localization.T("Получен бафф: ") + "<b>" +
                          Localization.T(PlayerBuffs.GetDisplayName(type)) + "</b>";
        pickupText.color = Color.Lerp(Color.white, color, 0.5f);
        pickupGroup.alpha = 1f;
        pickupHideAt = Time.unscaledTime + 2.6f;
    }

    private void RefreshActivePanel()
    {
        if (buffs == null || !buffs.HasBuff)
        {
            SetActivePanelVisible(false);
            return;
        }

        SetActivePanelVisible(true);

        BuffType type = buffs.ActiveType;
        Color color = PlayerBuffs.GetColor(type);

        activeBackground.color = Color.Lerp(PanelColor, color, 0.16f);
        activeBackground.color = new Color(activeBackground.color.r, activeBackground.color.g,
            activeBackground.color.b, 0.82f);
        activeAccent.color = color;
        timerFill.color = color;

        activeTitle.text = Localization.T("БАФФ") + ": " +
                           Localization.T(PlayerBuffs.GetDisplayName(type));
        activeTitle.color = Color.Lerp(Color.white, color, 0.55f);
        activeDescription.text = Localization.T(PlayerBuffs.GetDescription(type));

        RefreshTimer();
    }

    private void RefreshTimer()
    {
        if (buffs == null || activeTimer == null || timerFill == null) return;

        float remaining = Mathf.Max(0f, buffs.RemainingTime);
        float duration = Mathf.Max(0.01f, buffs.Duration);

        activeTimer.text = Mathf.CeilToInt(remaining) + " " + Localization.T("сек");
        timerFill.fillAmount = Mathf.Clamp01(remaining / duration);
    }

    private void SetActivePanelVisible(bool visible)
    {
        if (activePanel != null && activePanel.activeSelf != visible)
        {
            activePanel.SetActive(visible);
        }
    }

    private void Build()
    {
        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 96;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildActivePanel(canvasGo.transform);
        BuildPickupBanner(canvasGo.transform);
    }

    private void BuildActivePanel(Transform parent)
    {
        RectTransform panel = CreateRect("BuffPanel", parent);
        panel.anchorMin = new Vector2(0f, 1f);
        panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.sizeDelta = new Vector2(330f, 112f);
        panel.anchoredPosition = new Vector2(20f, -332f);

        activePanel = panel.gameObject;
        activeBackground = panel.gameObject.AddComponent<Image>();
        activeBackground.color = PanelColor;

        RectTransform accent = CreateRect("Accent", panel);
        accent.anchorMin = new Vector2(0f, 0f);
        accent.anchorMax = new Vector2(0f, 1f);
        accent.pivot = new Vector2(0f, 0.5f);
        accent.sizeDelta = new Vector2(5f, 0f);

        activeAccent = accent.gameObject.AddComponent<Image>();
        activeAccent.color = Color.white;

        RectTransform titleRect = CreateRect("Title", panel);
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        titleRect.sizeDelta = new Vector2(-70f, 28f);
        titleRect.anchoredPosition = new Vector2(16f, -8f);

        activeTitle = titleRect.gameObject.AddComponent<Text>();
        activeTitle.font = uiFont;
        activeTitle.fontSize = 19;
        activeTitle.fontStyle = FontStyle.Bold;
        activeTitle.alignment = TextAnchor.MiddleLeft;
        activeTitle.color = Color.white;
        activeTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        activeTitle.verticalOverflow = VerticalWrapMode.Overflow;

        RectTransform timerRect = CreateRect("Timer", panel);
        timerRect.anchorMin = new Vector2(1f, 1f);
        timerRect.anchorMax = new Vector2(1f, 1f);
        timerRect.pivot = new Vector2(1f, 1f);
        timerRect.sizeDelta = new Vector2(64f, 28f);
        timerRect.anchoredPosition = new Vector2(-10f, -8f);

        activeTimer = timerRect.gameObject.AddComponent<Text>();
        activeTimer.font = uiFont;
        activeTimer.fontSize = 18;
        activeTimer.fontStyle = FontStyle.Bold;
        activeTimer.alignment = TextAnchor.MiddleRight;
        activeTimer.color = Color.white;
        activeTimer.horizontalOverflow = HorizontalWrapMode.Overflow;
        activeTimer.verticalOverflow = VerticalWrapMode.Overflow;

        RectTransform descriptionRect = CreateRect("Description", panel);
        descriptionRect.anchorMin = new Vector2(0f, 0f);
        descriptionRect.anchorMax = new Vector2(1f, 1f);
        descriptionRect.offsetMin = new Vector2(16f, 18f);
        descriptionRect.offsetMax = new Vector2(-12f, -38f);

        activeDescription = descriptionRect.gameObject.AddComponent<Text>();
        activeDescription.font = uiFont;
        activeDescription.fontSize = 14;
        activeDescription.alignment = TextAnchor.UpperLeft;
        activeDescription.color = new Color(0.9f, 0.94f, 1f, 0.92f);
        activeDescription.horizontalOverflow = HorizontalWrapMode.Wrap;
        activeDescription.verticalOverflow = VerticalWrapMode.Truncate;

        RectTransform barBackgroundRect = CreateRect("TimerBar", panel);
        barBackgroundRect.anchorMin = new Vector2(0f, 0f);
        barBackgroundRect.anchorMax = new Vector2(1f, 0f);
        barBackgroundRect.pivot = new Vector2(0.5f, 0f);
        barBackgroundRect.sizeDelta = new Vector2(-26f, 7f);
        barBackgroundRect.anchoredPosition = new Vector2(0f, 8f);

        Image barBackground = barBackgroundRect.gameObject.AddComponent<Image>();
        barBackground.color = new Color(0f, 0f, 0f, 0.55f);

        RectTransform fillRect = CreateRect("Fill", barBackgroundRect);
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = new Vector2(1f, 1f);
        fillRect.offsetMax = new Vector2(-1f, -1f);

        timerFill = fillRect.gameObject.AddComponent<Image>();
        timerFill.color = Color.white;
        timerFill.type = Image.Type.Filled;
        timerFill.fillMethod = Image.FillMethod.Horizontal;
        timerFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        timerFill.fillAmount = 1f;
    }

    private void BuildPickupBanner(Transform parent)
    {
        RectTransform banner = CreateRect("BuffPickup", parent);
        banner.anchorMin = new Vector2(0.5f, 1f);
        banner.anchorMax = new Vector2(0.5f, 1f);
        banner.pivot = new Vector2(0.5f, 1f);
        banner.sizeDelta = new Vector2(760f, 54f);
        banner.anchoredPosition = new Vector2(0f, -26f);

        Image background = banner.gameObject.AddComponent<Image>();
        background.color = new Color(0.05f, 0.06f, 0.08f, 0.88f);

        pickupGroup = banner.gameObject.AddComponent<CanvasGroup>();
        pickupGroup.alpha = 0f;
        pickupGroup.blocksRaycasts = false;
        pickupGroup.interactable = false;

        RectTransform textRect = CreateRect("Text", banner);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(18f, 0f);
        textRect.offsetMax = new Vector2(-18f, 0f);

        pickupText = textRect.gameObject.AddComponent<Text>();
        pickupText.font = uiFont;
        pickupText.fontSize = 22;
        pickupText.fontStyle = FontStyle.Bold;
        pickupText.alignment = TextAnchor.MiddleCenter;
        pickupText.color = Color.white;
        pickupText.supportRichText = true;
        pickupText.horizontalOverflow = HorizontalWrapMode.Overflow;
        pickupText.verticalOverflow = VerticalWrapMode.Overflow;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }
}
