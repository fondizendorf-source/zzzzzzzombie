using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>
/// Меню паузы по Esc: продолжить, громкость, чувствительность камеры, рестарт
/// и выход из игры. Пока открыто, игра полностью стоит, курсор свободен,
/// ввод игрока заблокирован.
/// </summary>
[DefaultExecutionOrder(-200)]
public class PauseMenuUI : MonoBehaviour
{
    private const string SensitivityKey = "MouseSensitivity";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Object.FindFirstObjectByType<PauseMenuUI>() != null) return;

        GameObject holder = new GameObject("PauseMenuUI");
        Object.DontDestroyOnLoad(holder);
        holder.AddComponent<PauseMenuUI>();
    }

    private static PauseMenuUI instance;

    private Font uiFont;
    private GameObject root;
    private bool isOpen;

    private Slider volumeSlider;
    private Slider sensitivitySlider;
    private Text volumeValue;
    private Text sensitivityValue;
    private Text recordText;

    private static readonly Color OverlayColor = new Color(0.02f, 0.025f, 0.04f, 0.8f);
    private static readonly Color PanelColor = new Color(0.07f, 0.08f, 0.11f, 0.97f);

    public static bool IsOpen => instance != null && instance.isOpen;

#if UNITY_EDITOR
    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public void ToggleForTests()
    {
        if (isOpen) Close();
        else Open();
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
        if (isOpen) GameTime.Resume(this);
        if (instance == this) instance = null;
    }

    private void Update()
    {
        // Быстрый выход из меню паузы с клавиатуры.
        if (isOpen && Input.GetKeyDown(KeyCode.F10))
        {
            QuitGame();
            return;
        }

        if (!Input.GetKeyDown(KeyCode.Escape)) return;

        if (UpgradeUI.IsOpen) return;

        PlayerHealth player = Object.FindFirstObjectByType<PlayerHealth>();
        if (!isOpen && player != null && player.IsDead) return;

        if (!isOpen && BuildManager.Instance != null && BuildManager.Instance.IsPlacing) return;

        if (isOpen) Close();
        else Open();
    }

    private void Open()
    {
        if (root == null) Build();

        SyncControls();
        root.SetActive(true);
        isOpen = true;
        GameTime.Pause(this);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        GameAudio.PlayClick();
    }

    private void Close()
    {
        if (!isOpen) return;

        isOpen = false;
        if (root != null) root.SetActive(false);
        GameTime.Resume(this);
        GameAudio.PlayClick();
    }

    private void SyncControls()
    {
        GameAudio.LoadVolume();

        if (volumeSlider != null)
        {
            volumeSlider.SetValueWithoutNotify(GameAudio.MasterVolume);
            UpdateVolumeLabel(GameAudio.MasterVolume);
        }

        CameraFollow camera = Object.FindFirstObjectByType<CameraFollow>();
        float sensitivity = PlayerPrefs.GetFloat(SensitivityKey, camera != null ? camera.MouseSensitivity : 2.8f);

        if (sensitivitySlider != null)
        {
            sensitivitySlider.SetValueWithoutNotify(sensitivity);
            UpdateSensitivityLabel(sensitivity);
        }

        if (recordText != null)
        {
            int best = PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);
            int wave = WaveManager.Instance != null ? WaveManager.Instance.CurrentWave : 0;
            recordText.text = "Волна: " + wave + "   •   Рекорд: " + best;
        }
    }

    private void OnVolumeChanged(float value)
    {
        GameAudio.SetMasterVolume(value);
        UpdateVolumeLabel(value);
    }

    private void UpdateVolumeLabel(float value)
    {
        if (volumeValue != null) volumeValue.text = Mathf.RoundToInt(value * 100f) + "%";
    }

    private void OnSensitivityChanged(float value)
    {
        CameraFollow camera = Object.FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.MouseSensitivity = value;

        PlayerPrefs.SetFloat(SensitivityKey, value);
        PlayerPrefs.Save();
        UpdateSensitivityLabel(value);
    }

    private void UpdateSensitivityLabel(float value)
    {
        if (sensitivityValue != null) sensitivityValue.text = value.ToString("0.0");
    }

    private void Restart()
    {
        Time.timeScale = 1f;
        GameTime.ClearPauses();
        UpgradeSystem.ResetRun();
        isOpen = false;

        Scene current = SceneManager.GetActiveScene();
        if (current.buildIndex >= 0) SceneManager.LoadScene(current.buildIndex);
        else SceneManager.LoadScene(current.name);
    }

#if UNITY_EDITOR
    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public void RestartForTests()
    {
        Restart();
    }

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public bool HasQuitButtonForTests()
    {
        if (root == null) Build();
        if (root == null) return false;

        foreach (Button button in root.GetComponentsInChildren<Button>(true))
        {
            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null && label.text == "Выйти из игры") return true;
        }

        return false;
    }
