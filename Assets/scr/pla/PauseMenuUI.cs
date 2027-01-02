using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using YandexGames;

/// <summary>
/// Меню паузы по Esc: продолжить, громкость, чувствительность камеры, рестарт,
/// лидерборд и выход из игры. Пока открыто, игра полностью стоит, курсор свободен,
/// ввод игрока заблокирован. В WebGL кнопка выхода скрыта по рекомендации Яндекса.
/// </summary>
[DefaultExecutionOrder(-200)]
public class PauseMenuUI : MonoBehaviour
{
    private const string SensitivityKey = "MouseSensitivity";
    private const string ResolutionIndexKey = "DisplayResolutionIndex";
    private const string FullscreenModeKey = "DisplayFullscreenMode";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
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
    private Text hintText;
    private Text resolutionValue;
    private Text modeValue;
    private Text layoutValue;
    private Text layoutHint;
    private Button rewardedButton;
    private Button leaderboardButton;
    private Button quitButton;
    private bool rewardedBusy;
    private bool restartBusy;

    private static readonly Vector2Int[] ResolutionOptions =
    {
        new Vector2Int(1280, 720),
        new Vector2Int(1366, 768),
        new Vector2Int(1600, 900),
        new Vector2Int(1920, 1080),
        new Vector2Int(2560, 1440)
    };

    private static readonly Color OverlayColor = new Color(0.02f, 0.025f, 0.04f, 0.8f);
    private static readonly Color PanelColor = new Color(0.07f, 0.08f, 0.11f, 0.97f);

    public static bool IsOpen => instance != null && instance.isOpen;

    /// <summary>Открывает паузу по экранной кнопке (мобильная сборка).</summary>
    public static void Show()
    {
        if (instance == null || instance.isOpen) return;
        if (YandexAds.IsShowing || instance.restartBusy) return;
        if (UpgradeUI.IsOpen || LeaderboardUI.IsOpen) return;

        PlayerHealth player = Object.FindFirstObjectByType<PlayerHealth>();
        if (player != null && player.IsDead) return;
        if (BuildManager.Instance != null && BuildManager.Instance.IsPlacing) return;
        if (BuildRadialMenu.IsOpen) return;

        instance.Open();
    }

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
        ApplySavedDisplaySettings();
    }

    private void OnDestroy()
    {
        YandexAds.SetMenuBanner(false);
        if (isOpen) GameTime.Resume(this);
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (YandexAds.IsShowing || restartBusy) return;

        // Круговое меню построек само держит паузу и закрывается по Esc.
        // Не даём тому же нажатию открыть меню паузы поверх него.
        if (!isOpen && (GameTime.IsPaused ||
                        BuildRadialMenu.IsOpen ||
                        BuildRadialMenu.ClosedThisFrame)) return;

        // Лидерборд — отдельное модальное окно поверх паузы.
        if (LeaderboardUI.IsOpen)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) LeaderboardUI.Hide();
            return;
        }

        // Быстрый выход из меню паузы с клавиатуры (в вебе выхода нет).
        if (isOpen && Input.GetKeyDown(KeyCode.F10) && !IsWebGL())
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

    private static bool IsWebGL()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return true;
#else
        return Application.platform == RuntimePlatform.WebGLPlayer && !Application.isEditor;
