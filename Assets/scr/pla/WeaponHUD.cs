using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Панель выбора оружия в правом верхнем углу. Показывается до старта первой волны,
/// после начала боя блокируется. Переживает перезагрузку сцены.
/// </summary>
public class WeaponHUD : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Object.FindFirstObjectByType<WeaponHUD>() != null) return;

        GameObject holder = new GameObject("WeaponHUD");
        holder.AddComponent<WeaponHUD>();
    }

    private static WeaponHUD instance;

    private Font uiFont;
    private Text titleText;
    private Text hintText;
    private Text roleText;
    private Image panelBackground;

    private readonly List<Text> rowTexts = new List<Text>();
    private readonly List<Image> rowBackgrounds = new List<Image>();

    private WeaponSystem weaponSystem;
    private int lastIndex = int.MinValue;
    private bool lastLocked;
    private int builtWeaponCount = -1;
    private int lastUpgrades = -1;

    private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.72f);
    private static readonly Color SelectedColor = new Color(0.16f, 0.48f, 0.24f, 0.95f);
    private static readonly Color NormalColor = new Color(0.10f, 0.11f, 0.14f, 0.85f);
    private static readonly Color LockedColor = new Color(0.20f, 0.10f, 0.10f, 0.85f);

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
        if (weaponSystem == null)
        {
            weaponSystem = Object.FindFirstObjectByType<WeaponSystem>();
            builtWeaponCount = -1;
            lastIndex = int.MinValue;
        }

        if (weaponSystem == null || weaponSystem.Weapons == null || weaponSystem.Weapons.Length == 0)
        {
            if (hintText != null) hintText.text = "Оружие не найдено";
            return;
        }

        if (weaponSystem.Weapons.Length != builtWeaponCount)
        {
            RebuildRows();
        }

        bool locked = !weaponSystem.CanSelectWeapon;

        if (locked != lastLocked || weaponSystem.CurrentIndex != lastIndex || UpgradeSystem.TotalUpgrades != lastUpgrades)
        {
            lastLocked = locked;
            lastIndex = weaponSystem.CurrentIndex;
            lastUpgrades = UpgradeSystem.TotalUpgrades;
            RefreshRows(locked);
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
        panel.sizeDelta = new Vector2(680f, 330f);
        panel.anchoredPosition = new Vector2(-20f, -20f);

        panelBackground = panel.gameObject.AddComponent<Image>();
        panelBackground.color = PanelColor;

        RectTransform titleRect = CreateRect("Title", panel);
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.sizeDelta = new Vector2(-24f, 42f);
        titleRect.anchoredPosition = new Vector2(0f, -10f);

        titleText = titleRect.gameObject.AddComponent<Text>();
        titleText.font = uiFont;
        titleText.fontSize = 24;
        titleText.fontStyle = FontStyle.Bold;
        titleText.alignment = TextAnchor.MiddleLeft;
        titleText.color = Color.white;
        titleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        titleText.verticalOverflow = VerticalWrapMode.Overflow;
        titleText.text = "ОРУЖИЕ";

        RectTransform hintRect = CreateRect("Hint", panel);
        hintRect.anchorMin = new Vector2(0f, 0f);
        hintRect.anchorMax = new Vector2(1f, 0f);
        hintRect.pivot = new Vector2(0.5f, 0f);
        hintRect.sizeDelta = new Vector2(-24f, 34f);
        hintRect.anchoredPosition = new Vector2(0f, 6f);

        hintText = hintRect.gameObject.AddComponent<Text>();
        hintText.font = uiFont;
        hintText.fontSize = 17;
        hintText.alignment = TextAnchor.MiddleCenter;
        hintText.color = new Color(1f, 1f, 1f, 0.7f);
        hintText.horizontalOverflow = HorizontalWrapMode.Overflow;
        hintText.verticalOverflow = VerticalWrapMode.Overflow;
        hintText.text = "F1–F4 — выбор до первой волны";

        RectTransform roleRect = CreateRect("Role", panel);
        roleRect.anchorMin = new Vector2(0f, 1f);
        roleRect.anchorMax = new Vector2(1f, 1f);
        roleRect.pivot = new Vector2(0.5f, 1f);
        roleRect.sizeDelta = new Vector2(-24f, 58f);
        roleRect.anchoredPosition = new Vector2(0f, -212f);

        roleText = roleRect.gameObject.AddComponent<Text>();
        roleText.font = uiFont;
        roleText.fontSize = 14;
        roleText.alignment = TextAnchor.UpperLeft;
        roleText.color = new Color(0.85f, 0.9f, 1f);
        roleText.horizontalOverflow = HorizontalWrapMode.Wrap;
        roleText.verticalOverflow = VerticalWrapMode.Overflow;
        roleText.supportRichText = true;
        roleText.text = string.Empty;
    }

    private void RebuildRows()
    {
        foreach (Text row in rowTexts)
        {
            if (row != null) Destroy(row.gameObject);
        }

        rowTexts.Clear();
        rowBackgrounds.Clear();

        Transform panel = titleText != null ? titleText.transform.parent : transform;
        builtWeaponCount = weaponSystem.Weapons.Length;

        for (int i = 0; i < builtWeaponCount; i++)
        {
            RectTransform row = CreateRect("WeaponRow" + i, panel);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.sizeDelta = new Vector2(-24f, 36f);
            row.anchoredPosition = new Vector2(0f, -52f - i * 38f);

            Image background = row.gameObject.AddComponent<Image>();
            background.color = NormalColor;
            rowBackgrounds.Add(background);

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
            label.text = string.Empty;
            rowTexts.Add(label);
        }

        lastIndex = int.MinValue;
        RefreshRows(!weaponSystem.CanSelectWeapon);
    }

    private void RefreshRows(bool locked)
    {
        if (weaponSystem == null) return;

        bool milestone = weaponSystem.IsMilestoneSwap && !GameTime.IsPaused;
        bool beforeFirstWave = WaveManager.Instance == null || WaveManager.Instance.CurrentWave <= 0;

        if (milestone)
        {
            titleText.text = "ОРУЖИЕ — СМЕНА ДОСТУПНА";
            titleText.color = new Color(0.55f, 0.85f, 1f);
            hintText.text = "F1–F4 — сменить до следующей волны";
        }
        else if (beforeFirstWave && !locked)
        {
            titleText.text = "ОРУЖИЕ — ВЫБЕРИ ДО БОЯ";
            titleText.color = Color.white;
            hintText.text = "F1–F4 — выбор до первой волны";
        }
        else
        {
            titleText.text = "ОРУЖИЕ — ВЫБОР ЗАКРЫТ";
            titleText.color = new Color(1f, 0.55f, 0.55f);
            hintText.text = "Следующая смена — после 10-й волны";
        }

        int count = Mathf.Min(rowTexts.Count, weaponSystem.Weapons.Length);

        for (int i = 0; i < count; i++)
        {
            WeaponSystem.WeaponDefinition definition = weaponSystem.Weapons[i];
            if (definition == null) continue;

            bool selected = i == weaponSystem.CurrentIndex;

            rowBackgrounds[i].color = selected
                ? (locked ? new Color(0.35f, 0.22f, 0.12f, 0.9f) : SelectedColor)
                : (locked ? LockedColor : NormalColor);

            rowTexts[i].color = selected
                ? Color.white
                : new Color(1f, 1f, 1f, locked ? 0.45f : 0.82f);

            rowTexts[i].text = $"[F{i + 1}] {definition.displayName}" +
                               (string.IsNullOrEmpty(definition.roleName) ? string.Empty : " «" + definition.roleName + "»") +
                               $"   <color={DamageTypeInfo.ColorHex(definition.damageType)}>{DamageTypeInfo.Name(definition.damageType)}</color>   " +
                               $"урон {weaponSystem.GetEffectiveDamage(i):0}   радиус {weaponSystem.GetEffectiveRadius(i):0.0} м   " +
                               $"{weaponSystem.GetTargetsText(i)}" +
                               (definition.spinAttack ? "   <color=#FFC85A>вихрь</color>" : string.Empty);
        }

        WeaponSystem.WeaponDefinition selectedDefinition = weaponSystem.CurrentWeapon;
        if (roleText != null)
        {
            roleText.text = selectedDefinition != null
                ? "<b>Роль: " + (string.IsNullOrEmpty(selectedDefinition.roleName)
                    ? selectedDefinition.displayName
                    : selectedDefinition.roleName) + "</b>\n" + selectedDefinition.roleDescription
                : string.Empty;
        }
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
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
