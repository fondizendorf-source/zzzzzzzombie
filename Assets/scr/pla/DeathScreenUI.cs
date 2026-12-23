using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using YandexGames;

/// <summary>
/// Экран смерти. Создаёт UI полностью из кода, поэтому его не нужно
/// вручную собирать в сцене. Появляется по вызову DeathScreenUI.Show().
/// В WebGL предлагает необязательное rewarded-воскрешение.
/// </summary>
public class DeathScreenUI : MonoBehaviour
{
    private static DeathScreenUI instance;

    /// <summary>Игрок выбрал рестарт. true — сцена будет перезагружена.</summary>
    public static event Action<bool> Restarted;

    private Font uiFont;
    private bool adBusy;
    private bool restartNotified;
    private Button reviveButton;
    private Text reviveLabel;
    private Text hint;

    // HUD-группы, скрытые на время экрана смерти: иначе крупный заголовок
    // накладывается на панели оружия и ресурсов (требование Яндекса 1.10).
    // CanvasGroup, а не Canvas.enabled: часть HUD включает канвас в Update.
    private readonly List<CanvasGroup> hiddenHudGroups = new List<CanvasGroup>();

    public static bool IsVisible => instance != null && instance.gameObject.activeInHierarchy;

    public static void Show()
    {
        YandexAds.SetMenuBanner(true);

        if (instance != null)
        {
            instance.gameObject.SetActive(true);
            return;
        }

        GameObject holder = new GameObject("DeathScreenUI");
        instance = holder.AddComponent<DeathScreenUI>();
        instance.Build();
    }

    /// <summary>Скрывает экран без перезагрузки сцены (rewarded-воскрешение).</summary>
    public static void Hide()
    {
        YandexAds.SetMenuBanner(false);

        if (instance == null) return;

        DeathScreenUI screen = instance;
        instance = null;
        if (screen != null) Destroy(screen.gameObject);
    }

    private void Build()
    {
        EnsureEventSystem();
        uiFont = LoadFont();

        // --- Canvas ---
        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        HideGameplayHud(canvas);

        // --- Затемнение ---
        RectTransform overlayRect = CreateRect("Overlay", canvasGo.transform);
        Stretch(overlayRect);
        Image overlay = overlayRect.gameObject.AddComponent<Image>();
        overlay.color = new Color(0.35f, 0.02f, 0.02f, 0.82f);

        // --- Заголовок ---
        RectTransform titleRect = CreateRect("Title", canvasGo.transform);
        Center(titleRect, new Vector2(1200f, 180f), new Vector2(0f, 260f));
        Text title = titleRect.gameObject.AddComponent<Text>();
        title.font = uiFont;
        title.fontSize = 120;
        title.color = Color.white;
        title.alignment = TextAnchor.MiddleCenter;
        title.fontStyle = FontStyle.Bold;
        title.text = Localization.T("ТЫ ПОГИБ");

        // --- Подзаголовок ---
        RectTransform subRect = CreateRect("Subtitle", canvasGo.transform);
        Center(subRect, new Vector2(1200f, 170f), new Vector2(0f, 100f));
        Text subtitle = subRect.gameObject.AddComponent<Text>();
        subtitle.font = uiFont;
        subtitle.fontSize = 34;
        subtitle.color = new Color(1f, 0.88f, 0.88f);
        subtitle.alignment = TextAnchor.MiddleCenter;

        WaveManager waves = FindFirstObjectByType<WaveManager>();
        int wave = waves != null ? waves.CurrentWave : 0;
        int best = waves != null ? waves.BestWave : PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);

        subtitle.text = Localization.T("Зомби добрались до тебя\nВолна " + wave + "   •   Рекорд: " + best) +
                        (waves != null && waves.NewRecord
                            ? "\n" + Localization.T("НОВЫЙ РЕКОРД!")
                            : string.Empty);

        // --- Кнопка «Заново» ---
        bool canRevive = YandexAds.IsRewardedAvailable;
        float restartY = canRevive ? -95f : -150f;
        Button restartButton = CreateButton(canvasGo.transform, "RestartButton", Localization.T("Заново"),
            new Vector2(0f, restartY), new Vector2(460f, 100f), new Color(0.15f, 0.55f, 0.22f, 1f), Restart);
        restartButton.GetComponentInChildren<Text>().fontSize = 44;