#endif
    }

    private void Open()
    {
        if (root == null) Build();

        SyncControls();
        root.SetActive(true);
        isOpen = true;
        GameTime.Pause(this);
        YandexAds.SetMenuBanner(true);
        YandexSaveSystem.SaveNow("pause_open");

        bool canReward = YandexAds.IsRewardedAvailable;
        if (rewardedButton != null)
        {
            rewardedButton.gameObject.SetActive(canReward);
            rewardedButton.interactable = true;
            Text rewardLabel = rewardedButton.GetComponentInChildren<Text>(true);
            if (rewardLabel != null) rewardLabel.text = Localization.T("РЕКЛАМА: РЕМОНТ И ЛЕЧЕНИЕ");
        }
        if (leaderboardButton != null && MobileBuild.IsMobile)
        {
            // Без rewarded-кнопки «Лидерборд» на телефоне встаёт по центру.
            RectTransform rect = leaderboardButton.GetComponent<RectTransform>();
            Vector2 pos = rect.anchoredPosition;
            pos.x = canReward ? -155f : 0f;
            rect.anchoredPosition = pos;
        }
        if (hintText != null)
        {
            if (MobileBuild.IsMobile)
            {
                hintText.text = Localization.T("Нажми «Продолжить», чтобы вернуться");
            }
            else
            {
                hintText.text = IsWebGL()
                    ? Localization.T("Esc — продолжить игру")
                    : Localization.T("Esc — продолжить игру   •   F10 — выйти");
            }
        }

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
        YandexAds.SetMenuBanner(false);
        YandexSaveSystem.SaveNow("pause_close");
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
            int best = WaveManager.Instance != null
                ? WaveManager.Instance.BestWave
                : YandexSaveSystem.BestWave;
            int wave = WaveManager.Instance != null ? WaveManager.Instance.CurrentWave : 0;
            recordText.text = Localization.T("Волна: " + wave + "   •   Рекорд: " + best);
        }

        UpdateDisplayLabels();
        UpdateLayoutLabels();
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
        if (restartBusy) return;

        // Полная перезагрузка сцены уничтожит LanHostRuntime и WebSocket-сервер,
        // а автозапуск LAN после LoadScene не выполняется. В LAN-хосте рестарт не используем.
        if (LanMode.HostActive)
        {
            Debug.LogWarning("[LAN] Рестарт забега из меню отключён на LAN-хосте: перезапустите хост-приложение.");
            return;
        }

        restartBusy = true;

        YandexSaveSystem.SaveNow("pause_restart", true);

        bool started = YandexAds.TryShowInterstitial("pause_restart", shown =>
        {
            restartBusy = false;
            YandexGamesManager.NotifyRestart(shown);
            RestartNow();
        });

        if (!started)
        {
            restartBusy = false;
            YandexGamesManager.NotifyRestart(false);
            RestartNow();
        }
    }

    private void RestartNow()
    {
        Time.timeScale = 1f;
        GameTime.ClearPauses();
        UpgradeSystem.ResetRun();
        isOpen = false;
        YandexAds.SetMenuBanner(false);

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
            if (label != null && (label.text == "Выйти из игры" || label.text == Localization.T("Выйти из игры"))) return true;
        }

        return false;
    }
