using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using YandexGames;

/// <summary>
/// Модальное окно лидерборда. По умолчанию показывает рейтинг отдельного
/// бэкенда, а если он недоступен — официальный лидерборд Яндекс Игр.
/// Открывается из меню паузы, закрывается кнопкой или Esc.
/// </summary>
public static class LeaderboardUI
{
    private const int MaxRows = 10;
    private const int MaxNameLength = 24;

    private static GameObject root;
    private static Font uiFont;
    private static Text sourceText;
    private static Text statusText;
    private static Text meText;
    private static Button refreshButton;

    private static readonly GameObject[] rowObjects = new GameObject[MaxRows];
    private static readonly Text[] rankLabels = new Text[MaxRows];
    private static readonly Text[] nameLabels = new Text[MaxRows];
    private static readonly Text[] waveLabels = new Text[MaxRows];

    private static bool loading;
    private static int requestVersion;

    private static readonly Color OverlayColor = new Color(0.02f, 0.025f, 0.04f, 0.86f);
    private static readonly Color PanelColor = new Color(0.07f, 0.08f, 0.11f, 0.98f);
    private static readonly Color HeaderColor = new Color(0.62f, 0.68f, 0.78f);
    private static readonly Color GoldColor = new Color(1f, 0.85f, 0.45f);

    public static bool IsOpen => root != null && root.activeSelf;

    public static void Show()
    {
        EnsureBuilt();

        root.SetActive(true);
        root.transform.SetAsLastSibling();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        GameAudio.PlayClick();
        Load();
    }

    public static void Hide()
    {
        if (!IsOpen) return;

        requestVersion++;
        loading = false;
        root.SetActive(false);
        GameAudio.PlayClick();
    }

    // ------------------------------------------------------------------
    // Data
    // ------------------------------------------------------------------

    private static void Load()
    {
        if (loading) return;

        loading = true;
        ClearRows();
        if (meText != null) meText.text = string.Empty;
        SetStatus(Localization.T("Загрузка..."));
        if (refreshButton != null) refreshButton.interactable = false;

        int version = ++requestVersion;
        YandexLeaderboard.Fetch(MaxRows, result =>
        {
            if (version != requestVersion) return;

            loading = false;
            if (refreshButton != null) refreshButton.interactable = true;
            if (root == null || !root.activeSelf) return;

            Apply(result);
        });
    }

    private static void Apply(BackendLeaderboardResult result)
    {
        ClearRows();

        if (result == null || !result.Ok)
        {
            string error = result != null ? result.Error : string.Empty;
            if (error == "not_authorized" || error == "not_authenticated")
            {
                SetStatus(Localization.T("Войдите через Яндекс, чтобы увидеть общий рейтинг"));
            }
            else
            {
                SetStatus(Localization.T("Сервер недоступен"));
            }

            if (sourceText != null) sourceText.text = string.Empty;
            return;
        }

        if (sourceText != null)
        {
            sourceText.text = Localization.T(result.Source == "yandex" ? "Яндекс Игры" : "Сервер игры");
        }

        List<BackendLeaderboardEntry> entries = result.Entries;
        if (entries == null || entries.Count == 0)
        {
            SetStatus(Localization.T("Пока нет результатов"));
        }
        else
        {
            SetStatus(string.Empty);

            int count = Mathf.Min(entries.Count, MaxRows);
            for (int i = 0; i < count; i++)
            {
                BackendLeaderboardEntry entry = entries[i];
                if (entry == null) continue;

                rowObjects[i].SetActive(true);
                rankLabels[i].text = entry.Rank > 0 ? entry.Rank.ToString() : (i + 1).ToString();
                rankLabels[i].color = entry.IsMe ? GoldColor : Color.white;
                nameLabels[i].text = TrimName(entry.Name);
                nameLabels[i].color = entry.IsMe ? GoldColor : Color.white;
                waveLabels[i].text = entry.BestWave.ToString();
                waveLabels[i].color = entry.IsMe ? GoldColor : Color.white;
            }
        }

        if (meText != null)
        {
            if (result.Me != null && result.Me.Rank > 0)
            {
                meText.text = Localization.T("Ты: " + result.Me.Rank + "   •   " + result.Me.BestWave + " волн");
            }
            else
            {
                meText.text = string.Empty;
            }
        }
    }

    private static string TrimName(string value)
    {
        if (string.IsNullOrEmpty(value)) return "Player";

        value = value.Trim();
        if (value.Length <= MaxNameLength) return value;
        return value.Substring(0, MaxNameLength - 1) + "…";
    }

    private static void ClearRows()
    {
        for (int i = 0; i < MaxRows; i++)
        {
            if (rowObjects[i] != null) rowObjects[i].SetActive(false);
        }
    }

    private static void SetStatus(string text)
    {
        if (statusText == null) return;

        statusText.text = text;
        statusText.gameObject.SetActive(!string.IsNullOrEmpty(text));
    }

    // ------------------------------------------------------------------
    // UI
    // ------------------------------------------------------------------