        // --- Необязательное rewarded-воскрешение ---
        if (canRevive)
        {
            reviveButton = CreateButton(canvasGo.transform, "ReviveButton",
                YandexLocalization.Get("revive_button"),
                new Vector2(0f, -215f), new Vector2(640f, 96f), new Color(0.72f, 0.19f, 0.13f, 1f), OnReviveClicked);
            reviveLabel = reviveButton.GetComponentInChildren<Text>();
            reviveLabel.fontSize = 32;
        }

        // --- Подсказка про клавишу ---
        RectTransform hintRect = CreateRect("Hint", canvasGo.transform);
        Center(hintRect, new Vector2(1100f, 50f), new Vector2(0f, canRevive ? -300f : -250f));
        hint = hintRect.gameObject.AddComponent<Text>();
        hint.font = uiFont;
        hint.fontSize = 26;
        hint.color = new Color(1f, 1f, 1f, 0.7f);
        hint.alignment = TextAnchor.MiddleCenter;
        hint.text = Localization.T(MobileBuild.IsMobile ? "или нажми «Заново»" : "или нажми R");
    }

    private void OnReviveClicked()
    {
        if (adBusy) return;
        adBusy = true;

        if (reviveButton != null) reviveButton.interactable = false;
        if (reviveLabel != null) reviveLabel.text = YandexLocalization.Get("revive_loading");
        if (hint != null) hint.text = string.Empty;

        bool started = YandexAds.TryShowRewarded("revive", OnReviveRewarded, OnReviveFailed);
        if (!started) OnReviveFailed("unavailable");
    }

    private void OnReviveRewarded()
    {
        adBusy = false;
        YandexGamesManager.NotifyRewardedResult("revive", true);

        // Убираем зомби, оставшихся с волны, на которой игрок погиб.
        EnemyHealth[] zombies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        foreach (EnemyHealth zombie in zombies)
        {
            if (zombie != null) Destroy(zombie.gameObject);
        }

        PlayerHealth player = FindFirstObjectByType<PlayerHealth>();
        if (player != null) player.Revive(false);

        RestartSpawners();

        YandexSaveSystem.SaveNow("rewarded_revive", true);
        if (hint != null) hint.text = YandexLocalization.Get("revive_reward");
        Hide();
    }

    private void OnReviveFailed(string error)
    {
        adBusy = false;
        YandexGamesManager.NotifyRewardedResult("revive", false);

        if (reviveButton != null) reviveButton.interactable = true;
        if (reviveLabel != null) reviveLabel.text = YandexLocalization.Get("revive_button");
        if (hint != null) hint.text = YandexLocalization.Get("revive_failed");

        Debug.LogWarning("[DeathScreen] Rewarded revive failed: " + error);
    }

    private void Update()
    {
        if (adBusy) return;

        if (Input.GetKeyDown(KeyCode.R))
        {
            Restart();
        }
    }

    private void Restart()
    {
        if (adBusy) return;
        adBusy = true;

        YandexSaveSystem.SaveNow("death_restart", true);

        // Fullscreen ad only after a deliberate restart action. The game
        // restarts even if the ad fails to load.
        bool started = YandexAds.TryShowInterstitial("death_restart", shown =>
        {
            adBusy = false;
            YandexGamesManager.NotifyRestart(shown);
            RestartNow();
        });

        if (!started)
        {
            adBusy = false;
            YandexGamesManager.NotifyRestart(false);
            RestartNow();
        }
    }

    private void RestartNow()
    {
        NotifyRestarted(true);
        Time.timeScale = 1f;
        GameTime.ClearPauses();

        Scene current = SceneManager.GetActiveScene();

        // Полная перезагрузка сцены — если она добавлена в Build Settings
        try
        {
            if (current.buildIndex >= 0)
            {
                SceneManager.LoadScene(current.buildIndex);
                return;
            }

            SceneManager.LoadScene(current.name);
            return;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[DeathScreen] Перезагрузка сцены недоступна, выполняю мягкий ресет: " + e.Message);
        }

        SoftRestart();
    }

    /// <summary>
    /// Мягкий ресет: убираем зомби, лечим игрока и возвращаем его на старт,
    /// заново запускаем спавн. Не требует сцены в Build Settings.
    /// </summary>
    private void SoftRestart()
    {
        NotifyRestarted(false);
        GameTime.ClearPauses();
        UpgradeSystem.ResetRun();

        EnemyHealth[] zombies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        foreach (EnemyHealth zombie in zombies)
        {
            if (zombie != null) Destroy(zombie.gameObject);
        }

        PlayerHealth player = FindFirstObjectByType<PlayerHealth>();
        if (player != null)
        {
            player.Revive(true);
        }
        else
        {
            Debug.LogError("[DeathScreen] Не найден PlayerHealth — рестарт невозможен.");
        }

        RestartSpawners();
        YandexSaveSystem.SaveNow("soft_restart", true);
        Hide();
    }

    private static void RestartSpawners()
    {
        EnemySpawner[] spawners = FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None);
        foreach (EnemySpawner spawner in spawners)
        {
            if (spawner != null) spawner.StartSpawning();
        }
    }

    private void NotifyRestarted(bool reloadScene)
    {
        if (restartNotified) return;
        restartNotified = true;
        Restarted?.Invoke(reloadScene);
    }

    private void OnDestroy()
    {
        YandexAds.SetMenuBanner(false);

        foreach (CanvasGroup hudGroup in hiddenHudGroups)
        {
            if (hudGroup == null) continue;
            hudGroup.alpha = 1f;
            hudGroup.blocksRaycasts = true;
            hudGroup.interactable = true;
        }
        hiddenHudGroups.Clear();

        if (instance == this) instance = null;
    }

    /// <summary>
    /// Прячет HUD под экраном смерти, чтобы заголовок и кнопки не
    /// пересекались с панелями оружия и ресурсов. CanvasGroup надёжнее
    /// Canvas.enabled: некоторые HUD включают канвас каждый кадр.
    /// </summary>
    private void HideGameplayHud(Canvas deathCanvas)
    {
        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
        foreach (Canvas hudCanvas in canvases)
        {
            if (hudCanvas == null || hudCanvas == deathCanvas) continue;
            if (hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            if (hudCanvas.sortingOrder >= deathCanvas.sortingOrder) continue;

            CanvasGroup group = hudCanvas.GetComponent<CanvasGroup>();
            if (group == null) group = hudCanvas.gameObject.AddComponent<CanvasGroup>();

            // Уже скрытый HUD (например, панели оружия и ножей на телефоне)
            // не трогаем: иначе после рестарта он мигнёт на один кадр.
            if (group.alpha <= 0.01f) continue;

            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            hiddenHudGroups.Add(group);
        }
    }

    // ---------- вспомогательные методы ----------

    private Button CreateButton(Transform parent, string name, string label, Vector2 position,
        Vector2 size, Color color, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform buttonRect = CreateRect(name, parent);
        Center(buttonRect, size, position);

        Image buttonImage = buttonRect.gameObject.AddComponent<Image>();
        buttonImage.color = color;

        Button button = buttonRect.gameObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.85f, 1f, 0.85f);
        colors.pressedColor = new Color(0.7f, 0.9f, 0.7f);
        button.colors = colors;
        button.onClick.AddListener(onClick);

        RectTransform buttonTextRect = CreateRect("Label", buttonRect);
        Stretch(buttonTextRect);
        Text buttonText = buttonTextRect.gameObject.AddComponent<Text>();
        buttonText.font = uiFont;
        buttonText.fontSize = 36;
        buttonText.color = Color.white;
        buttonText.alignment = TextAnchor.MiddleCenter;
        buttonText.fontStyle = FontStyle.Bold;
        buttonText.text = label;
        return button;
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

    private static void Center(RectTransform rect, Vector2 size, Vector2 position)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;

        GameObject es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        UnityEngine.Object.DontDestroyOnLoad(es);
    }

    private static Font LoadFont()
    {
        return UIFont.Get();
    }
}
