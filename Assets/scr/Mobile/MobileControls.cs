using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Экранное управление для мобильной WebGL-сборки: джойстик движения,
/// кнопки удара, ножа, постройки, смены оружия и паузы. Создаётся только
/// при сборке с символом YANDEX_MOBILE, поэтому ПК-версия не меняется.
/// </summary>
[DefaultExecutionOrder(-150)]
public class MobileControls : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (!MobileBuild.IsMobile) return;
        if (FindFirstObjectByType<MobileControls>() != null) return;

        GameObject holder = new GameObject("MobileControls");
        DontDestroyOnLoad(holder);
        holder.AddComponent<MobileControls>();
    }

    private static MobileControls instance;

    private static readonly Color PanelColor = new Color(0.065f, 0.075f, 0.105f, 0.97f);
    private static readonly Color DarkButton = new Color(0.12f, 0.14f, 0.19f, 0.92f);
    private static readonly Color GreenButton = new Color(0.18f, 0.5f, 0.27f, 0.92f);
    private static readonly Color RedButton = new Color(0.68f, 0.22f, 0.19f, 0.94f);
    private static readonly Color BlueButton = new Color(0.2f, 0.38f, 0.62f, 0.92f);
    private static readonly Color GrayButton = new Color(0.3f, 0.33f, 0.4f, 0.92f);

    private Font uiFont;
    private Sprite circleSprite;

    private Canvas lookCanvas;
    private Canvas controlsCanvas;
    private Canvas modalCanvas;
    private Canvas portraitCanvas;

    private RectTransform joystickRoot;
    private RectTransform attackButton;
    private RectTransform knifeButton;
    private Text knifeLabel;
    private RectTransform weaponButton;
    private Text weaponLabel;
    private RectTransform buildButton;
    private Text buildButtonLabel;
    private RectTransform rotateLeftButton;
    private RectTransform rotateRightButton;
    private RectTransform cancelButton;
    private Text placingHint;
    private RectTransform markButton;
    private Text markButtonLabel;
    private RectTransform selectButton;
    private Text selectButtonLabel;

    private GameObject weaponModal;
    private RectTransform weaponList;
    private Text weaponTitle;
    private bool weaponModalOpen;

    private GameObject portraitRoot;
    private bool portraitPaused;
    private GameObject modalPauseToken;

    private WeaponSystem weaponSystem;
    private BuildManager buildManager;
    private ThrowingKnifeSystem knifeSystem;

    private float hudRefreshTimer;
    private int lastLanguageVersion = -1;
    private bool lastPlacing;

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

        modalPauseToken = new GameObject("MobileModalPauseToken");
        modalPauseToken.transform.SetParent(transform, false);

        BuildUi();
        HideDesktopHud();
    }

    private void OnDestroy()
    {
        if (portraitPaused) GameTime.Resume(this);
        if (modalPauseToken != null) GameTime.Resume(modalPauseToken);
        if (instance == this) instance = null;
    }

    private void Update()
    {
        bool portrait = Screen.height > Screen.width;
        UpdatePortrait(portrait);
        if (portrait) return;

        ResolveReferences();

        if (GameTime.IsPaused) MobileInput.Reset();

        if (lastLanguageVersion != Localization.Version)
        {
            lastLanguageVersion = Localization.Version;
            ApplyLanguage();
        }

        hudRefreshTimer -= Time.unscaledDeltaTime;
        if (hudRefreshTimer <= 0f)
        {
            hudRefreshTimer = 1f;
            HideDesktopHud();
        }

        bool placing = buildManager != null && buildManager.IsPlacing;
        bool modal = weaponModalOpen || BuildRadialMenu.IsOpen;

        SetVisible(joystickRoot, !placing && !modal);
        SetVisible(buildButton, !placing && !modal);
        SetVisible(attackButton, !placing && !modal);
        SetVisible(knifeButton, !placing && !modal);
        SetVisible(markButton, !placing && !modal);
        SetVisible(selectButton, !placing && !modal);
        SetVisible(rotateLeftButton, placing);
        SetVisible(rotateRightButton, placing);
        SetVisible(cancelButton, placing);
        SetVisible(placingHint != null ? placingHint.rectTransform : null, placing);

        // Прогрессия оружия: ветка выбирается один раз на старте, дальше растут
        // только тиры (кнопка улучшения в WeaponHUD). Старый выбор базового
        // оружия из модального окна отключён, чтобы не обходить прогрессию.
        SetVisible(weaponButton, false);
        if (weaponModalOpen) CloseWeaponModal();

        if (placing != lastPlacing)
        {
            lastPlacing = placing;
            if (buildButtonLabel != null)
            {
                buildButtonLabel.text = Localization.T(placing ? "ОТМЕНА" : "СТРОИТЬ");
            }
        }

        if (knifeSystem != null && knifeLabel != null)
        {
            knifeLabel.text = Localization.T("НОЖ") + " ×" + knifeSystem.Knives;
        }

        if (weaponModalOpen && (weaponSystem == null || !weaponSystem.CanSelectWeapon))
        {
            CloseWeaponModal();
        }
    }

    private void UpdatePortrait(bool portrait)
    {
        if (portraitRoot == null) return;

        if (portrait)
        {
            if (!portraitRoot.activeSelf) portraitRoot.SetActive(true);

            if (!portraitPaused)
            {
                MobileInput.Reset();
                GameTime.Pause(this);
                portraitPaused = true;
            }
        }
        else
        {
            if (portraitRoot.activeSelf) portraitRoot.SetActive(false);

            if (portraitPaused)
            {
                portraitPaused = false;
                GameTime.Resume(this);
            }
        }
    }

    private void ResolveReferences()
    {
        if (buildManager == null) buildManager = BuildManager.Instance;
        if (buildManager == null) buildManager = FindFirstObjectByType<BuildManager>();
        if (weaponSystem == null) weaponSystem = FindFirstObjectByType<WeaponSystem>();
        if (knifeSystem == null) knifeSystem = FindFirstObjectByType<ThrowingKnifeSystem>();
    }

    // ==========================================================
    // Построение интерфейса
    // ==========================================================

    private void BuildUi()
    {
        EnsureEventSystem();

        lookCanvas = CreateCanvas("MobileLookCanvas", 50);
        RectTransform lookArea = CreateRect("LookArea", lookCanvas.transform);
        Stretch(lookArea);
        Image lookImage = lookArea.gameObject.AddComponent<Image>();
        lookImage.color = new Color(0f, 0f, 0f, 0f);
        lookImage.raycastTarget = true;
        lookArea.gameObject.AddComponent<MobileTouchArea>();

        controlsCanvas = CreateCanvas("MobileControlsCanvas", 350);
        BuildJoystick(controlsCanvas.transform);
        BuildActionButtons(controlsCanvas.transform);
        BuildPlacementButtons(controlsCanvas.transform);

        modalCanvas = CreateCanvas("MobileModalCanvas", 450);
        BuildWeaponModal(modalCanvas.transform);

        portraitCanvas = CreateCanvas("MobilePortraitCanvas", 5000);
        BuildPortrait(portraitCanvas.transform);
    }

    private void BuildJoystick(Transform parent)
    {
        joystickRoot = CreateRect("Joystick", parent);
        Place(joystickRoot, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f),
            new Vector2(300f, 300f), new Vector2(180f, 180f));

        Image baseImage = joystickRoot.gameObject.AddComponent<Image>();
        baseImage.sprite = GetCircleSprite();
        baseImage.color = new Color(1f, 1f, 1f, 0.12f);
        baseImage.raycastTarget = true;

        RectTransform knob = CreateRect("Knob", joystickRoot);
        Place(knob, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(130f, 130f), Vector2.zero);
        Image knobImage = knob.gameObject.AddComponent<Image>();
        knobImage.sprite = GetCircleSprite();
        knobImage.color = new Color(1f, 1f, 1f, 0.28f);
        knobImage.raycastTarget = false;

        MobileJoystick joystick = joystickRoot.gameObject.AddComponent<MobileJoystick>();
        joystick.knob = knob;
        joystick.radius = 105f;
    }

    private void BuildActionButtons(Transform parent)
    {
        attackButton = CreateHoldButton(parent, "AttackButton", new Vector2(230f, 230f),
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 24f),
            RedButton, "УДАР", 30,
            () => MobileInput.AttackHeld = true,
            () => MobileInput.AttackHeld = false);

        knifeButton = CreateHoldButton(parent, "KnifeButton", new Vector2(170f, 170f),
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 274f),
            new Color(0.28f, 0.4f, 0.55f, 0.92f), "НОЖ", 26,
            MobileInput.PressKnife,
            null);
        knifeLabel = knifeButton.GetComponentInChildren<Text>();

        Button weapon = CreateButton(parent, "WeaponButton", new Vector2(330f, 96f),
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 468f),
            BlueButton, "ОРУЖИЕ: ", 24, OpenWeaponModal);
        weaponButton = weapon.GetComponent<RectTransform>();
        weaponLabel = weapon.GetComponentInChildren<Text>();

        Button build = CreateButton(parent, "BuildButton", new Vector2(330f, 96f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 360f),
            GreenButton, "СТРОИТЬ", 26, OpenBuildMenu);
        buildButton = build.GetComponent<RectTransform>();
        buildButtonLabel = build.GetComponentInChildren<Text>();

        Button mark = CreateButton(parent, "MarkButton", new Vector2(160f, 64f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 466f),
            GrayButton, "МЕТКА", 22, MarkTarget);
        markButton = mark.GetComponent<RectTransform>();
        markButtonLabel = mark.GetComponentInChildren<Text>();

        Button select = CreateButton(parent, "SelectButton", new Vector2(160f, 64f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(200f, 466f),
            GrayButton, "ВЫБОР", 22, CycleBuildingSelection);
        selectButton = select.GetComponent<RectTransform>();
        selectButtonLabel = select.GetComponentInChildren<Text>();

        Button pause = CreateButton(parent, "PauseButton", new Vector2(120f, 120f),
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -30f),
            DarkButton, "II", 34, PauseMenuUI.Show);
        pause.GetComponent<Image>().sprite = GetCircleSprite();

        placingHint = CreateText(parent, "PlacingHint", "Нажми на землю, чтобы поставить",
            30, new Color(1f, 1f, 1f, 0.9f), TextAnchor.MiddleCenter);
        Place(placingHint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(1200f, 60f), new Vector2(0f, 176f));
        placingHint.raycastTarget = false;
        Outline placingOutline = placingHint.gameObject.AddComponent<Outline>();
        placingOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        placingOutline.effectDistance = new Vector2(2f, -2f);
    }

    private void BuildPlacementButtons(Transform parent)
    {
        Button left = CreateButton(parent, "RotateLeftButton", new Vector2(240f, 110f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 30f),
            GrayButton, "ВЛЕВО", 26, () => RotatePlacement(-1));
        rotateLeftButton = left.GetComponent<RectTransform>();

        Button right = CreateButton(parent, "RotateRightButton", new Vector2(240f, 110f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(290f, 30f),
            GrayButton, "ВПРАВО", 26, () => RotatePlacement(1));
        rotateRightButton = right.GetComponent<RectTransform>();

        Button cancel = CreateButton(parent, "CancelButton", new Vector2(240f, 110f),
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 30f),
            RedButton, "ОТМЕНА", 26, CancelPlacement);
        cancelButton = cancel.GetComponent<RectTransform>();

        rotateLeftButton.gameObject.SetActive(false);
        rotateRightButton.gameObject.SetActive(false);
        cancelButton.gameObject.SetActive(false);
        placingHint.gameObject.SetActive(false);
    }

    private void BuildWeaponModal(Transform parent)
    {
        weaponModal = CreateModal(parent, "WeaponModal", new Vector2(1000f, 900f),
            "ВЫБЕРИ ОРУЖИЕ", out weaponTitle, out weaponList, CloseWeaponModal);
        weaponModal.SetActive(false);
    }

    private void BuildPortrait(Transform parent)
    {
        RectTransform root = CreateRect("Portrait", parent);
        Stretch(root);
        Image background = root.gameObject.AddComponent<Image>();
        background.color = new Color(0.03f, 0.04f, 0.06f, 1f);
        background.raycastTarget = true;
        portraitRoot = root.gameObject;

        Text title = CreateText(root, "Title", "ПОВЕРНИ ТЕЛЕФОН", 64,
            Color.white, TextAnchor.MiddleCenter);
        title.fontStyle = FontStyle.Bold;
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(1200f, 180f), new Vector2(0f, 70f));

        Text subtitle = CreateText(root, "Subtitle", "Игра работает в горизонтальной ориентации",
            30, new Color(0.8f, 0.85f, 0.92f, 1f), TextAnchor.MiddleCenter);
        Place(subtitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(1200f, 120f), new Vector2(0f, -70f));

        portraitRoot.SetActive(false);
    }

    private GameObject CreateModal(Transform parent, string name, Vector2 size, string titleText,
        out Text title, out RectTransform content, Action onClose)
    {
        RectTransform root = CreateRect(name, parent);
        Stretch(root);

        Image overlay = root.gameObject.AddComponent<Image>();
        overlay.color = new Color(0.02f, 0.03f, 0.05f, 0.92f);
        overlay.raycastTarget = true;

        Button overlayButton = root.gameObject.AddComponent<Button>();
        overlayButton.transition = Selectable.Transition.None;
        overlayButton.onClick.AddListener(() => onClose());

        RectTransform panel = CreateRect("Panel", root);
        Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), size, Vector2.zero);
        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.color = PanelColor;
        panelImage.raycastTarget = true;

        title = CreateText(panel, "Title", titleText, 44, Color.white, TextAnchor.MiddleCenter);
        title.fontStyle = FontStyle.Bold;
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(size.x - 120f, 80f), new Vector2(0f, -34f));

        content = CreateRect("Content", panel);
        Place(content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(size.x - 100f, size.y - 220f), new Vector2(0f, -10f));

        Button close = CreateButton(panel, "CloseButton", new Vector2(300f, 84f),
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f),
            RedButton, "ЗАКРЫТЬ", 28, onClose);
        close.GetComponent<Image>().raycastTarget = true;

        return root.gameObject;
    }

    // ==========================================================
    // Модальные окна
    // ==========================================================

    private void OpenWeaponModal()
    {
        // Выбор базового оружия заменён прогрессией: ветка + тиры.
        if (weaponSystem == null || !weaponSystem.CanSelectWeapon || WeaponSystem.Active != null) return;

        MobileInput.Reset();
        weaponModalOpen = true;
        weaponModal.SetActive(true);
        RebuildWeaponRows();
        GameTime.Pause(modalPauseToken);
    }

    private void CloseWeaponModal()
    {
        if (!weaponModalOpen) return;

        weaponModalOpen = false;
        weaponModal.SetActive(false);
        GameTime.Resume(modalPauseToken);
    }

    private void RebuildWeaponRows()
    {
        ClearChildren(weaponList);
        if (weaponSystem == null) return;

        int count = weaponSystem.Weapons.Length;
        float rowHeight = 118f;
        float gap = 12f;
        float total = count * rowHeight + Mathf.Max(0, count - 1) * gap;

        for (int i = 0; i < count; i++)
        {
            int index = i;
            RectTransform row = CreateRect("Weapon" + i, weaponList);
            Place(row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(880f, rowHeight),
                new Vector2(0f, total / 2f - rowHeight / 2f - i * (rowHeight + gap)));

            Image background = row.gameObject.AddComponent<Image>();
            background.color = weaponSystem.CurrentIndex == i
                ? new Color(0.25f, 0.34f, 0.24f, 0.95f)
                : new Color(0.12f, 0.14f, 0.19f, 0.95f);

            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                if (weaponSystem.SelectWeapon(index)) CloseWeaponModal();
            });

            WeaponSystem.WeaponDefinition definition = weaponSystem.Weapons[i];
            string name = Localization.T(definition.displayName);
            string stats = definition.ranged
                ? Localization.T($"урон {weaponSystem.GetEffectiveDamage(i):0}") +
                  "   " + Localization.T("дальний бой") +
                  "   " + Localization.T("стрелы")
                : Localization.T(
                        $"урон {weaponSystem.GetEffectiveDamage(i):0}   радиус {weaponSystem.GetEffectiveRadius(i):0.0} м") +
                  "   " + Localization.T(weaponSystem.GetTargetsText(i));

            Text label = CreateText(row, "Label",
                $"{name}   <color={DamageTypeInfo.ColorHex(definition.damageType)}>{Localization.T(DamageTypeInfo.Name(definition.damageType))}</color>   {stats}",
                28, Color.white, TextAnchor.MiddleCenter);
            label.supportRichText = true;
            Stretch(label.rectTransform, 24f, 8f, 24f, 8f);
        }
    }

    private void OpenBuildMenu()
    {
        // Меню построек не ставит игру на паузу — бой продолжается.
        BuildRadialMenu.Show();
    }

    private void MarkTarget()
    {
        TargetMarkSystem.TryMarkFromAim();
    }

    private void CycleBuildingSelection()
    {
        if (buildManager == null) buildManager = BuildManager.Instance;
        if (buildManager == null) buildManager = FindFirstObjectByType<BuildManager>();
        if (buildManager != null) buildManager.CycleSelection();
    }

    // ==========================================================
    // Состояние и вспомогательные методы
    // ==========================================================

    private void RotatePlacement(int direction)
    {
        if (buildManager != null) buildManager.RotatePlacement(direction);
    }

    private void CancelPlacement()
    {
        if (buildManager != null) buildManager.CancelPlacement();
    }

    private void RefreshWeaponButtonLabel()
    {
        if (weaponLabel == null) return;

        string name = weaponSystem != null && weaponSystem.CurrentWeapon != null
            ? Localization.T(weaponSystem.CurrentWeapon.displayName)
            : string.Empty;

        weaponLabel.text = Localization.T("ОРУЖИЕ: ") + name;
    }

    private void ApplyLanguage()
    {
        RefreshWeaponButtonLabel();
        if (buildButtonLabel != null) buildButtonLabel.text = Localization.T("СТРОИТЬ");
        if (markButtonLabel != null) markButtonLabel.text = Localization.T("МЕТКА");
        if (selectButtonLabel != null) selectButtonLabel.text = Localization.T("ВЫБОР");

        if (weaponTitle != null) weaponTitle.text = Localization.T("ВЫБЕРИ ОРУЖИЕ");
        if (placingHint != null) placingHint.text = Localization.T("Нажми на землю, чтобы поставить");
    }

    private void HideDesktopHud()
    {
        HideHudCanvas<WeaponHUD>();
        HideHudCanvas<ThrowingKnifeHUD>();
    }

    private void HideHudCanvas<T>() where T : Component
    {
        T[] huds = FindObjectsByType<T>(FindObjectsSortMode.None);
        foreach (T hud in huds)
        {
            Canvas canvas = hud.GetComponentInChildren<Canvas>(true);
            if (canvas == null) continue;

            CanvasGroup group = canvas.GetComponent<CanvasGroup>();
            if (group == null) group = canvas.gameObject.AddComponent<CanvasGroup>();

            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
        }
    }

    private static void ClearChildren(RectTransform parent)
    {
        if (parent == null) return;

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Destroy(parent.GetChild(i).gameObject);
        }
    }

    private static void SetVisible(RectTransform rect, bool visible)
    {
        if (rect == null) return;
        if (rect.gameObject.activeSelf != visible) rect.gameObject.SetActive(visible);
    }

    private Canvas CreateCanvas(string name, int sortingOrder)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform, false);

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        return canvas;
    }

    private Button CreateButton(Transform parent, string name, Vector2 size,
        Vector2 anchor, Vector2 pivot, Vector2 position, Color color,
        string label, int fontSize, Action onClick)
    {
        RectTransform rect = CreateRect(name, parent);
        Place(rect, anchor, pivot, size, position);

        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = true;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        if (onClick != null) button.onClick.AddListener(() => onClick());

        Text text = CreateText(rect, "Label", label, fontSize, Color.white, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform, 8f, 6f, 8f, 6f);

        return button;
    }

    private RectTransform CreateHoldButton(Transform parent, string name, Vector2 size,
        Vector2 anchor, Vector2 pivot, Vector2 position, Color color, string label, int fontSize,
        Action onDown, Action onUp)
    {
        RectTransform rect = CreateRect(name, parent);
        Place(rect, anchor, pivot, size, position);

        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.sprite = GetCircleSprite();
        image.raycastTarget = true;

        MobileHoldButton hold = rect.gameObject.AddComponent<MobileHoldButton>();
        hold.onDown = onDown;
        hold.onUp = onUp;

        Text text = CreateText(rect, "Label", label, fontSize, Color.white, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform, 8f, 8f, 8f, 8f);

        return rect;
    }

    private Text CreateText(Transform parent, string name, string value, int size,
        Color color, TextAnchor alignment)
    {
        RectTransform rect = CreateRect(name, parent);

        Text text = rect.gameObject.AddComponent<Text>();
        text.font = uiFont;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.text = value;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        return text;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot,
        Vector2 size, Vector2 position)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    private static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f,
        float right = 0f, float top = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    private Sprite GetCircleSprite()
    {
        if (circleSprite != null) return circleSprite;

        const int size = 128;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "MobileCircle";
        texture.wrapMode = TextureWrapMode.Clamp;

        float center = size * 0.5f;
        Color clear = new Color(1f, 1f, 1f, 0f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - center;
                float dy = y + 0.5f - center;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(center - distance);
                texture.SetPixel(x, y, alpha <= 0f ? clear : new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        circleSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f), 100f);
        circleSprite.name = "MobileCircleSprite";
        return circleSprite;
    }

    private static Font LoadFont()
    {
        return UIFont.Get();
    }

    private static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;

        GameObject eventSystem = new GameObject("EventSystem",
            typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(eventSystem);
    }
}