#endif

    private void QuitGame()
    {
        Time.timeScale = 1f;
        GameTime.ClearPauses();
        isOpen = false;
        GameAudio.PlayClick();

        Debug.Log("[PauseMenuUI] Выход из игры");

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ==========================================================
    // UI
    // ==========================================================

    private void Build()
    {
        EnsureEventSystem();

        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 600;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        root = new GameObject("PauseRoot", typeof(RectTransform));
        root.transform.SetParent(canvasGo.transform, false);
        Stretch(root.GetComponent<RectTransform>());

        RectTransform overlay = CreateRect("Overlay", root.transform);
        Stretch(overlay);
        overlay.gameObject.AddComponent<Image>().color = OverlayColor;

        RectTransform panel = CreateRect("Panel", root.transform);
        panel.anchorMin = new Vector2(0.5f, 0.5f);
        panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(780f, 840f);
        panel.anchoredPosition = Vector2.zero;
        panel.gameObject.AddComponent<Image>().color = PanelColor;

        Text title = CreateText("Title", panel, 58, FontStyle.Bold, Color.white);
        SetRect(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(600f, 76f));
        title.text = "ПАУЗА";

        recordText = CreateText("Record", panel, 24, FontStyle.Normal, new Color(0.82f, 0.87f, 0.94f));
        SetRect(recordText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -104f), new Vector2(600f, 40f));

        volumeSlider = CreateSlider(panel, 100f, "Громкость", 0f, 1f, GameAudio.MasterVolume, OnVolumeChanged, out volumeValue);
        sensitivitySlider = CreateSlider(panel, -10f, "Чувствительность камеры", 0.8f, 7f, 2.8f, OnSensitivityChanged, out sensitivityValue);

        CreateButton(panel, "Продолжить", -130f, new Color(0.18f, 0.55f, 0.28f), Close);
        CreateButton(panel, "Начать заново", -230f, new Color(0.55f, 0.25f, 0.2f), Restart);
        CreateButton(panel, "Выйти из игры", -330f, new Color(0.34f, 0.2f, 0.2f), QuitGame);

        Text hint = CreateText("Hint", panel, 20, FontStyle.Normal, new Color(1f, 1f, 1f, 0.55f));
        SetRect(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -395f), new Vector2(600f, 32f));
        hint.text = "Esc — продолжить игру   •   F10 — выйти";

        root.SetActive(false);
    }

    private Slider CreateSlider(Transform parent, float y, string label, float min, float max, float value, UnityEngine.Events.UnityAction<float> onChanged, out Text valueText)
    {
        Text labelText = CreateText("Label", parent, 24, FontStyle.Bold, new Color(0.9f, 0.93f, 0.98f));
        SetRect(labelText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-240f, y + 28f), new Vector2(400f, 34f));
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.text = label;

        valueText = CreateText("Value", parent, 24, FontStyle.Normal, new Color(1f, 0.85f, 0.45f));
        SetRect(valueText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(250f, y + 28f), new Vector2(120f, 34f));
        valueText.alignment = TextAnchor.MiddleRight;

        RectTransform sliderRect = CreateRect("Slider", parent);
        sliderRect.anchorMin = new Vector2(0.5f, 0.5f);
        sliderRect.anchorMax = new Vector2(0.5f, 0.5f);
        sliderRect.pivot = new Vector2(0.5f, 0.5f);
        sliderRect.sizeDelta = new Vector2(520f, 18f);
        sliderRect.anchoredPosition = new Vector2(0f, y);

        Image background = sliderRect.gameObject.AddComponent<Image>();
        background.color = new Color(0.16f, 0.18f, 0.23f, 1f);

        Slider slider = sliderRect.gameObject.AddComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = Mathf.Clamp(value, min, max);
        slider.transition = Selectable.Transition.None;
        slider.navigation = new Navigation { mode = Navigation.Mode.None };

        RectTransform fillArea = CreateRect("Fill Area", sliderRect);
        Stretch(fillArea);
        RectTransform fill = CreateRect("Fill", fillArea);
        Stretch(fill);
        Image fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = new Color(0.35f, 0.75f, 0.45f, 1f);

        RectTransform handleArea = CreateRect("Handle Slide Area", sliderRect);
        Stretch(handleArea);
        RectTransform handle = CreateRect("Handle", handleArea);
        handle.sizeDelta = new Vector2(26f, 42f);
        Image handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.color = Color.white;

        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.onValueChanged.AddListener(onChanged);

        return slider;
    }

    private void CreateButton(Transform parent, string label, float y, Color color, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rect = CreateRect(label, parent);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(420f, 74f);
        rect.anchoredPosition = new Vector2(0f, y);

        Image background = rect.gameObject.AddComponent<Image>();
        background.color = color;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.onClick.AddListener(onClick);

        Text text = CreateText("Label", rect, 30, FontStyle.Bold, Color.white);
        Stretch(text.rectTransform);
        text.text = label;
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
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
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
