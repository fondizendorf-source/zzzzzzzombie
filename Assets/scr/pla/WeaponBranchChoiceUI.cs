using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Полноэкранный overlay выбора направления оружия в начале забега.
/// Показывается, пока игрок не нажмёт 1-4 (или кнопку на экране).
/// Блокирует прочий ввод/улучшение, пока выбор не сделан.
/// </summary>
public class WeaponBranchChoiceUI : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        if (Object.FindFirstObjectByType<WeaponBranchChoiceUI>() != null) return;
        GameObject holder = new GameObject("WeaponBranchChoiceUI");
        holder.AddComponent<WeaponBranchChoiceUI>();
    }

    private static WeaponBranchChoiceUI instance;

    private Font uiFont;
    private GameObject root;
    private Canvas canvas;
    private Image panel;
    private Text titleText;
    private Text hintText;
    private readonly List<GameObject> buttons = new List<GameObject>();
    private readonly List<Text> buttonLabels = new List<Text>();

    private WeaponSystem weaponSystem;
    private bool pausedByChoice;

    private static readonly Color PanelColor = new Color(0.04f, 0.045f, 0.06f, 1f);
    private static readonly Color ButtonColor = new Color(0.14f, 0.16f, 0.20f, 0.95f);
    private static readonly Color ButtonHover = new Color(0.22f, 0.26f, 0.32f, 0.98f);
    private static readonly Color ButtonSelected = new Color(0.18f, 0.5f, 0.25f, 0.98f);

    private void Awake()
    {
        if (instance != null) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
        uiFont = UIFont.Get();
        if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureEventSystem();
        Build();
        root.SetActive(false);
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
        if (pausedByChoice) GameTime.Resume(this);
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (weaponSystem == null) weaponSystem = Object.FindFirstObjectByType<WeaponSystem>();
        if (weaponSystem == null) return;

        bool show = weaponSystem.NeedsBranchChoice;
        if (root.activeSelf != show)
        {
            root.SetActive(show);
            if (show)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        if (!show)
        {
            if (pausedByChoice)
            {
                pausedByChoice = false;
                GameTime.Resume(this);
            }
            return;
        }

        // Модальный выбор в начале забега замораживает игру: волна не начнётся,
        // пока игрок читает ветки, а постройки/удары не срабатывают под оверлеем.
        if (!pausedByChoice)
        {
            pausedByChoice = true;
            GameTime.Pause(this);
        }

        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) Choose(WeaponBranch.Blunt);
        else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) Choose(WeaponBranch.Piercing);
        else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) Choose(WeaponBranch.Slashing);
        else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) Choose(WeaponBranch.Ranged);
    }

    private void Build()
    {
        root = new GameObject("BranchChoiceRoot");
        root.transform.SetParent(transform, false);

        var goCanvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        goCanvas.transform.SetParent(root.transform, false);
        canvas = goCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Выше мобильных канвасов (350/450), чтобы overlay перекрывал их кнопки.
        canvas.sortingOrder = 460;
        var scaler = goCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = goCanvas.AddComponent<Image>();
        panel.color = PanelColor;

        bool mobile = MobileBuild.IsMobile;

        var titleRect = CreateRect("Title", goCanvas.transform);
        titleRect.anchorMin = Vector2.zero; titleRect.anchorMax = Vector2.one;
        titleRect.pivot = new Vector2(0.5f, 0.5f);
        titleRect.anchoredPosition = new Vector2(0f, mobile ? 372f : 240f);
        titleRect.sizeDelta = new Vector2(1400f, mobile ? 90f : 80f);
        titleText = titleRect.gameObject.AddComponent<Text>();
        titleText.font = uiFont; titleText.fontSize = mobile ? 44 : 40; titleText.fontStyle = FontStyle.Bold;
        titleText.alignment = TextAnchor.MiddleCenter; titleText.color = Color.white;
        titleText.supportRichText = true;
        titleText.text = "Выберите направление оружия";

        var hintRect = CreateRect("Hint", goCanvas.transform);
        hintRect.anchorMin = Vector2.zero; hintRect.anchorMax = Vector2.one;
        hintRect.pivot = new Vector2(0.5f, 0.5f);
        hintRect.anchoredPosition = new Vector2(0f, mobile ? -300f : -330f);
        hintRect.sizeDelta = new Vector2(1400f, mobile ? 48f : 40f);
        hintText = hintRect.gameObject.AddComponent<Text>();
        hintText.font = uiFont; hintText.fontSize = mobile ? 26 : 20;
        hintText.alignment = TextAnchor.MiddleCenter; hintText.color = new Color(1f, 1f, 1f, mobile ? 0.82f : 0.7f);
        hintText.supportRichText = true;
        hintText.text = mobile
            ? "Коснись направления  •  ветка фиксируется на весь забег"
            : "Клавиши 1–4 или кнопки на экране  •  ветка фиксируется на весь забег";

        // ПК: четыре широкие строки сверху вниз. Телефон: сетка 2x2 крупными
        // карточками, чтобы подсказка и заголовок не наезжали на кнопки.
        float startY = 112f;
        float step = -128f;
        string[][] data = new string[][]
        {
            new string[] {"1", "Тупое", "Факел → Кастет → Молоток → Боевой топор → Двуручный топор\nКонтроль толпы, оглушение, мощные добивания"},
            new string[] {"2", "Колющее", "Заточка → Кинжал → Короткое копьё → Пика → Тяжёлое копьё\nДистанция, точность, пробитие брони"},
            new string[] {"3", "Режущее", "Заточка → Кинжал → Меч → Двуручный меч → Коса\nБыстрые комбо, стабильный урон, кровотечение"},
            new string[] {"4", "Дальнобойное", "Лёгкий → Охотничий → Боевой → Составной → Тяжёлый лук\nДистанция и безопасность, урон на расстоянии"},
        };
        WeaponBranch[] branches = { WeaponBranch.Blunt, WeaponBranch.Piercing, WeaponBranch.Slashing, WeaponBranch.Ranged };

        for (int i = 0; i < 4; i++)
        {
            var b = CreateRect("BranchBtn" + i, goCanvas.transform);
            b.anchorMin = new Vector2(0.5f, 0.5f); b.anchorMax = new Vector2(0.5f, 0.5f);
            b.pivot = new Vector2(0.5f, 0.5f);
            if (mobile)
            {
                b.anchoredPosition = new Vector2(i % 2 == 0 ? -450f : 450f, i < 2 ? 150f : -60f);
                b.sizeDelta = new Vector2(860f, 180f);
            }
            else
            {
                b.anchoredPosition = new Vector2(0f, startY + i * step);
                b.sizeDelta = new Vector2(940f, 104f);
            }

            var bg = b.gameObject.AddComponent<Image>();
            bg.color = ButtonColor;

            var lbl = mobile
                ? CreateText(b, "Label", new Vector2(0f, 34f), new Vector2(820f, 46f), 34, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white)
                : CreateText(b, "Label", new Vector2(0f, 24f), new Vector2(900f, 36f), 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            lbl.text = mobile ? data[i][1] : data[i][0] + "   " + data[i][1];
            buttonLabels.Add(lbl);

            var desc = mobile
                ? CreateText(b, "Desc", new Vector2(0f, -28f), new Vector2(820f, 96f), 22, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.85f, 0.9f, 1f))
                : CreateText(b, "Desc", new Vector2(0f, -22f), new Vector2(880f, 52f), 16, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.85f, 0.9f, 1f));
            desc.horizontalOverflow = HorizontalWrapMode.Wrap;
            desc.verticalOverflow = VerticalWrapMode.Overflow;
            desc.text = data[i][2];

            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.normalColor = ButtonColor;
            colors.highlightedColor = ButtonHover;
            colors.pressedColor = ButtonSelected;
            colors.selectedColor = ButtonHover;
            colors.disabledColor = new Color(0.1f, 0.1f, 0.12f, 0.6f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.1f;

            int captured = i;
            var btn = b.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.colors = colors;
            btn.onClick.AddListener(() => Choose(branches[captured]));
            buttons.Add(b.gameObject);
        }
    }

    private Text CreateText(Transform parent, string name, Vector2 anchoredPos, Vector2 sizeDelta, int fontSize, FontStyle style, TextAnchor anchor, Color color)
    {
        var rect = CreateRect(name, parent);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = anchoredPos;
        var t = rect.gameObject.AddComponent<Text>();
        t.font = uiFont; t.fontSize = fontSize; t.fontStyle = style;
        t.alignment = anchor; t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = true;
        return t;
    }

    private RectTransform CreateRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private void Choose(WeaponBranch branch)
    {
        if (weaponSystem == null) weaponSystem = Object.FindFirstObjectByType<WeaponSystem>();
        if (weaponSystem == null) return;
        weaponSystem.ChooseBranch(branch);
        // Пауза снимается в следующем кадре (в Update): иначе в этом же кадре
        // нажатая клавиша 1–4 успела бы сработать как горячая клавиша постройки.
        root.SetActive(false);
    }

#if UNITY_EDITOR
    public int SortingOrderForTests => canvas != null ? canvas.sortingOrder : -1;
    public bool OverlayVisibleForTests => root != null && root.activeSelf;
    public bool PausedByChoiceForTests => pausedByChoice;
    public int ButtonCountForTests => buttons.Count;

    public void ClickBranchButtonForTests(int index)
    {
        if (index < 0 || index >= buttons.Count || buttons[index] == null) return;
        Button button = buttons[index].GetComponent<Button>();
        if (button != null && button.onClick != null) button.onClick.Invoke();
    }
#endif
}
