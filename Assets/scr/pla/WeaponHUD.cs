using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// HUD прогрессии оружия: ветка, тир, следующий тир, цена, требования и фаза волны.
/// </summary>
public class WeaponHUD : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        if (Object.FindFirstObjectByType<WeaponHUD>() != null) return;
        GameObject holder = new GameObject("WeaponHUD");
        holder.AddComponent<WeaponHUD>();
    }

    private static WeaponHUD instance;

    private Font uiFont;
    private Text titleText;
    private Text hintText;
    private Button upgradeButton;
    private Text roleText;
    private Image panelBackground;
    private readonly List<Text> rowTexts = new List<Text>();
    private readonly List<Image> rowBackgrounds = new List<Image>();

    private WeaponSystem weaponSystem;
    private EconomyManager economy;
    private WaveManager waveManager;
    private int lastSignature = int.MinValue;
    private int lastLanguageVersion = -1;
    private int builtRows = -1;

    private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.78f);
    private static readonly Color SelectedColor = new Color(0.16f, 0.48f, 0.24f, 0.95f);
    private static readonly Color NormalColor = new Color(0.10f, 0.11f, 0.14f, 0.85f);
    private static readonly Color LockedColor = new Color(0.30f, 0.12f, 0.10f, 0.90f);

    private void Awake()
    {
        if (instance != null) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
        uiFont = UIFont.Get();
        if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureEventSystem();
        Build();
    }

    private static void EnsureEventSystem()
    {
        if (Object.FindFirstObjectByType<EventSystem>() != null) return;
        GameObject holder = new GameObject("EventSystem",
            typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(holder);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (weaponSystem == null) weaponSystem = Object.FindFirstObjectByType<WeaponSystem>();
        if (economy == null) economy = EconomyManager.Instance;
        if (waveManager == null) waveManager = WaveManager.Instance;

        if (weaponSystem == null)
        {
            if (hintText != null) hintText.text = "Оружие не найдено";
            return;
        }

        // Пока игрок не выбрал ветку, всю информацию показывает полноэкранный
        // экран выбора — панель прогрессии не должна просвечивать сквозь него.
        if (panelBackground != null)
        {
            bool showPanel = !weaponSystem.NeedsBranchChoice;
            if (panelBackground.gameObject.activeSelf != showPanel)
                panelBackground.gameObject.SetActive(showPanel);
        }

        if (lastLanguageVersion != Localization.Version)
        {
            lastLanguageVersion = Localization.Version;
            lastSignature = int.MinValue;
        }

        int sig = CalcSignature();
        if (sig != lastSignature || builtRows != GetDesiredRowCount())
        {
            lastSignature = sig;
            Refresh();
        }
    }

    private int GetDesiredRowCount()
    {
        if (weaponSystem == null) return 0;
        return weaponSystem.NeedsBranchChoice ? 4 : 5;
    }

    private int CalcSignature()
    {
        unchecked
        {
            int h = 17;
            h = h * 31 + (weaponSystem != null ? (int)weaponSystem.CurrentBranch : -1);
            h = h * 31 + (weaponSystem != null ? weaponSystem.CurrentTier : -1);
            h = h * 31 + (weaponSystem != null && weaponSystem.NeedsBranchChoice ? 1 : 0);
            h = h * 31 + (weaponSystem != null && weaponSystem.IsIntermissionPhase() ? 1 : 0);
            h = h * 31 + (economy != null ? economy.Gold : -1);
            h = h * 31 + (economy != null ? economy.Wood : -1);
            h = h * 31 + (economy != null ? economy.Stone : -1);
            h = h * 31 + (economy != null ? economy.StorageTier : -1);
            h = h * 31 + MaxBuildingLevel(BuildManager.BuildingType.Sawmill);
            h = h * 31 + MaxBuildingLevel(BuildManager.BuildingType.Quarry);
            h = h * 31 + (waveManager != null ? (int)waveManager.CurrentPhase : -1);
            return h;
        }
    }

    private void Build()
    {
        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 95;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform panel = CreateRect("WeaponPanel", canvasGo.transform);
        panel.anchorMin = new Vector2(1f, 1f);
        panel.anchorMax = new Vector2(1f, 1f);
        panel.pivot = new Vector2(1f, 1f);
        panel.sizeDelta = new Vector2(720f, 420f);
        panel.anchoredPosition = new Vector2(-20f, -132f);
        panelBackground = panel.gameObject.AddComponent<Image>();
        panelBackground.color = PanelColor;

        titleText = CreateText(panel, "Title", new Vector2(0f, -10f), new Vector2(-24f, 42f), 24, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
        roleText = CreateText(panel, "Role", new Vector2(0f, -254f), new Vector2(-24f, 96f), 15, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.85f, 0.92f, 1f));
        roleText.horizontalOverflow = HorizontalWrapMode.Wrap;
        roleText.supportRichText = true;

        // Кнопка улучшения: работает мышью/касанием на PC и мобильных,
        // клавиша N — её горячая клавиша (U занята улучшением построек).
        RectTransform buttonRect = CreateRect("UpgradeButton", panel);
        buttonRect.anchorMin = new Vector2(0.5f, 0f);
        buttonRect.anchorMax = new Vector2(0.5f, 0f);
        buttonRect.pivot = new Vector2(0.5f, 0f);
        buttonRect.sizeDelta = new Vector2(640f, 42f);
        buttonRect.anchoredPosition = new Vector2(0f, 12f);

        Image buttonBackground = buttonRect.gameObject.AddComponent<Image>();
        buttonBackground.color = Color.white;

        upgradeButton = buttonRect.gameObject.AddComponent<Button>();
        upgradeButton.targetGraphic = buttonBackground;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = new Color(0.16f, 0.48f, 0.24f, 0.95f);
        colors.highlightedColor = new Color(0.22f, 0.60f, 0.30f, 1f);
        colors.pressedColor = new Color(0.12f, 0.36f, 0.18f, 1f);
        colors.selectedColor = new Color(0.22f, 0.60f, 0.30f, 1f);
        colors.disabledColor = LockedColor;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        upgradeButton.colors = colors;
        Navigation navigation = upgradeButton.navigation;
        navigation.mode = Navigation.Mode.None;
        upgradeButton.navigation = navigation;
        upgradeButton.onClick.AddListener(OnUpgradeClicked);

        RectTransform labelRect = CreateRect("Hint", buttonRect);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(12f, 0f);
        labelRect.offsetMax = new Vector2(-12f, 0f);
        hintText = labelRect.gameObject.AddComponent<Text>();
        hintText.font = uiFont;
        hintText.fontSize = 17;
        hintText.fontStyle = FontStyle.Bold;
        hintText.alignment = TextAnchor.MiddleCenter;
        hintText.color = new Color(0.97f, 0.98f, 1f);
        hintText.horizontalOverflow = HorizontalWrapMode.Overflow;
        hintText.verticalOverflow = VerticalWrapMode.Overflow;
        hintText.raycastTarget = false;
    }

    private void OnUpgradeClicked()
    {
        if (weaponSystem == null) return;
        if (weaponSystem.TryUpgradeTier())
        {
            lastSignature = int.MinValue;
            Refresh();
        }
    }

    private Text CreateText(RectTransform parent, string name, Vector2 anchoredPos, Vector2 sizeDelta, int fontSize, FontStyle style, TextAnchor anchor, Color color)
    {
        RectTransform rect = CreateRect(name, parent);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = anchoredPos;
        Text t = rect.gameObject.AddComponent<Text>();
        t.font = uiFont;
        t.fontSize = fontSize;
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    private void RebuildRows(int count)
    {
        foreach (Text row in rowTexts) { if (row != null) Destroy(row.gameObject); }
        rowTexts.Clear();
        rowBackgrounds.Clear();
        Transform panel = titleText != null ? titleText.transform.parent : transform;
        builtRows = count;
        for (int i = 0; i < count; i++)
        {
            RectTransform row = CreateRect("Row" + i, panel);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.sizeDelta = new Vector2(-24f, 34f);
            row.anchoredPosition = new Vector2(0f, -56f - i * 36f);
            Image bg = row.gameObject.AddComponent<Image>();
            bg.color = NormalColor;
            rowBackgrounds.Add(bg);

            RectTransform labelRect = CreateRect("Label", row);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(10f, 0f);
            labelRect.offsetMax = new Vector2(-8f, 0f);
            Text label = labelRect.gameObject.AddComponent<Text>();
            label.font = uiFont;
            label.fontSize = 15;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = new Color(0.95f, 0.97f, 1f);
            label.supportRichText = true;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            rowTexts.Add(label);
        }
    }

    private void Refresh()
    {
        if (weaponSystem == null) return;
        int desired = GetDesiredRowCount();
        if (desired != builtRows) RebuildRows(desired);

        if (weaponSystem.NeedsBranchChoice)
        {
            titleText.text = "Выберите ветку оружия";
            titleText.color = new Color(1f, 0.92f, 0.55f);
            hintText.text = "Выберите ветку на экране выбора";
            if (upgradeButton != null) upgradeButton.interactable = false;
            roleText.text = "Ветка определяет пять тиров оружия: от слабого стартового до финального. Улучшения покупаются только между волнами; производство дерева и камня нужно развивать.";
            string[] names =
            {
                "Тупое: факел → кастет → молоток → боевой топор → двуручный топор",
                "Колющее: заточка → кинжал → короткое копьё → пика → тяжёлое копьё",
                "Режущее: заточка → кинжал → меч → двуручный меч → коса",
                "Дальнобойное: лёгкий → охотничий → боевой → составной → тяжёлый лук"
            };
            for (int i = 0; i < rowTexts.Count && i < 4; i++)
            {
                rowTexts[i].text = "<b>" + (i + 1) + "</b>  " + names[i];
                rowBackgrounds[i].color = NormalColor;
            }
            return;
        }

        string branch = weaponSystem.GetCurrentBranchName();
        int tier = weaponSystem.CurrentTier;
        WeaponSystem.WeaponDefinition def = weaponSystem.CurrentWeapon;
        string weaponName = def != null ? def.displayName : "—";
        titleText.text = "Оружие: " + branch + "  |  Тир " + tier + "/" + WeaponProgression.MaxTier;
        titleText.color = Color.white;

        bool intermission = weaponSystem.IsIntermissionPhase();
        bool maxTier = tier >= WeaponProgression.MaxTier;
        bool canUpgrade = false;
        string upgradeReason = string.Empty;
        if (maxTier)
        {
            upgradeReason = "Максимальный тир ветки достигнут";
        }
        else
        {
            canUpgrade = weaponSystem.CanUpgradeTier(out upgradeReason);
        }

        if (upgradeButton != null) upgradeButton.interactable = canUpgrade;
        if (maxTier)
        {
            hintText.text = upgradeReason;
        }
        else if (canUpgrade)
        {
            hintText.text = "Улучшить оружие (N)";
        }
        else
        {
            hintText.text = string.IsNullOrEmpty(upgradeReason) ? "Улучшение недоступно" : upgradeReason;
        }

        // Строки: текущее оружие, следующий тир, цена, требования, фаза.
        WeaponTierCost cost = weaponSystem.GetNextTierCost();
        string nextName = GetNextTierName(weaponSystem.CurrentBranch, tier);
        int row = 0;
        SetRow(row++, "Сейчас: <b>" + weaponName + "</b>  (урон " + Mathf.RoundToInt(weaponSystem.CurrentWeapon != null ? weaponSystem.CurrentWeapon.damage : 0f) + ")", SelectedColor);
        if (tier < WeaponProgression.MaxTier)
        {
            SetRow(row++, "Следующий тир: <b>" + nextName + "</b>", NormalColor);
            SetRow(row++, "Цена: " + FormatCost(cost), CanAfford(cost) ? NormalColor : LockedColor);
            SetRow(row++, "Требования: " + FormatReq(cost), RequirementsMet(cost) ? NormalColor : LockedColor);
            SetRow(row++, "Фаза: " + (intermission
                ? "<color=#8FE388>перерыв — можно улучшить</color>"
                : "<color=#FFB0A8>волна идёт (улучшение недоступно)</color>"), intermission ? NormalColor : LockedColor);
        }
        else
        {
            SetRow(row++, "Максимальный тир ветки достигнут.", SelectedColor);
            while (row < rowTexts.Count) SetRow(row++, string.Empty, NormalColor);
        }

        roleText.text = "Ветки: 1 Тупое · 2 Колющее · 3 Режущее · 4 Дальнобойное (выбор один раз за забег). Цены: 140 зол. | 320 зол. + 70 дер. + 50 кам. | 650 зол. + 180 дер. + 140 кам. | 1100 зол. + 320 дер. + 260 кам.";
    }

    private void SetRow(int i, string text, Color bg)
    {
        if (i < 0 || i >= rowTexts.Count) return;
        rowTexts[i].text = text;
        rowBackgrounds[i].color = bg;
    }

    private bool CanAfford(WeaponTierCost cost)
    {
        return economy != null && economy.CanAfford(cost.gold, cost.wood, cost.stone);
    }

    private bool RequirementsMet(WeaponTierCost cost)
    {
        if (economy == null) return false;
        if (cost.requiredSawmillLevel > 0 && MaxBuildingLevel(BuildManager.BuildingType.Sawmill) < cost.requiredSawmillLevel) return false;
        if (cost.requiredQuarryLevel > 0 && MaxBuildingLevel(BuildManager.BuildingType.Quarry) < cost.requiredQuarryLevel) return false;
        if (cost.requiredStorageTier > 0 && economy.StorageTier < cost.requiredStorageTier) return false;
        return true;
    }

    private int MaxBuildingLevel(BuildManager.BuildingType type)
    {
        int max = 0;
        var list = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < list.Count; i++)
        {
            BuildingHealth b = list[i];
            if (b == null || b.IsDestroyed) continue;
            if (b.Kind != type) continue;
            if (b.Level > max) max = b.Level;
        }
        return max;
    }

    private string FormatCost(WeaponTierCost cost)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append(cost.gold).Append(" зол.");
        if (cost.wood > 0) sb.Append(" + ").Append(cost.wood).Append(" дер.");
        if (cost.stone > 0) sb.Append(" + ").Append(cost.stone).Append(" кам.");
        if (economy != null)
        {
            sb.Append("  <color=#CFCFCF>(у вас: ").Append(economy.Gold).Append(" зол., ");
            sb.Append(economy.Wood).Append(" дер., ");
            sb.Append(economy.Stone).Append(" кам.)</color>");
        }
        return sb.ToString();
    }

    private string FormatReq(WeaponTierCost cost)
    {
        List<string> parts = new List<string>();
        if (cost.requiredSawmillLevel > 0) parts.Add("лесопилка ур." + cost.requiredSawmillLevel + " (сейчас " + MaxBuildingLevel(BuildManager.BuildingType.Sawmill) + ")");
        if (cost.requiredQuarryLevel > 0) parts.Add("каменоломня ур." + cost.requiredQuarryLevel + " (сейчас " + MaxBuildingLevel(BuildManager.BuildingType.Quarry) + ")");
        if (cost.requiredStorageTier > 0) parts.Add("склад ур." + cost.requiredStorageTier + " (сейчас " + (economy != null ? economy.StorageTier : 0) + ")");
        if (parts.Count == 0) return "нет";
        return string.Join(", ", parts);
    }

    private static string GetNextTierName(WeaponBranch branch, int currentTier)
    {
        int next = Mathf.Clamp(currentTier + 1, 1, WeaponProgression.MaxTier);
        return WeaponSystem.GetTierDisplayName(branch, next);
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

#if UNITY_EDITOR
    public bool PanelVisibleForTests => panelBackground != null && panelBackground.gameObject.activeInHierarchy;
    public bool UpgradeButtonInteractableForTests => upgradeButton != null && upgradeButton.interactable;
    public string HintTextForTests => hintText != null ? hintText.text : string.Empty;
    public string TitleTextForTests => titleText != null ? titleText.text : string.Empty;
    public string RoleTextForTests => roleText != null ? roleText.text : string.Empty;

    public string[] RowTextsForTests
    {
        get
        {
            var rows = new string[rowTexts.Count];
            for (int i = 0; i < rowTexts.Count; i++)
                rows[i] = rowTexts[i] != null ? rowTexts[i].text : string.Empty;
            return rows;
        }
    }

    public void ClickUpgradeForTests()
    {
        OnUpgradeClicked();
    }
#endif
}
