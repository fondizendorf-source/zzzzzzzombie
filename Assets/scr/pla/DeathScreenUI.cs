using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>
/// Экран смерти. Создаёт UI полностью из кода, поэтому его не нужно
/// вручную собирать в сцене. Появляется по вызову DeathScreenUI.Show().
/// </summary>
public class DeathScreenUI : MonoBehaviour
{
    private static DeathScreenUI instance;

    private Font uiFont;

    public static void Show()
    {
        if (instance != null)
        {
            instance.gameObject.SetActive(true);
            return;
        }

        GameObject holder = new GameObject("DeathScreenUI");
        instance = holder.AddComponent<DeathScreenUI>();
        instance.Build();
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

        // --- Затемнение ---
        RectTransform overlayRect = CreateRect("Overlay", canvasGo.transform);
        Stretch(overlayRect);
        Image overlay = overlayRect.gameObject.AddComponent<Image>();
        overlay.color = new Color(0.35f, 0.02f, 0.02f, 0.78f);

        // --- Заголовок ---
        RectTransform titleRect = CreateRect("Title", canvasGo.transform);
        Center(titleRect, new Vector2(1200f, 220f), new Vector2(0f, 160f));
        Text title = titleRect.gameObject.AddComponent<Text>();
        title.font = uiFont;
        title.fontSize = 120;
        title.color = Color.white;
        title.alignment = TextAnchor.MiddleCenter;
        title.fontStyle = FontStyle.Bold;
        title.text = "ТЫ ПОГИБ";

        // --- Подзаголовок ---
        RectTransform subRect = CreateRect("Subtitle", canvasGo.transform);
        Center(subRect, new Vector2(1100f, 150f), new Vector2(0f, 20f));
        Text subtitle = subRect.gameObject.AddComponent<Text>();
        subtitle.font = uiFont;
        subtitle.fontSize = 34;
        subtitle.color = new Color(1f, 0.88f, 0.88f);
        subtitle.alignment = TextAnchor.MiddleCenter;

        WaveManager waves = FindFirstObjectByType<WaveManager>();
        int wave = waves != null ? waves.CurrentWave : 0;
        int best = waves != null ? waves.BestWave : PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);

        subtitle.text = "Зомби добрались до тебя\nВолна " + wave + "   •   Рекорд: " + best +
                        (waves != null && waves.NewRecord ? "\nНОВЫЙ РЕКОРД!" : string.Empty);

        // --- Кнопка «Заново» ---
        RectTransform buttonRect = CreateRect("RestartButton", canvasGo.transform);
        Center(buttonRect, new Vector2(460f, 110f), new Vector2(0f, -140f));
        Image buttonImage = buttonRect.gameObject.AddComponent<Image>();
        buttonImage.color = new Color(0.15f, 0.55f, 0.22f, 1f);

        Button button = buttonRect.gameObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.85f, 1f, 0.85f);
        colors.pressedColor = new Color(0.7f, 0.9f, 0.7f);
        button.colors = colors;
        button.onClick.AddListener(Restart);

        RectTransform buttonTextRect = CreateRect("Label", buttonRect);
        Stretch(buttonTextRect);
        Text buttonText = buttonTextRect.gameObject.AddComponent<Text>();
        buttonText.font = uiFont;
        buttonText.fontSize = 44;
        buttonText.color = Color.white;
        buttonText.alignment = TextAnchor.MiddleCenter;
        buttonText.fontStyle = FontStyle.Bold;
        buttonText.text = "Заново";

        // --- Подсказка про клавишу ---
        RectTransform hintRect = CreateRect("Hint", canvasGo.transform);
        Center(hintRect, new Vector2(900f, 60f), new Vector2(0f, -240f));
        Text hint = hintRect.gameObject.AddComponent<Text>();
        hint.font = uiFont;
        hint.fontSize = 26;
        hint.color = new Color(1f, 1f, 1f, 0.7f);
        hint.alignment = TextAnchor.MiddleCenter;
        hint.text = "или нажми R";
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.R))
        {
            Restart();
        }
    }

    private void Restart()
    {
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
            player.Revive();
        }
        else
        {
            Debug.LogError("[DeathScreen] Не найден PlayerHealth — рестарт невозможен.");
        }

        EnemySpawner[] spawners = FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None);
        foreach (EnemySpawner spawner in spawners)
        {
            if (spawner != null) spawner.StartSpawning();
        }

        Destroy(gameObject);
    }

    // ---------- вспомогательные методы ----------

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
        Object.DontDestroyOnLoad(es);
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
