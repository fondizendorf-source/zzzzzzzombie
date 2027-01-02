using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Полоска здоровья игрока под панелью ресурсов: текущее HP, максимум
/// с учётом улучшений и цвет по уровню опасности. Создаётся кодом
/// и переживает перезагрузку сцены вместе с остальными HUD.
/// </summary>
public class PlayerHealthHUD : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        if (Object.FindFirstObjectByType<PlayerHealthHUD>() != null) return;

        GameObject holder = new GameObject("PlayerHealthHUD");
        holder.AddComponent<PlayerHealthHUD>();
    }

    private static PlayerHealthHUD instance;

    private Font uiFont;
    private Canvas canvas;
    private Image panelBackground;
    private Image barBackground;
    private Image fillImage;
    private Text titleText;
    private Text healthText;

    private PlayerHealth health;
    private int lastCurrent = int.MinValue;
    private int lastMax = int.MinValue;
    private int lastLanguageVersion = -1;
    private float flashUntil;
    private Color fillColor = HealthyColor;

    private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.78f);
    private static readonly Color HealthyColor = new Color(0.35f, 0.86f, 0.45f);
    private static readonly Color WarningColor = new Color(1f, 0.72f, 0.24f);
    private static readonly Color CriticalColor = new Color(0.96f, 0.28f, 0.26f);

    /// <summary>Текст здоровья для автотестов, например «150 / 150».</summary>
    public string HealthText => healthText != null ? healthText.text : string.Empty;

    /// <summary>Заполнение полоски от 0 до 1.</summary>
    public float FillAmount => fillImage != null ? fillImage.fillAmount : 0f;

    /// <summary>Полоска должна быть Filled и иметь спрайт, иначе fillAmount не режет изображение.</summary>
    public bool HasBarSprite =>
        fillImage != null && fillImage.sprite != null && fillImage.type == Image.Type.Filled;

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
        if (health == null)
        {
            health = Object.FindFirstObjectByType<PlayerHealth>();

            if (health != null)
            {
                lastCurrent = int.MinValue;
                lastMax = int.MinValue;
            }
        }

        if (health == null)
        {
            if (canvas != null) canvas.enabled = false;
            return;
        }

        if (canvas != null) canvas.enabled = true;

        if (lastLanguageVersion != Localization.Version)
        {
            lastLanguageVersion = Localization.Version;
            if (titleText != null) titleText.text = Localization.T("ЗДОРОВЬЕ");
        }

        int current = Mathf.Max(0, health.CurrentHealth);
        int max = Mathf.Max(1, health.EffectiveMaxHealth);

        if (current != lastCurrent || max != lastMax)
        {
            // Красная вспышка при потере здоровья, чтобы удар был заметен.
            if (lastCurrent != int.MinValue && current < lastCurrent)
            {
                flashUntil = Time.unscaledTime + 0.3f;
            }

            lastCurrent = current;
            lastMax = max;
            Refresh(current, max);
        }

        if (fillImage != null)
        {
            float ratio = lastMax > 0 ? (float)lastCurrent / lastMax : 0f;

            // На низком HP полоска пульсирует, а свежая потеря HP даёт вспышку.
            float pulse = ratio <= 0.3f ? Mathf.PingPong(Time.unscaledTime * 4f, 0.3f) : 0f;
            Color color = Color.Lerp(fillColor, Color.white, pulse);

            if (Time.unscaledTime < flashUntil) color = Color.white;
            fillImage.color = color;
        }

        if (healthText != null)
        {
            healthText.color = Color.Lerp(Color.white, fillColor, 0.55f);
        }
    }

    private void Refresh(int current, int max)
    {
        float ratio = Mathf.Clamp01((float)current / max);

        fillColor = ratio > 0.6f ? HealthyColor
                  : ratio > 0.3f ? WarningColor
                  : CriticalColor;

        if (fillImage != null)
        {
            fillImage.fillAmount = ratio;
            fillImage.color = fillColor;
        }

        if (healthText != null)
        {
            healthText.text = current + " / " + max;
            healthText.color = Color.Lerp(Color.white, fillColor, 0.55f);
        }

        if (titleText != null)
        {
            titleText.color = ratio <= 0.3f
                ? new Color(1f, 0.55f, 0.5f, 0.95f)
                : new Color(0.72f, 0.88f, 1f, 0.95f);
        }

        if (panelBackground != null)
        {
            panelBackground.color = ratio <= 0.3f
                ? new Color(0.16f, 0.06f, 0.07f, 0.82f)
                : PanelColor;
        }
    }

    private void Build()
    {
        GameObject canvasGo = new GameObject("Canvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);

        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 97;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        bool mobile = MobileBuild.IsMobile;

        RectTransform panel = CreateRect("HealthPanel", canvasGo.transform);
        panel.anchorMin = new Vector2(0f, 1f);
        panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.sizeDelta = mobile ? new Vector2(450f, 96f) : new Vector2(300f, 86f);
        // Встаёт сразу под панелью ресурсов (на ПК 300x200, на телефоне 560x236 от -20).
        panel.anchoredPosition = mobile ? new Vector2(20f, -266f) : new Vector2(20f, -232f);

        panelBackground = panel.gameObject.AddComponent<Image>();
        panelBackground.color = PanelColor;
        panelBackground.raycastTarget = false;

        RectTransform titleRect = CreateRect("Title", panel);
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(0f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        titleRect.sizeDelta = mobile ? new Vector2(250f, 32f) : new Vector2(170f, 24f);
        titleRect.anchoredPosition = mobile ? new Vector2(18f, -8f) : new Vector2(14f, -8f);

        titleText = titleRect.gameObject.AddComponent<Text>();
        titleText.font = uiFont;
        titleText.fontSize = mobile ? 22 : 15;
        titleText.fontStyle = FontStyle.Bold;
        titleText.alignment = TextAnchor.MiddleLeft;
        titleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        titleText.verticalOverflow = VerticalWrapMode.Overflow;
        titleText.raycastTarget = false;
        titleText.text = Localization.T("ЗДОРОВЬЕ");

        RectTransform valueRect = CreateRect("Value", panel);
        valueRect.anchorMin = new Vector2(1f, 1f);
        valueRect.anchorMax = new Vector2(1f, 1f);
        valueRect.pivot = new Vector2(1f, 1f);
        valueRect.sizeDelta = mobile ? new Vector2(190f, 32f) : new Vector2(150f, 24f);
        valueRect.anchoredPosition = mobile ? new Vector2(-18f, -8f) : new Vector2(-14f, -8f);

        healthText = valueRect.gameObject.AddComponent<Text>();
        healthText.font = uiFont;
        healthText.fontSize = mobile ? 24 : 18;
        healthText.fontStyle = FontStyle.Bold;
        healthText.alignment = TextAnchor.MiddleRight;
        healthText.horizontalOverflow = HorizontalWrapMode.Overflow;
        healthText.verticalOverflow = VerticalWrapMode.Overflow;
        healthText.raycastTarget = false;
        healthText.text = "0 / 0";

        RectTransform barRect = CreateRect("Bar", panel);
        barRect.anchorMin = new Vector2(0f, 1f);
        barRect.anchorMax = new Vector2(1f, 1f);
        barRect.pivot = new Vector2(0.5f, 1f);
        barRect.sizeDelta = mobile ? new Vector2(-36f, 34f) : new Vector2(-28f, 24f);
        barRect.anchoredPosition = mobile ? new Vector2(0f, -46f) : new Vector2(0f, -40f);

        barBackground = barRect.gameObject.AddComponent<Image>();
        barBackground.color = new Color(1f, 1f, 1f, 0.10f);
        barBackground.raycastTarget = false;

        RectTransform fillRect = CreateRect("Fill", barRect);
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = new Vector2(2f, 2f);
        fillRect.offsetMax = new Vector2(-2f, -2f);

        fillImage = fillRect.gameObject.AddComponent<Image>();
        fillImage.sprite = LoadBarSprite();
        fillImage.color = HealthyColor;
        fillImage.raycastTarget = false;
        fillImage.type = Image.Type.Filled;
        fillImage.fillMethod = Image.FillMethod.Horizontal;
        fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        fillImage.fillAmount = 1f;

        canvas.enabled = false;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    /// <summary>Простой белый спрайт: без него Image.Filled игнорирует fillAmount.</summary>
    private static Sprite LoadBarSprite()
    {
        Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        texture.hideFlags = HideFlags.HideAndDontSave;
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;

        Color32[] pixels = new Color32[16];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color32(255, 255, 255, 255);
        }

        texture.SetPixels32(pixels);
        texture.Apply();

        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f),
            new Vector2(0.5f, 0.5f), 100f);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static Font LoadFont()
    {
        return UIFont.Get();
    }
}