#endif

    private void QuitGame()
    {
        YandexSaveSystem.SaveNow("quit", true);
        YandexAds.SetMenuBanner(false);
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

        bool mobile = MobileBuild.IsMobile;

        RectTransform panel = CreateRect("Panel", root.transform);
        panel.anchorMin = new Vector2(0.5f, 0.5f);
        panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        // На телефоне панель компактнее по высоте, чтобы целиком помещаться
        // на экранах 20:9 и не обрезать нижнюю подсказку.
        panel.sizeDelta = mobile ? new Vector2(820f, 900f) : new Vector2(780f, 980f);
        panel.anchoredPosition = Vector2.zero;
        panel.gameObject.AddComponent<Image>().color = PanelColor;

        Text title = CreateText("Title", panel, 58, FontStyle.Bold, Color.white);
        SetRect(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, mobile ? -24f : -34f), new Vector2(600f, mobile ? 68f : 76f));
        title.text = Localization.T("ПАУЗА");

        recordText = CreateText("Record", panel, 24, FontStyle.Normal, new Color(0.82f, 0.87f, 0.94f));
        SetRect(recordText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, mobile ? -94f : -104f), new Vector2(600f, mobile ? 36f : 40f));

        volumeSlider = CreateSlider(panel, mobile ? 210f : 120f, "Громкость", 0f, 1f, GameAudio.MasterVolume, OnVolumeChanged, out volumeValue);
        sensitivitySlider = CreateSlider(panel, mobile ? 120f : 20f, "Чувствительность камеры", 0.8f, 7f, 2.8f, OnSensitivityChanged, out sensitivityValue);

        // На телефоне разрешение и режим экрана в WebGL не меняются,
        // поэтому вместо них — выбор раскладки экранного управления.
        if (mobile)
        {
            CreateLayoutRow(panel, 30f);
        }
        else
        {
            CreateDisplayRow(panel, -70f, "Разрешение", out resolutionValue, CycleResolution);
            CreateDisplayRow(panel, -130f, "Режим экрана", out modeValue, CycleFullscreenMode);
        }

        CreateButton(panel, "Продолжить", mobile ? -112f : -215f, new Color(0.18f, 0.55f, 0.28f), Close);
        CreateButton(panel, "Начать заново", mobile ? -196f : -295f, new Color(0.55f, 0.25f, 0.2f), Restart);

        float rowY = mobile ? -285f : -375f;
        rewardedButton = CreateButton(panel, "РЕКЛАМА: РЕМОНТ И ЛЕЧЕНИЕ", new Vector2(mobile ? 155f : 115f, rowY),
            mobile ? new Vector2(290f, 72f) : new Vector2(220f, 64f), new Color(0.55f, 0.38f, 0.12f), OnRewardedClicked, mobile ? 18 : 17);
        leaderboardButton = CreateButton(panel, "Лидерборд", new Vector2(mobile ? -155f : -115f, rowY),
            mobile ? new Vector2(290f, 72f) : new Vector2(220f, 64f), new Color(0.18f, 0.32f, 0.5f), LeaderboardUI.Show, mobile ? 28 : 24);

        quitButton = CreateButton(panel, "Выйти из игры", mobile ? -360f : -450f, new Color(0.34f, 0.2f, 0.2f), QuitGame);
        if (quitButton != null && IsWebGL()) quitButton.gameObject.SetActive(false);

        hintText = CreateText("Hint", panel, mobile ? 24 : 20, FontStyle.Normal, new Color(1f, 1f, 1f, 0.55f));
        SetRect(hintText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, mobile ? -420f : -485f), new Vector2(700f, 32f));
        hintText.text = MobileBuild.IsMobile
            ? Localization.T("Нажми «Продолжить», чтобы вернуться")
            : Localization.T("Esc — продолжить игру   •   F10 — выйти");

        root.SetActive(false);
    }

    private Slider CreateSlider(Transform parent, float y, string label, float min, float max, float value, UnityEngine.Events.UnityAction<float> onChanged, out Text valueText)
    {
        bool mobile = MobileBuild.IsMobile;
        int labelSize = mobile ? 27 : 24;
        // На телефоне подпись поднята выше: белый ползунок высокий и иначе
        // перекрывал бы последние буквы подписи.
        float labelOffsetY = mobile ? 46f : 28f;

        Text labelText = CreateText("Label", parent, labelSize, FontStyle.Bold, new Color(0.9f, 0.93f, 0.98f));
        labelText.raycastTarget = false;
        SetRect(labelText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(mobile ? -70f : -240f, y + labelOffsetY), new Vector2(mobile ? 380f : 400f, 34f));
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.text = Localization.T(label);

        valueText = CreateText("Value", parent, labelSize, FontStyle.Normal, new Color(1f, 0.85f, 0.45f));
        valueText.raycastTarget = false;
        SetRect(valueText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(mobile ? 210f : 250f, y + labelOffsetY), new Vector2(mobile ? 100f : 120f, 34f));
        valueText.alignment = TextAnchor.MiddleRight;

        RectTransform sliderRect = CreateRect("Slider", parent);
        sliderRect.anchorMin = new Vector2(0.5f, 0.5f);
        sliderRect.anchorMax = new Vector2(0.5f, 0.5f);
        sliderRect.pivot = new Vector2(0.5f, 0.5f);
        // На телефоне выше невидимая зона касания, чтобы ползунок было
        // удобно тянуть пальцем; видимая дорожка остаётся тонкой.
        sliderRect.sizeDelta = new Vector2(520f, mobile ? 56f : 18f);
        sliderRect.anchoredPosition = new Vector2(0f, y);

        Image background = sliderRect.gameObject.AddComponent<Image>();
        background.color = new Color(0.16f, 0.18f, 0.23f, 1f);

        RectTransform trackParent = sliderRect;
        if (mobile)
        {
            background.color = new Color(0f, 0f, 0f, 0f);
            RectTransform track = CreateRect("Track", sliderRect);
            track.anchorMin = new Vector2(0f, 0.5f);
            track.anchorMax = new Vector2(1f, 0.5f);
            track.pivot = new Vector2(0.5f, 0.5f);
            track.sizeDelta = new Vector2(0f, 22f);
            track.anchoredPosition = Vector2.zero;
            Image trackImage = track.gameObject.AddComponent<Image>();
            trackImage.color = new Color(0.16f, 0.18f, 0.23f, 1f);
            trackImage.raycastTarget = false;
            trackParent = track;
        }

        Slider slider = sliderRect.gameObject.AddComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = Mathf.Clamp(value, min, max);
        slider.transition = Selectable.Transition.None;
        slider.navigation = new Navigation { mode = Navigation.Mode.None };

        RectTransform fillArea = CreateRect("Fill Area", trackParent);
        Stretch(fillArea);
        RectTransform fill = CreateRect("Fill", fillArea);
        Stretch(fill);
        Image fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = new Color(0.35f, 0.75f, 0.45f, 1f);
        if (mobile) fillImage.raycastTarget = false;

        RectTransform handleArea = CreateRect("Handle Slide Area", trackParent);
        Stretch(handleArea);
        RectTransform handle = CreateRect("Handle", handleArea);
        handle.sizeDelta = new Vector2(mobile ? 34f : 26f, mobile ? 44f : 42f);
        Image handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.color = Color.white;
        if (mobile) handleImage.raycastTarget = false;

        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.onValueChanged.AddListener(onChanged);

        return slider;
    }

    private Button CreateButton(Transform parent, string label, float y, Color color, UnityEngine.Events.UnityAction onClick)
    {
        return CreateButton(parent, label, new Vector2(0f, y), new Vector2(420f, 74f), color, onClick, 30);
    }

    private Button CreateButton(Transform parent, string label, Vector2 position, Vector2 size, Color color,
        UnityEngine.Events.UnityAction onClick, int fontSize)
    {
        RectTransform rect = CreateRect(label, parent);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        Image background = rect.gameObject.AddComponent<Image>();
        background.color = color;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.onClick.AddListener(onClick);

        Text text = CreateText("Label", rect, fontSize, FontStyle.Bold, Color.white);
        Stretch(text.rectTransform);
        text.text = Localization.T(label);
        return button;
    }

    private void OnRewardedClicked()
    {
        if (rewardedBusy) return;

        rewardedBusy = true;
        if (rewardedButton != null) rewardedButton.interactable = false;
        Text label = rewardedButton != null ? rewardedButton.GetComponentInChildren<Text>() : null;
        if (label != null) label.text = YandexLocalization.Get("restart_ad");

        bool started = YandexAds.TryShowRewarded("pause_bonus", OnRewarded, OnRewardedFailed);
        if (!started) OnRewardedFailed("unavailable");
    }

    private void OnRewarded()
    {
        rewardedBusy = false;
        YandexGamesManager.NotifyRewardedResult("pause_bonus", true);

        // Награда за рекламу — только бесплатный ремонт построек и лечение игрока.
        UpgradeUI.ApplyFreeRepairAndHeal();
        GameAudio.PlayUpgrade();
        YandexSaveSystem.SaveNow("pause_rewarded", true);

        Text label = rewardedButton != null ? rewardedButton.GetComponentInChildren<Text>(true) : null;
        if (label != null) label.text = Localization.T("РЕМОНТ И ЛЕЧЕНИЕ ПОЛУЧЕНЫ");
        if (recordText != null) SyncControls();
    }

    private void OnRewardedFailed(string error)
    {
        rewardedBusy = false;
        YandexGamesManager.NotifyRewardedResult("pause_bonus", false);
        if (rewardedButton != null) rewardedButton.interactable = true;

        Text label = rewardedButton != null ? rewardedButton.GetComponentInChildren<Text>(true) : null;
        if (label != null) label.text = Localization.T("РЕКЛАМА: РЕМОНТ И ЛЕЧЕНИЕ");

        Debug.LogWarning("[PauseMenu] Rewarded bonus failed: " + error);
    }

