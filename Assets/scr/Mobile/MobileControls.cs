using System;
using System.Collections.Generic;
using System.Text;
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
        if (LanMode.Client) return;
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
    private static readonly Color UpgradeGreen = new Color(0.16f, 0.56f, 0.27f, 0.95f);
    private static readonly Color MaxedBlue = new Color(0.2f, 0.42f, 0.68f, 0.92f);
    private static readonly Color ModalRowColor = new Color(0.10f, 0.11f, 0.14f, 0.9f);
    private static readonly Color ModalSelectedColor = new Color(0.16f, 0.48f, 0.24f, 0.95f);
    private static readonly Color ModalLockedColor = new Color(0.36f, 0.14f, 0.12f, 0.92f);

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
    private Image weaponButtonBackground;
    private Text weaponNameLabel;
    private Text weaponStateLabel;
    private RectTransform buildButton;
    private Text buildButtonLabel;
    private RectTransform rotateLeftButton;
    private RectTransform rotateRightButton;
    private RectTransform placeButton;
    private Text placeButtonLabel;
    private RectTransform cancelButton;
    private RectTransform aimReticle;
    private Text placingHint;
    private RectTransform markButton;
    private Text markButtonLabel;
    private RectTransform selectButton;
    private Text selectButtonLabel;
    private RectTransform pauseButton;
    private int lastLayout = -1;

    private GameObject weaponModal;
    private RectTransform weaponModalContent;
    private Text weaponTitle;
    private Text weaponNowText;
    private Text weaponNextText;
    private Text weaponCostText;
    private Text weaponReqText;
    private Text weaponPhaseText;
    private Image weaponNowBackground;
    private Image weaponNextBackground;
    private Image weaponCostBackground;
    private Image weaponReqBackground;
    private Image weaponPhaseBackground;
    private Button weaponUpgradeButton;
    private Image weaponUpgradeImage;
    private Text weaponUpgradeLabel;
    private Text weaponNoteText;
    private bool weaponModalOpen;
    private int lastWeaponSignature = int.MinValue;
    private int lastWeaponModalSignature = int.MinValue;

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
        lastLayout = MobileControlLayout.Current;
        ApplyLayout(lastLayout);
        HideDesktopHud();
    }

    private void OnDestroy()
    {
        if (portraitPaused) GameTime.Resume(this);
        if (modalPauseToken != null) GameTime.Resume(modalPauseToken);
        if (instance == this) instance = null;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) MobileInput.Reset();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) MobileInput.Reset();
    }

    private void Update()
    {
        bool portrait = Screen.height > Screen.width;
        UpdatePortrait(portrait);
        if (portrait) return;

        ResolveReferences();

        int layout = MobileControlLayout.Current;
        if (layout != lastLayout)
        {
            lastLayout = layout;
            ApplyLayout(layout);
        }

        if (GameTime.IsPaused) MobileInput.Reset();

        if (lastLanguageVersion != Localization.Version)
        {
            lastLanguageVersion = Localization.Version;
            ApplyLanguage();
            lastWeaponSignature = int.MinValue;
            lastWeaponModalSignature = int.MinValue;
            RefreshWeaponButton(true);
            if (weaponModalOpen) RefreshWeaponModal(true);
        }

        hudRefreshTimer -= Time.unscaledDeltaTime;
        if (hudRefreshTimer <= 0f)
        {
            hudRefreshTimer = 1f;
            HideDesktopHud();
        }

        bool placing = buildManager != null && buildManager.IsPlacing;
        bool modal = weaponModalOpen || BuildRadialMenu.IsOpen;
        bool branchPending = weaponSystem == null || weaponSystem.NeedsBranchChoice;

        SetVisible(joystickRoot, !placing && !modal);
        SetVisible(buildButton, !placing && !modal);
        SetVisible(attackButton, !placing && !modal);
        SetVisible(knifeButton, !placing && !modal);
        SetVisible(markButton, !placing && !modal);
        SetVisible(selectButton, !placing && !modal);
        // Кнопка оружия всегда на виду (кроме выбора ветки/режима стройки/модалок):
        // открывает окно улучшения тира. Пока ветка не выбрана — скрыта.
        SetVisible(weaponButton, !branchPending && !placing && !modal);
        SetVisible(rotateLeftButton, placing);
        SetVisible(rotateRightButton, placing);
        SetVisible(placeButton, placing);
        SetVisible(cancelButton, placing);
        SetVisible(placingHint != null ? placingHint.rectTransform : null, placing);
        bool rangedAim = (weaponSystem != null && weaponSystem.AttackStyle == PlayerAnimation.AttackStyle.Bow) ||
                         (knifeSystem != null && knifeSystem.Knives > 0);
        SetVisible(aimReticle, !placing && !modal && rangedAim);

        if (weaponModalOpen && (weaponSystem == null || weaponSystem.NeedsBranchChoice))
        {
            CloseWeaponModal();
        }

        if (weaponModalOpen) RefreshWeaponModal(false);
        else if (!branchPending) RefreshWeaponButton(false);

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
        BuildAimReticle(controlsCanvas.transform);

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

        // Кнопка оружия — под паузой в правом верхнем углу: две строки
        // (ветка + тир/статус улучшения). Зелёная, когда улучшение доступно.
        Button weapon = CreateButton(parent, "WeaponButton", new Vector2(320f, 132f),
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -162f),
            BlueButton, "", 26, OpenWeaponModal);
        weaponButton = weapon.GetComponent<RectTransform>();
        weaponButtonBackground = weapon.GetComponent<Image>();
        weaponNameLabel = weapon.GetComponentInChildren<Text>();
        weaponNameLabel.fontSize = 30;
        weaponNameLabel.fontStyle = FontStyle.Bold;
        weaponNameLabel.alignment = TextAnchor.MiddleCenter;
        weaponNameLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        Stretch(weaponNameLabel.rectTransform, 6f, 58f, 6f, 10f);

        weaponStateLabel = CreateText(weaponButton, "State", "", 20, Color.white, TextAnchor.MiddleCenter);
        weaponStateLabel.fontStyle = FontStyle.Bold;
        weaponStateLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        Stretch(weaponStateLabel.rectTransform, 4f, 12f, 4f, 78f);

        Button build = CreateButton(parent, "BuildButton", new Vector2(360f, 112f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 352f),
            GreenButton, "СТРОИТЬ", 28, OpenBuildMenu);
        buildButton = build.GetComponent<RectTransform>();
        buildButtonLabel = build.GetComponentInChildren<Text>();

        Button mark = CreateButton(parent, "MarkButton", new Vector2(200f, 80f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 476f),
            GrayButton, "МЕТКА", 26, MarkTarget);
        markButton = mark.GetComponent<RectTransform>();
        markButtonLabel = mark.GetComponentInChildren<Text>();

        Button select = CreateButton(parent, "SelectButton", new Vector2(200f, 80f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(242f, 476f),
            GrayButton, "ВЫБОР", 26, CycleBuildingSelection);
        selectButton = select.GetComponent<RectTransform>();
        selectButtonLabel = select.GetComponentInChildren<Text>();

        Button pause = CreateButton(parent, "PauseButton", new Vector2(120f, 120f),
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -30f),
            DarkButton, "II", 34, PauseMenuUI.Show);
        pause.GetComponent<Image>().sprite = GetCircleSprite();
        pauseButton = pause.GetComponent<RectTransform>();

        placingHint = CreateText(parent, "PlacingHint", "Тап — поставить • Перетащи призрак и нажми ПОСТАВИТЬ",
            32, new Color(1f, 1f, 1f, 0.9f), TextAnchor.MiddleCenter);
        Place(placingHint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(1300f, 64f), new Vector2(0f, 168f));
        placingHint.raycastTarget = false;
        Outline placingOutline = placingHint.gameObject.AddComponent<Outline>();
        placingOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        placingOutline.effectDistance = new Vector2(2f, -2f);
    }

    private void BuildPlacementButtons(Transform parent)
    {
        Button left = CreateButton(parent, "RotateLeftButton", new Vector2(260f, 112f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 30f),
            GrayButton, "ВЛЕВО", 28, () => RotatePlacement(-1));
        rotateLeftButton = left.GetComponent<RectTransform>();

        Button right = CreateButton(parent, "RotateRightButton", new Vector2(260f, 112f),
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(310f, 30f),
            GrayButton, "ВПРАВО", 28, () => RotatePlacement(1));
        rotateRightButton = right.GetComponent<RectTransform>();

        Button place = CreateButton(parent, "PlaceButton", new Vector2(260f, 112f),
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-590f, 30f),
            GreenButton, "ПОСТАВИТЬ", 28, ConfirmPlacement);
        placeButton = place.GetComponent<RectTransform>();
        placeButtonLabel = place.GetComponentInChildren<Text>();

        Button cancel = CreateButton(parent, "CancelButton", new Vector2(260f, 112f),
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 30f),
            RedButton, "ОТМЕНА", 28, CancelPlacement);
        cancelButton = cancel.GetComponent<RectTransform>();

        rotateLeftButton.gameObject.SetActive(false);
        rotateRightButton.gameObject.SetActive(false);
        placeButton.gameObject.SetActive(false);
        cancelButton.gameObject.SetActive(false);
        placingHint.gameObject.SetActive(false);
    }

    /// <summary>Центральный прицел совпадает с точкой, по которой рассчитываются стрелы и метательные ножи.</summary>
    private void BuildAimReticle(Transform parent)
    {
        RectTransform root = CreateRect("RangedAimReticle", parent);
        Place(root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(38f, 38f), Vector2.zero);
        aimReticle = root;

        Color reticleColor = new Color(1f, 1f, 1f, 0.9f);
        RectTransform horizontal = CreateRect("Horizontal", root);
        Place(horizontal, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(28f, 3f), Vector2.zero);
        Image horizontalImage = horizontal.gameObject.AddComponent<Image>();
        horizontalImage.color = reticleColor;
        horizontalImage.raycastTarget = false;

        RectTransform vertical = CreateRect("Vertical", root);
        Place(vertical, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(3f, 28f), Vector2.zero);
        Image verticalImage = vertical.gameObject.AddComponent<Image>();
        verticalImage.color = reticleColor;
        verticalImage.raycastTarget = false;

        RectTransform center = CreateRect("Center", root);
        Place(center, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(5f, 5f), Vector2.zero);
        Image centerImage = center.gameObject.AddComponent<Image>();
        centerImage.color = new Color(0.12f, 0.95f, 0.48f, 0.98f);
        centerImage.raycastTarget = false;

        root.gameObject.SetActive(false);
    }

    private void BuildWeaponModal(Transform parent)
    {
        weaponModal = CreateModal(parent, "WeaponModal", new Vector2(1360f, 880f),
            "ПРОКАЧКА ОРУЖИЯ", out weaponTitle, out weaponModalContent, CloseWeaponModal);

        weaponNowText = CreateWeaponModalRow(weaponModalContent, "NowRow", 4f, 66f, 34, true,
            out weaponNowBackground);
        weaponNextText = CreateWeaponModalRow(weaponModalContent, "NextRow", 78f, 48f, 30, false,
            out weaponNextBackground);
        weaponCostText = CreateWeaponModalRow(weaponModalContent, "CostRow", 132f, 46f, 27, false,
            out weaponCostBackground);
        weaponReqText = CreateWeaponModalRow(weaponModalContent, "ReqRow", 184f, 46f, 25, false,
            out weaponReqBackground);
        weaponPhaseText = CreateWeaponModalRow(weaponModalContent, "PhaseRow", 236f, 44f, 27, false,
            out weaponPhaseBackground);

        RectTransform upgradeRect = CreateRect("UpgradeButton", weaponModalContent);
        Place(upgradeRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(880f, 104f), new Vector2(0f, -296f));

        weaponUpgradeImage = upgradeRect.gameObject.AddComponent<Image>();
        weaponUpgradeImage.color = UpgradeGreen;
        weaponUpgradeImage.raycastTarget = true;

        weaponUpgradeButton = upgradeRect.gameObject.AddComponent<Button>();
        weaponUpgradeButton.targetGraphic = weaponUpgradeImage;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.92f, 0.98f, 0.92f, 1f);
        colors.pressedColor = new Color(0.75f, 0.85f, 0.75f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = Color.white;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        weaponUpgradeButton.colors = colors;
        Navigation navigation = weaponUpgradeButton.navigation;
        navigation.mode = Navigation.Mode.None;
        weaponUpgradeButton.navigation = navigation;
        weaponUpgradeButton.onClick.AddListener(OnWeaponUpgradeClicked);

        weaponUpgradeLabel = CreateText(upgradeRect, "Label", "УЛУЧШИТЬ", 36, Color.white, TextAnchor.MiddleCenter);
        weaponUpgradeLabel.fontStyle = FontStyle.Bold;
        Stretch(weaponUpgradeLabel.rectTransform, 16f, 8f, 16f, 8f);

        weaponNoteText = CreateText(weaponModalContent, "Note", "", 24,
            new Color(0.82f, 0.88f, 0.96f, 0.95f), TextAnchor.UpperCenter);
        weaponNoteText.supportRichText = true;
        Place(weaponNoteText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(1200f, 92f), new Vector2(0f, -416f));

        weaponModal.SetActive(false);
    }

    private Text CreateWeaponModalRow(RectTransform parent, string name, float top, float height,
        int fontSize, bool bold, out Image background)
    {
        RectTransform row = CreateRect(name, parent);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.sizeDelta = new Vector2(-40f, height);
        row.anchoredPosition = new Vector2(0f, -top);

        background = row.gameObject.AddComponent<Image>();
        background.color = ModalRowColor;
        background.raycastTarget = false;

        RectTransform labelRect = CreateRect("Label", row);
        Stretch(labelRect, 18f, 0f, 18f, 0f);

        Text label = labelRect.gameObject.AddComponent<Text>();
        label.font = uiFont;
        label.fontSize = fontSize;
        label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        label.alignment = TextAnchor.MiddleLeft;
        label.color = new Color(0.96f, 0.98f, 1f);
        label.supportRichText = true;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        return label;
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
            new Vector2(size.x - 100f, size.y - 230f), new Vector2(0f, -10f));

        Button close = CreateButton(panel, "CloseButton", new Vector2(380f, 88f),
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f),
            RedButton, "ЗАКРЫТЬ", 30, onClose);
        close.GetComponent<Image>().raycastTarget = true;

        return root.gameObject;
    }

    // ==========================================================
    // Модальные окна
    // ==========================================================

    private void OpenWeaponModal()
    {
        // Модальное окно прогрессии оружия: показывает текущий тир, следующий,
        // цену, требования и фазу; кнопка «УЛУЧШИТЬ» вызывает TryUpgradeTier().
        // На время чтения окно ставит игру на паузу.
        ResolveReferences();
        if (weaponSystem == null || weaponSystem.NeedsBranchChoice) return;
        if (weaponModalOpen) return;

        MobileInput.Reset();
        weaponModalOpen = true;
        lastWeaponModalSignature = int.MinValue;
        weaponModal.SetActive(true);
        RefreshWeaponModal(true);
        GameTime.Pause(modalPauseToken);
    }

    private void CloseWeaponModal()
    {
        if (!weaponModalOpen) return;

        weaponModalOpen = false;
        weaponModal.SetActive(false);
        GameTime.Resume(modalPauseToken);
    }

    private void OnWeaponUpgradeClicked()
    {
        if (weaponSystem == null) return;

        if (weaponSystem.TryUpgradeTier())
        {
            lastWeaponModalSignature = int.MinValue;
            lastWeaponSignature = int.MinValue;
            RefreshWeaponModal(true);
            RefreshWeaponButton(true);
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
    // Раскладка управления
    // ==========================================================

    /// <summary>
    /// Расставляет экранные кнопки под выбранную в настройках раскладку.
    /// Пауза и кнопка оружия остаются справа сверху: слева расположены
    /// панели ресурсов и здоровья, которые нельзя перекрывать.
    /// </summary>
    private void ApplyLayout(int layout)
    {
        if (joystickRoot == null) return;

        if (layout == MobileControlLayout.Mirrored)
        {
            // Зеркальная раскладка для левшей: джойстик справа,
            // удар и нож слева, постройки над джойстиком справа.
            Place(joystickRoot, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(300f, 300f), new Vector2(-180f, 180f));

            Place(attackButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(230f, 230f), new Vector2(30f, 24f));
            Place(knifeButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(170f, 170f), new Vector2(30f, 274f));

            Place(buildButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(360f, 112f), new Vector2(-30f, 352f));
            Place(markButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(200f, 80f), new Vector2(-30f, 476f));
            Place(selectButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(200f, 80f), new Vector2(-242f, 476f));

            Place(rotateLeftButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(260f, 112f), new Vector2(-30f, 30f));
            Place(rotateRightButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(260f, 112f), new Vector2(-310f, 30f));
            Place(placeButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(260f, 112f), new Vector2(-590f, 30f));
            Place(cancelButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(260f, 112f), new Vector2(30f, 30f));
        }
        else if (layout == MobileControlLayout.Combat)
        {
            // Боевая раскладка: движение слева, атака справа, а постройки —
            // общим рядом внизу по центру, чтобы до них легко дотянуться.
            Place(joystickRoot, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(300f, 300f), new Vector2(180f, 180f));

            Place(attackButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(230f, 230f), new Vector2(-30f, 24f));
            Place(knifeButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(170f, 170f), new Vector2(-30f, 274f));

            Place(buildButton, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(360f, 112f), new Vector2(-220f, 64f));
            Place(markButton, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(200f, 80f), new Vector2(80f, 64f));
            Place(selectButton, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(200f, 80f), new Vector2(300f, 64f));

            Place(rotateLeftButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(260f, 112f), new Vector2(30f, 30f));
            Place(rotateRightButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(260f, 112f), new Vector2(310f, 30f));
            Place(placeButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(260f, 112f), new Vector2(-310f, 30f));
            Place(cancelButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(260f, 112f), new Vector2(-30f, 30f));
        }
        else
        {
            // Стандартная раскладка.
            Place(joystickRoot, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(300f, 300f), new Vector2(180f, 180f));

            Place(attackButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(230f, 230f), new Vector2(-30f, 24f));
            Place(knifeButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(170f, 170f), new Vector2(-30f, 274f));

            Place(buildButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(360f, 112f), new Vector2(30f, 352f));
            Place(markButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(200f, 80f), new Vector2(30f, 476f));
            Place(selectButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(200f, 80f), new Vector2(242f, 476f));

            Place(rotateLeftButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(260f, 112f), new Vector2(30f, 30f));
            Place(rotateRightButton, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(260f, 112f), new Vector2(310f, 30f));
            Place(placeButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(260f, 112f), new Vector2(-310f, 30f));
            Place(cancelButton, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(260f, 112f), new Vector2(-30f, 30f));
        }

        Place(pauseButton, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(120f, 120f), new Vector2(-30f, -30f));
        Place(weaponButton, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(320f, 132f), new Vector2(-30f, -162f));
    }

    // ==========================================================
    // Состояние и вспомогательные методы
    // ==========================================================

    private void RotatePlacement(int direction)
    {
        if (buildManager != null) buildManager.RotatePlacement(direction);
    }

    private void ConfirmPlacement()
    {
        if (buildManager == null) buildManager = BuildManager.Instance;
        if (buildManager != null) buildManager.ConfirmMobilePlacement();
    }

    private void CancelPlacement()
    {
        if (buildManager != null) buildManager.CancelPlacement();
    }

    private int CalcWeaponSignature()
    {
        unchecked
        {
            int h = 17;
            h = h * 31 + (weaponSystem != null ? (int)weaponSystem.CurrentBranch : -1);
            h = h * 31 + (weaponSystem != null ? weaponSystem.CurrentTier : -1);
            h = h * 31 + (weaponSystem != null && weaponSystem.NeedsBranchChoice ? 1 : 0);
            h = h * 31 + (weaponSystem != null && weaponSystem.IsIntermissionPhase() ? 1 : 0);
            EconomyManager economy = EconomyManager.Instance;
            h = h * 31 + (economy != null ? economy.Gold : -1);
            h = h * 31 + (economy != null ? economy.Wood : -1);
            h = h * 31 + (economy != null ? economy.Stone : -1);
            h = h * 31 + (economy != null ? economy.StorageTier : -1);
            h = h * 31 + MaxOwnedBuildingLevel(BuildManager.BuildingType.Sawmill);
            h = h * 31 + MaxOwnedBuildingLevel(BuildManager.BuildingType.Quarry);
            WaveManager waveManager = WaveManager.Instance;
            h = h * 31 + (waveManager != null ? (int)waveManager.CurrentPhase : -1);
            h = h * 31 + Localization.Version;
            return h;
        }
    }

    private void RefreshWeaponButton(bool force)
    {
        if (weaponSystem == null) return;
        if (weaponSystem.NeedsBranchChoice)
        {
            lastWeaponSignature = int.MinValue;
            return;
        }

        int signature = CalcWeaponSignature();
        if (!force && signature == lastWeaponSignature) return;
        lastWeaponSignature = signature;

        int tier = weaponSystem.CurrentTier;
        bool maxTier = tier >= WeaponProgression.MaxTier;
        bool intermission = weaponSystem.IsIntermissionPhase();
        WeaponTierCost cost = weaponSystem.GetNextTierCost();

        string state;
        Color background;
        if (maxTier)
        {
            state = "МАКСИМУМ";
            background = MaxedBlue;
        }
        else if (!intermission)
        {
            state = "ПОСЛЕ ВОЛНЫ";
            background = BlueButton;
        }
        else if (!WeaponRequirementsMet(cost))
        {
            state = "НУЖНЫ ПОСТРОЙКИ";
            background = BlueButton;
        }
        else if (!CanAffordWeapon(cost))
        {
            state = "НЕТ РЕСУРСОВ";
            background = BlueButton;
        }
        else
        {
            state = "УЛУЧШИТЬ";
            background = UpgradeGreen;
        }

        if (weaponButtonBackground != null) weaponButtonBackground.color = background;
        if (weaponNameLabel != null)
        {
            weaponNameLabel.text = Localization.T(weaponSystem.GetCurrentBranchName());
        }
        if (weaponStateLabel != null)
        {
            weaponStateLabel.text = Localization.T("ТИР ") + tier + "/" + WeaponProgression.MaxTier +
                                    " • " + Localization.T(state);
        }
    }

    private void RefreshWeaponModal(bool force)
    {
        if (!weaponModalOpen || weaponSystem == null || weaponModalContent == null) return;
        if (weaponSystem.NeedsBranchChoice) return;

        int signature = CalcWeaponSignature();
        if (!force && signature == lastWeaponModalSignature) return;
        lastWeaponModalSignature = signature;

        int tier = weaponSystem.CurrentTier;
        bool intermission = weaponSystem.IsIntermissionPhase();
        bool maxTier = tier >= WeaponProgression.MaxTier;
        WeaponTierCost cost = weaponSystem.GetNextTierCost();
        WeaponBranch branch = weaponSystem.CurrentBranch;
        string branchName = Localization.T(weaponSystem.GetCurrentBranchName());
        WeaponSystem.WeaponDefinition definition = weaponSystem.CurrentWeapon;
        string weaponName = definition != null ? Localization.T(definition.displayName) : "—";
        int damage = definition != null ? Mathf.RoundToInt(definition.damage) : 0;

        if (weaponTitle != null)
        {
            weaponTitle.text = Localization.T("ПРОКАЧКА ОРУЖИЯ") + "  •  " + branchName;
        }

        if (weaponNowText != null)
        {
            weaponNowText.text = Localization.T("Сейчас: ") + "<b>" + weaponName + "</b>" +
                                 "   •   " + Localization.T("урон ") + damage +
                                 "   •   " + Localization.T("ТИР ") + tier + "/" + WeaponProgression.MaxTier;
        }
        if (weaponNowBackground != null) weaponNowBackground.color = ModalSelectedColor;

        if (maxTier)
        {
            if (weaponNextText != null)
            {
                weaponNextText.text = "<b>" + Localization.T("Максимальный тир ветки достигнут") + "</b>";
            }
            if (weaponNextBackground != null) weaponNextBackground.color = ModalSelectedColor;
            SetWeaponRowVisible(weaponCostText, false);
            SetWeaponRowVisible(weaponReqText, false);
            SetWeaponRowVisible(weaponPhaseText, false);

            if (weaponUpgradeButton != null) weaponUpgradeButton.interactable = false;
            if (weaponUpgradeImage != null) weaponUpgradeImage.color = GrayButton;
            if (weaponUpgradeLabel != null) weaponUpgradeLabel.text = Localization.T("МАКСИМУМ");
        }
        else
        {
            string nextName = Localization.T(WeaponSystem.GetTierDisplayName(branch, tier + 1));
            if (weaponNextText != null)
            {
                weaponNextText.text = Localization.T("Следующий тир: ") + "<b>" + nextName + "</b>";
            }
            if (weaponNextBackground != null) weaponNextBackground.color = ModalRowColor;

            bool canAfford = CanAffordWeapon(cost);
            bool requirementsMet = WeaponRequirementsMet(cost);

            SetWeaponRowVisible(weaponCostText, true);
            SetWeaponRowVisible(weaponReqText, true);
            SetWeaponRowVisible(weaponPhaseText, true);

            if (weaponCostText != null)
            {
                weaponCostText.text = Localization.T("Цена: ") + FormatWeaponCost(cost);
            }
            if (weaponCostBackground != null)
            {
                weaponCostBackground.color = canAfford ? ModalRowColor : ModalLockedColor;
            }

            if (weaponReqText != null)
            {
                weaponReqText.text = Localization.T("Требования: ") + FormatWeaponReq(cost);
            }
            if (weaponReqBackground != null)
            {
                weaponReqBackground.color = requirementsMet ? ModalRowColor : ModalLockedColor;
            }

            if (weaponPhaseText != null)
            {
                weaponPhaseText.text = Localization.T("Фаза: ") + (intermission
                    ? "<color=#8FE388>" + Localization.T("перерыв — можно улучшить") + "</color>"
                    : "<color=#FFB0A8>" + Localization.T("волна идёт — улучшение недоступно") + "</color>");
            }
            if (weaponPhaseBackground != null)
            {
                weaponPhaseBackground.color = intermission ? ModalRowColor : ModalLockedColor;
            }

            bool canUpgrade = weaponSystem.CanUpgradeTier(out _);
            if (weaponUpgradeButton != null) weaponUpgradeButton.interactable = canUpgrade;
            if (weaponUpgradeImage != null) weaponUpgradeImage.color = canUpgrade ? UpgradeGreen : GrayButton;
            if (weaponUpgradeLabel != null) weaponUpgradeLabel.text = Localization.T("УЛУЧШИТЬ");
        }

        if (weaponNoteText != null)
        {
            weaponNoteText.text = BuildWeaponNote(branch, tier);
        }
    }

    private static void SetWeaponRowVisible(Text label, bool visible)
    {
        if (label == null) return;
        Transform row = label.transform.parent;
        if (row != null && row.gameObject.activeSelf != visible) row.gameObject.SetActive(visible);
    }

    private static int MaxOwnedBuildingLevel(BuildManager.BuildingType type)
    {
        int max = 0;
        var list = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < list.Count; i++)
        {
            BuildingHealth building = list[i];
            if (building == null || building.IsDestroyed) continue;
            if (building.Kind != type) continue;
            if (building.Level > max) max = building.Level;
        }
        return max;
    }

    private static bool CanAffordWeapon(WeaponTierCost cost)
    {
        EconomyManager economy = EconomyManager.Instance;
        return economy != null && economy.CanAfford(cost.gold, cost.wood, cost.stone);
    }

    private static bool WeaponRequirementsMet(WeaponTierCost cost)
    {
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null) return false;
        if (cost.requiredSawmillLevel > 0 &&
            MaxOwnedBuildingLevel(BuildManager.BuildingType.Sawmill) < cost.requiredSawmillLevel) return false;
        if (cost.requiredQuarryLevel > 0 &&
            MaxOwnedBuildingLevel(BuildManager.BuildingType.Quarry) < cost.requiredQuarryLevel) return false;
        if (cost.requiredStorageTier > 0 && economy.StorageTier < cost.requiredStorageTier) return false;
        return true;
    }

    private static string FormatWeaponCost(WeaponTierCost cost)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append(cost.gold).Append(" зол.");
        if (cost.wood > 0) sb.Append(" + ").Append(cost.wood).Append(" дер.");
        if (cost.stone > 0) sb.Append(" + ").Append(cost.stone).Append(" кам.");

        EconomyManager economy = EconomyManager.Instance;
        if (economy != null)
        {
            sb.Append("  <color=#CFCFCF>(у вас: ").Append(economy.Gold).Append(" зол., ")
              .Append(economy.Wood).Append(" дер., ")
              .Append(economy.Stone).Append(" кам.)</color>");
        }
        return sb.ToString();
    }

    private static string FormatWeaponReq(WeaponTierCost cost)
    {
        List<string> parts = new List<string>();
        if (cost.requiredSawmillLevel > 0)
        {
            parts.Add("лесопилка ур." + cost.requiredSawmillLevel +
                      " (сейчас " + MaxOwnedBuildingLevel(BuildManager.BuildingType.Sawmill) + ")");
        }
        if (cost.requiredQuarryLevel > 0)
        {
            parts.Add("каменоломня ур." + cost.requiredQuarryLevel +
                      " (сейчас " + MaxOwnedBuildingLevel(BuildManager.BuildingType.Quarry) + ")");
        }
        if (cost.requiredStorageTier > 0)
        {
            EconomyManager economy = EconomyManager.Instance;
            parts.Add("склад ур." + cost.requiredStorageTier +
                      " (сейчас " + (economy != null ? economy.StorageTier : 0) + ")");
        }
        if (parts.Count == 0) return "нет";
        return string.Join(", ", parts);
    }

    private static string BuildWeaponNote(WeaponBranch branch, int tier)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("Ветка: ");
        for (int i = 1; i <= WeaponProgression.MaxTier; i++)
        {
            if (i > 1) sb.Append(" → ");
            string name = Localization.T(WeaponSystem.GetTierDisplayName(branch, i));
            if (i == tier) sb.Append("<color=#FFD866><b>").Append(name).Append("</b></color>");
            else sb.Append(name);
        }
        sb.Append("\n").Append("Улучшения покупаются только между волнами.");
        return sb.ToString();
    }

    private void ApplyLanguage()
    {
        if (buildButtonLabel != null) buildButtonLabel.text = Localization.T(lastPlacing ? "ОТМЕНА" : "СТРОИТЬ");
        if (markButtonLabel != null) markButtonLabel.text = Localization.T("МЕТКА");
        if (selectButtonLabel != null) selectButtonLabel.text = Localization.T("ВЫБОР");
        if (placeButtonLabel != null) placeButtonLabel.text = Localization.T("ПОСТАВИТЬ");

        if (weaponTitle != null) weaponTitle.text = Localization.T("ПРОКАЧКА ОРУЖИЯ");
        if (placingHint != null) placingHint.text = Localization.T("Тап — поставить • Перетащи призрак и нажми ПОСТАВИТЬ");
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