    private static void EnsureBuilt()
    {
        if (root != null) return;

        uiFont = LoadFont();
        EnsureEventSystem();

        GameObject canvasGo = new GameObject("LeaderboardCanvas", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        Object.DontDestroyOnLoad(canvasGo);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 700;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        root = new GameObject("LeaderboardRoot", typeof(RectTransform));
        root.transform.SetParent(canvasGo.transform, false);
        Stretch(root.GetComponent<RectTransform>());

        RectTransform overlay = CreateRect("Overlay", root.transform);
        Stretch(overlay);
        overlay.gameObject.AddComponent<Image>().color = OverlayColor;

        RectTransform panel = CreateRect("Panel", root.transform);
        panel.anchorMin = new Vector2(0.5f, 0.5f);
        panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(980f, 880f);
        panel.anchoredPosition = Vector2.zero;
        panel.gameObject.AddComponent<Image>().color = PanelColor;

        Text title = CreateText("Title", panel, 58, FontStyle.Bold, Color.white);
        SetRect(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(900f, 68f));
        title.text = Localization.T("ЛИДЕРБОРД");

        sourceText = CreateText("Source", panel, 22, FontStyle.Normal, HeaderColor);
        SetRect(sourceText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -108f), new Vector2(900f, 30f));
        sourceText.text = string.Empty;

        BuildHeader(panel, new Vector2(0f, -156f));
        BuildRows(panel);

        statusText = CreateText("Status", panel, 28, FontStyle.Normal, new Color(0.85f, 0.88f, 0.94f));
        SetRect(statusText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(860f, 120f));
        statusText.text = string.Empty;
        statusText.gameObject.SetActive(false);

        meText = CreateText("Me", panel, 26, FontStyle.Bold, GoldColor);
        SetRect(meText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 104f), new Vector2(900f, 36f));
        meText.text = string.Empty;

        refreshButton = CreateButton(panel, "ОБНОВИТЬ", new Vector2(150f, 42f), new Vector2(260f, 64f),
            new Color(0.18f, 0.4f, 0.32f), Load);
        CreateButton(panel, "ЗАКРЫТЬ", new Vector2(-150f, 42f), new Vector2(260f, 64f),
            new Color(0.3f, 0.33f, 0.4f), Hide);

        root.SetActive(false);
    }

    private static void BuildHeader(RectTransform panel, Vector2 position)
    {
        GameObject header = new GameObject("Header", typeof(RectTransform));
        header.transform.SetParent(panel, false);

        RectTransform rect = header.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(900f, 34f);

        Text rank = CreateText("Rank", rect, 18, FontStyle.Bold, HeaderColor);
        SetRect(rank.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-410f, 0f), new Vector2(100f, 30f));
        rank.text = Localization.T("МЕСТО");

        Text name = CreateText("Player", rect, 18, FontStyle.Bold, HeaderColor);
        SetRect(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-260f, 0f), new Vector2(560f, 30f));
        name.alignment = TextAnchor.MiddleLeft;
        name.text = Localization.T("ИГРОК");

        Text waves = CreateText("Waves", rect, 18, FontStyle.Bold, HeaderColor);
        SetRect(waves.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(400f, 0f), new Vector2(100f, 30f));
        waves.alignment = TextAnchor.MiddleRight;
        waves.text = Localization.T("ВОЛНЫ");
    }

    private static void BuildRows(RectTransform panel)
    {
        for (int i = 0; i < MaxRows; i++)
        {
            GameObject row = new GameObject("Row" + i, typeof(RectTransform));
            row.transform.SetParent(panel, false);

            RectTransform rect = row.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(900f, 48f);
            rect.anchoredPosition = new Vector2(0f, 240f - i * 54f);

            Image background = row.AddComponent<Image>();
            background.color = new Color(1f, 1f, 1f, i % 2 == 0 ? 0.045f : 0.02f);

            Text rank = CreateText("Rank", rect, 26, FontStyle.Bold, Color.white);
            SetRect(rank.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-410f, 0f), new Vector2(100f, 44f));
            rank.text = string.Empty;

            Text playerName = CreateText("Player", rect, 26, FontStyle.Normal, Color.white);
            SetRect(playerName.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-260f, 0f), new Vector2(560f, 44f));
            playerName.alignment = TextAnchor.MiddleLeft;
            playerName.horizontalOverflow = HorizontalWrapMode.Overflow;
            playerName.text = string.Empty;

            Text waves = CreateText("Waves", rect, 26, FontStyle.Bold, Color.white);
            SetRect(waves.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(400f, 0f), new Vector2(100f, 44f));
            waves.alignment = TextAnchor.MiddleRight;
            waves.text = string.Empty;

            rowObjects[i] = row;
            rankLabels[i] = rank;
            nameLabels[i] = playerName;
            waveLabels[i] = waves;
            row.SetActive(false);
        }
    }

    private static Button CreateButton(Transform parent, string label, Vector2 position, Vector2 size,
        Color color, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rect = CreateRect(label, parent);
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        Image background = rect.gameObject.AddComponent<Image>();
        background.color = color;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.onClick.AddListener(onClick);

        Text text = CreateText("Label", rect, 26, FontStyle.Bold, Color.white);
        Stretch(text.rectTransform);
        text.text = Localization.T(label);
        return button;
    }

    private static Text CreateText(string name, Transform parent, int size, FontStyle style, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        Text text = go.AddComponent<Text>();
        text.font = uiFont;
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
        if (EventSystem.current != null) return;

        GameObject holder = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        Object.DontDestroyOnLoad(holder);
    }

    private static Font LoadFont()
    {
        return UIFont.Get();
    }
}