#if UNITY_EDITOR
    public void ApplyRewardedForTests()
    {
        OnRewarded();
    }
#endif

    private void CreateLayoutRow(Transform parent, float y)
    {
        Text labelText = CreateText("LayoutLabel", parent, 26, FontStyle.Bold, new Color(0.9f, 0.93f, 0.98f));
        SetRect(labelText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-150f, y), new Vector2(320f, 40f));
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.text = Localization.T("Раскладка управления");

        RectTransform buttonRect = CreateRect("LayoutButton", parent);
        buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
        buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.pivot = new Vector2(0.5f, 0.5f);
        buttonRect.sizeDelta = new Vector2(310f, 58f);
        buttonRect.anchoredPosition = new Vector2(165f, y);

        Image bg = buttonRect.gameObject.AddComponent<Image>();
        bg.color = new Color(0.16f, 0.18f, 0.23f, 1f);
        Button btn = buttonRect.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(CycleControlLayout);

        layoutValue = CreateText("Value", buttonRect, 26, FontStyle.Bold, new Color(1f, 0.85f, 0.45f));
        Stretch(layoutValue.rectTransform);
        layoutValue.text = "";

        layoutHint = CreateText("LayoutHint", parent, 20, FontStyle.Normal, new Color(0.78f, 0.83f, 0.9f, 0.9f));
        SetRect(layoutHint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, y - 52f), new Vector2(720f, 34f));
        layoutHint.text = "";

        UpdateLayoutLabels();
    }

    private void CycleControlLayout()
    {
        MobileControlLayout.Cycle();
        UpdateLayoutLabels();
        GameAudio.PlayClick();
    }

    private void UpdateLayoutLabels()
    {
        if (layoutValue != null)
        {
            layoutValue.text = MobileControlLayout.GetDisplayName(MobileControlLayout.Current);
        }
        if (layoutHint != null)
        {
            layoutHint.text = MobileControlLayout.GetDescription(MobileControlLayout.Current);
        }
    }

    private void CreateDisplayRow(Transform parent, float y, string label, out Text valueText, UnityEngine.Events.UnityAction onClick)
    {
        Text labelText = CreateText("Label", parent, 24, FontStyle.Bold, new Color(0.9f, 0.93f, 0.98f));
        SetRect(labelText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-210f, y), new Vector2(260f, 34f));
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.text = Localization.T(label);

        RectTransform buttonRect = CreateRect(label + "Button", parent);
        buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
        buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.pivot = new Vector2(0.5f, 0.5f);
        buttonRect.sizeDelta = new Vector2(300f, 44f);
        buttonRect.anchoredPosition = new Vector2(150f, y);

        Image bg = buttonRect.gameObject.AddComponent<Image>();
        bg.color = new Color(0.16f, 0.18f, 0.23f, 1f);
        Button btn = buttonRect.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(onClick);

        valueText = CreateText("Value", buttonRect, 22, FontStyle.Normal, new Color(1f, 0.85f, 0.45f));
        Stretch(valueText.rectTransform);
        valueText.text = "";
    }

    private void UpdateDisplayLabels()
    {
        if (resolutionValue != null)
        {
            Vector2Int r = GetCurrentResolution();
            resolutionValue.text = r.x + " x " + r.y;
        }

        if (modeValue != null)
        {
            modeValue.text = GetFullscreenModeLabel(GetCurrentFullscreenMode());
        }
    }

    private static Vector2Int GetCurrentResolution()
    {
        int idx = GetSavedResolutionIndex();
        if (idx >= 0 && idx < ResolutionOptions.Length) return ResolutionOptions[idx];
        return new Vector2Int(Screen.width, Screen.height);
    }

    private static int GetSavedResolutionIndex()
    {
        int saved = PlayerPrefs.GetInt(ResolutionIndexKey, -1);
        if (saved >= 0 && saved < ResolutionOptions.Length) return saved;

        // Try to match current screen size.
        for (int i = 0; i < ResolutionOptions.Length; i++)
        {
            if (ResolutionOptions[i].x == Screen.width && ResolutionOptions[i].y == Screen.height) return i;
        }

        // Default to 1920x1080 if present, else nearest.
        for (int i = 0; i < ResolutionOptions.Length; i++)
        {
            if (ResolutionOptions[i].x == 1920 && ResolutionOptions[i].y == 1080) return i;
        }
        return ResolutionOptions.Length - 1;
    }

    private static FullScreenMode GetCurrentFullscreenMode()
    {
        int saved = PlayerPrefs.GetInt(FullscreenModeKey, -1);
        if (saved == 0) return FullScreenMode.Windowed;
        if (saved == 1) return FullScreenMode.FullScreenWindow;
        if (saved == 2) return FullScreenMode.ExclusiveFullScreen;
        return Screen.fullScreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
    }

    private static string GetFullscreenModeLabel(FullScreenMode mode)
    {
        switch (mode)
        {
            case FullScreenMode.Windowed: return Localization.T("Оконный");
            case FullScreenMode.ExclusiveFullScreen: return Localization.T("Полный экран");
            case FullScreenMode.FullScreenWindow:
            default: return Localization.T("Безрамочный");
        }
    }

    private void CycleResolution()
    {
        if (IsWebGL()) return;
        int idx = GetSavedResolutionIndex();
        idx = (idx + 1) % ResolutionOptions.Length;
        PlayerPrefs.SetInt(ResolutionIndexKey, idx);
        PlayerPrefs.Save();
        ApplyDisplaySettings(ResolutionOptions[idx], GetCurrentFullscreenMode());
        UpdateDisplayLabels();
    }

    private void CycleFullscreenMode()
    {
        if (IsWebGL()) return;
        FullScreenMode mode = GetCurrentFullscreenMode();
        FullScreenMode next;
        switch (mode)
        {
            case FullScreenMode.Windowed: next = FullScreenMode.FullScreenWindow; break;
            case FullScreenMode.FullScreenWindow: next = FullScreenMode.ExclusiveFullScreen; break;
            default: next = FullScreenMode.Windowed; break;
        }

        int saved = next == FullScreenMode.Windowed ? 0 : (next == FullScreenMode.FullScreenWindow ? 1 : 2);
        PlayerPrefs.SetInt(FullscreenModeKey, saved);
        PlayerPrefs.Save();
        ApplyDisplaySettings(GetCurrentResolution(), next);
        UpdateDisplayLabels();
    }

    private static void ApplySavedDisplaySettings()
    {
        if (IsWebGL()) return;
        // Only apply if user has saved a preference; otherwise keep current.
        if (!PlayerPrefs.HasKey(ResolutionIndexKey) && !PlayerPrefs.HasKey(FullscreenModeKey)) return;

        Vector2Int r = GetCurrentResolution();
        FullScreenMode mode = GetCurrentFullscreenMode();
        ApplyDisplaySettings(r, mode);
    }

    private static void ApplyDisplaySettings(Vector2Int resolution, FullScreenMode mode)
    {
        if (IsWebGL()) return;
        Screen.SetResolution(Mathf.Max(640, resolution.x), Mathf.Max(360, resolution.y), mode);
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
        return UIFont.Get();
    }
}
