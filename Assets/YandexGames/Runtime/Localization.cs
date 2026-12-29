using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Лёгкая локализация UI без изменения сцены: переводятся строки, которые
/// создаются кодом. Русский — основной язык, английский включается по
/// ysdk.environment.i18n.lang. Динамические строки (волны, ресурсы, рекорды,
/// постройки, ремонт и улучшения) переводятся регулярными шаблонами.
/// </summary>
public static class Localization
{
    public static string Language { get; private set; } = "ru";
    public static bool IsEnglish => Language == "en";

    /// <summary>Растёт при смене языка: HUD по этому счётчику обновляют подписи.</summary>
    public static int Version { get; private set; }

    private static readonly Dictionary<string, string> RussianToEnglish =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // ---- pause menu ----
            ["ПАУЗА"] = "PAUSED",
            ["Громкость"] = "Volume",
            ["Чувствительность камеры"] = "Camera sensitivity",
            ["Разрешение"] = "Resolution",
            ["Режим экрана"] = "Display mode",
            ["Оконный"] = "Windowed",
            ["Безрамочный"] = "Borderless",
            ["Полный экран"] = "Fullscreen",
            ["Продолжить"] = "Resume",
            ["Начать заново"] = "Restart",
            ["Выйти из игры"] = "Quit game",
            ["Лидерборд"] = "Leaderboard",
            ["Esc — продолжить игру   •   F10 — выйти"] = "Esc — resume   •   F10 — quit",
            ["Esc — продолжить игру"] = "Esc — resume",
            ["Нажми «Продолжить», чтобы вернуться"] = "Tap Resume to return",
            ["Волна: "] = "Wave: ",
            ["   •   Рекорд: "] = "   •   Best: ",
            ["РЕКЛАМА: РЕМОНТ И ЛЕЧЕНИЕ"] = "WATCH AD: REPAIR AND HEAL",
            ["РЕМОНТ И ЛЕЧЕНИЕ ПОЛУЧЕНЫ"] = "REPAIR AND HEAL RECEIVED",

            // ---- death screen ----
            ["ТЫ ПОГИБ"] = "YOU DIED",
            ["Зомби добрались до тебя"] = "The zombies got you",
            ["НОВЫЙ РЕКОРД!"] = "NEW RECORD!",
            ["Заново"] = "Restart",
            ["или нажми R"] = "or press R",
            ["или нажми «Заново»"] = "or tap Restart",

            // ---- upgrades: categories ----
            ["ВОИН"] = "WARRIOR",
            ["ИНЖЕНЕР"] = "ENGINEER",
            ["ЭКОНОМИКА"] = "ECONOMY",
            ["ВЫЖИВАНИЕ"] = "SURVIVAL",

            // ---- upgrades: panel ----
            ["ВОЛНА "] = "WAVE ",
            [" ОТБИТА"] = " CLEARED",
            ["Выбери одно улучшение"] = "Choose one upgrade",
            ["Выбери улучшение. После этого можно сменить оружие: Z/X/C/V/F"] =
                "Choose an upgrade. After that you can change weapon: Z/X/C/V/F",
            ["Выбери улучшение. После этого можно сменить оружие кнопкой «ОРУЖИЕ»"] =
                "Choose an upgrade. After that you can change weapon with the WEAPON button",
            ["Улучшений за забег: "] = "Upgrades this run: ",
            ["   •   Урон +"] = "   •   Damage +",
            ["   •   Здоровье +"] = "   •   Health +",
            ["ВЗЯТЬ"] = "TAKE",

            // ---- upgrades: warrior cards ----
            ["ТОЧНЫЙ УДАР"] = "PRECISE STRIKE",
            ["Урон оружия\n+18%"] = "Weapon damage\n+18%",
            ["БЫСТРЫЙ ВЗМАХ"] = "QUICK SWING",
            ["Скорость атаки\n+10%"] = "Attack speed\n+10%",
            ["ШИРОКИЙ ЗАМАХ"] = "WIDE SWING",
            ["Радиус удара\n+8%"] = "Attack radius\n+8%",

            // ---- upgrades: engineer cards ----
            ["Крепкие укрепления"] = "Sturdy Fortifications",
            ["Здоровье построек\n+20% и ремонт"] = "Building health\n+20% and repair",
            ["Меткий расчёт"] = "Precise Calculation",
            ["Урон башен +20%\nСкорость стрельбы +8%"] = "Turret damage +20%\nFire rate +8%",
            ["Экстренный ремонт"] = "Emergency Repair",
            ["Ремонт дешевле на 20%\nВосстановление 25% прочности"] =
                "Repairs 20% cheaper\nRestores 25% durability",
            ["УСИЛЕННЫЕ БОЛТЫ"] = "REINFORCED BOLTS",
            ["Урон башен\n+20%"] = "Turret damage\n+20%",
            ["Броня для построек"] = "Building Armor",
            ["Сопротивление урону\n+10%"] = "Damage resistance\n+10%",

            // ---- upgrades: economy cards ----
            ["Эффективное производство"] = "Efficient Production",
            ["Добыча дерева и камня\n+25%"] = "Wood and stone output\n+25%",
            ["МАРОДЁР"] = "LOOTER",
            ["Золото с зомби\n+20%"] = "Gold from zombies\n+20%",

            // ---- upgrades: survival cards ----
            ["КРЕПКОЕ ТЕЛО"] = "TOUGH BODY",
            ["Максимум здоровья\n+25 и лечение"] = "Max health\n+25 and heal",
            ["РЕГЕНЕРАЦИЯ"] = "REGENERATION",
            ["Восстановление HP\n+50%"] = "HP regeneration\n+50%",
            ["Стойкость"] = "Resilience",
            ["Получаемый урон\n-8%"] = "Damage taken\n-8%",

            // ---- wave HUD ----
            ["ВОЛНЫ ОСТАНОВЛЕНЫ"] = "WAVES STOPPED",
            ["ПОДГОТОВЬСЯ"] = "GET READY",
            [" — МИНИ-БОСС"] = " — MINI-BOSS",
            [" — СМЕНА ОРУЖИЯ"] = " — WEAPON SWAP",
            ["Волна отбита! Следующая через "] = "Wave cleared! Next in ",
            ["Зомби идут... Осталось: "] = "Zombies incoming... Left: ",
            ["Осталось зомби: "] = "Zombies left: ",
            ["Рекорд: "] = "Best: ",
            [" сек"] = " s",
            ["   •   Оружие: Z/X/C/V/F"] = "   •   Weapon: Z/X/C/V/F",
            ["   •   Оружие: кнопка"] = "   •   Weapon: button",
            ["Первая волна через "] = "First wave in ",

            // ---- resource HUD / build UI ----
            ["Золото: "] = "Gold: ",
            ["Дерево: "] = "Wood: ",
            ["Камень: "] = "Stone: ",
            ["Построено: "] = "Built: ",
            ["Постройка"] = "Building",
            ["ПОСТРОЙКИ (B)"] = "BUILDINGS (B)",
            ["ПОСТРОЙКИ"] = "BUILDINGS",
            ["Не хватает: "] = "Missing: ",
            ["Склад: макс. ур. "] = "Storage: max lvl ",
            ["Склад ур. "] = "Storage lvl ",
            [" зол. (H)"] = " gold (H)",
            ["Без построек"] = "No buildings",
            ["Ремонт не нужен"] = "Repair not needed",
            ["Макс. уровень"] = "Max level",
            ["ЛКМ — поставить    •    Q / E — повернуть    •    ПКМ / Esc — отмена"] =
                "LMB — place    •    Q / E — rotate    •    RMB / Esc — cancel",
            ["B — меню построек    •    1–6 — выбор    •    ПКМ — выбрать постройку    •    G — метка"] =
                "B — build menu    •    1–6 — select    •    RMB — select building    •    G — mark",
            ["ЛКМ — выбрать    •    1–6 — быстрый выбор    •    B / Esc / ПКМ — закрыть"] =
                "LMB — select    •    1–6 — quick select    •    B / Esc / RMB — close",
            ["Коснись постройки    •    Центр — закрыть"] =
                "Tap a building    •    Center to close",
            ["Джойстик — движение    •    Свайп — камера    •    «СТРОИТЬ» — постройки"] =
                "Joystick — move    •    Swipe — camera    •    BUILD — buildings",
            ["Тап по земле — поставить    •    Кнопки — повернуть    •    «ОТМЕНА» — убрать"] =
                "Tap the ground to place    •    Buttons rotate    •    CANCEL to stop",

            // ---- mobile controls ----
            ["УДАР"] = "ATTACK",
            ["НОЖ"] = "KNIFE",
            ["СТРОИТЬ"] = "BUILD",
            ["МЕТКА"] = "MARK",
            ["ВЫБОР"] = "SELECT",
            ["ВЛЕВО"] = "LEFT",
            ["ВПРАВО"] = "RIGHT",
            ["ОТМЕНА"] = "CANCEL",
            ["ОРУЖИЕ: "] = "WEAPON: ",
            ["ВЫБЕРИ ОРУЖИЕ"] = "CHOOSE WEAPON",
            ["ПОВЕРНИ ТЕЛЕФОН"] = "ROTATE YOUR PHONE",
            ["Игра работает в горизонтальной ориентации"] = "The game runs in landscape orientation",
            ["Нажми на землю, чтобы поставить"] = "Tap the ground to place",
            ["Нажми на землю"] = "Tap the ground",
            ["Тап по земле — поставить"] = "Tap the ground to place",
            ["ПОСТАВИТЬ"] = "PLACE",
            ["Тап — поставить • Перетащи призрак и нажми ПОСТАВИТЬ"] =
                "Tap to place • Drag the ghost and press PLACE",
            ["Раскладка управления"] = "Control layout",
            ["Стандартная"] = "Standard",
            ["Зеркальная"] = "Mirrored",
            ["Боевая"] = "Combat",
            ["Джойстик слева, удар и нож справа, постройки над джойстиком"] =
                "Joystick left, attack and knife right, buildings above joystick",
            ["Джойстик справа, удар и нож слева, постройки над джойстиком"] =
                "Joystick right, attack and knife left, buildings above joystick",
            ["Джойстик слева, удар справа, кнопки построек внизу по центру"] =
                "Joystick left, attack right, build buttons bottom center",

            // ---- building names ----
            ["Деревянная башня"] = "Wooden tower",
            ["Каменная баррикада"] = "Stone barricade",
            ["Баллиста"] = "Ballista",
            ["Шипы"] = "Spikes",
            ["Лесопилка"] = "Sawmill",
            ["Каменоломня"] = "Quarry",
            ["дерево"] = "wood",
            ["камень"] = "stone",

            // ---- build statuses and errors ----
            ["Нет построек"] = "No buildings",
            ["Постройка не выбрана"] = "No building selected",
            ["Постройка не повреждена"] = "Building is not damaged",
            ["Не удалось отремонтировать"] = "Failed to repair",
            ["Не удалось улучшить"] = "Failed to upgrade",
            ["Не удалось улучшить склад"] = "Failed to upgrade storage",
            ["Максимальный уровень"] = "Max level",
            ["Максимальный уровень склада"] = "Storage is at max level",
            ["Только в лесной зоне"] = "Forest zone only",
            ["Только в скальной зоне"] = "Rocky zone only",
            ["Лесопилку можно строить только в лесной зоне"] =
                "Sawmill can only be built in a forest zone",
            ["Каменоломню можно строить только в скальной зоне"] =
                "Quarry can only be built in a rocky zone",
            ["Не хватает ресурсов: "] = "Not enough resources: ",
            ["Наведите курсор на землю"] = "Point the cursor at the ground",
            ["Здесь уже что-то стоит"] = "Something is already here",
            ["Префаб постройки не назначен: "] = "Building prefab is missing: ",

            // ---- health / weapon / knives HUD ----
            ["ЗДОРОВЬЕ"] = "HEALTH",
            ["ОРУЖИЕ"] = "WEAPON",
            ["МЕТАТЕЛЬНЫЕ НОЖИ"] = "THROWING KNIVES",
            ["Оружие не найдено"] = "Weapon not found",
            ["Z / X / C / V / F — выбор до первой волны"] = "Z / X / C / V / F — choose before the first wave",
            ["ОРУЖИЕ — СМЕНА ДОСТУПНА"] = "WEAPON — SWAP AVAILABLE",
            ["Z / X / C / V / F — сменить до следующей волны"] = "Z / X / C / V / F — change before the next wave",
            ["ОРУЖИЕ — ВЫБЕРИ ДО БОЯ"] = "WEAPON — CHOOSE BEFORE BATTLE",
            ["ОРУЖИЕ — ВЫБОР ЗАКРЫТ"] = "WEAPON — SELECTION CLOSED",
            ["Следующая смена — после 10-й волны"] = "Next swap — after wave 10",
            ["Нет ножей — пополняй убийствами"] = "No knives — earn them with kills",
            ["ПКМ — бросок · колющий урон"] = "RMB — throw · piercing damage",
            ["Роль: "] = "Role: ",
            ["Игрок"] = "Player",

            // ---- weapon role descriptions ----
            ["Быстрое комбо, кровотечение и усиленный третий удар. Минус: короткая дистанция, всего 3 цели."] =
                "Fast combo, bleeding and a stronger third hit. Downside: short reach, only 3 targets.",
            ["Широкая дуга и пробой брони, до 5 целей. Минус: медленные замахи, промах дорого стоит."] =
                "Wide arc and armor piercing, up to 5 targets. Downside: slow swings, a miss is costly.",
            ["Длинный колющий удар, игнорирует щит и сильнее бьёт боссов. Минус: узкий сектор и только одна цель."] =
                "Long piercing strike, ignores shields and hits bosses harder. Downside: narrow arc and only one target.",
            ["Третий удар — вихрь на 360°, сильный стан и все цели вокруг. Минус: самый медленный, комбо требует терпения."] =
                "Third hit is a 360° whirlwind with heavy stagger and all targets around. Downside: the slowest, the combo takes patience.",
            ["Стреляет стрелами по центру экрана: дальний бой без замаха. Минус: одна цель за выстрел и нужен глазомер."] =
                "Fires arrows at the screen center: ranged combat without a wind-up. Downside: one target per shot and you need good aim.",

            // ---- buffs ----
            ["БАФФ"] = "BUFF",
            ["Получен бафф: "] = "Buff received: ",
            ["Двойное оружие"] = "Dual wield",
            ["Бессмертие"] = "Immortality",
            ["Огненное оружие"] = "Fire weapon",
            ["Заморозка"] = "Freeze",
            ["Вторая рука наносит удар вторым оружием: суммарный урон x2, +35% скорость атаки и +2 цели."] =
                "The second hand strikes with a second weapon: x2 total damage, +35% attack speed and +2 targets.",
            ["Урон по игроку не проходит, пока действует бафф."] =
                "The player takes no damage while the buff is active.",
            ["Удары и стрелы поджигают врагов."] = "Hits and arrows set enemies on fire.",
            ["Все враги замирают, а попадания продлевают заморозку."] =
                "All enemies freeze, and hits extend the freeze.",

            // ---- leaderboard ----
            ["ЛИДЕРБОРД"] = "LEADERBOARD",
            ["ЛУЧШИЕ ИГРОКИ"] = "TOP PLAYERS",
            ["МЕСТО"] = "RANK",
            ["ИГРОК"] = "PLAYER",
            ["ВОЛНЫ"] = "WAVES",
            ["Яндекс Игры"] = "Yandex Games",
            ["Сервер игры"] = "Game server",
            ["ЗАКРЫТЬ"] = "CLOSE",
            ["ОБНОВИТЬ"] = "REFRESH",
            ["Загрузка..."] = "Loading...",
            ["Пока нет результатов"] = "No results yet",
            ["Войдите через Яндекс, чтобы увидеть общий рейтинг"] =
                "Sign in with Yandex to see the global rating",
            ["Сервер недоступен"] = "Server is unavailable",
            ["Ты: "] = "You: ",
            ["место"] = "rank",
            ["волн"] = "waves",
            ["СМОТРЕТЬ РЕКЛАМУ\nИ ПРОДОЛЖИТЬ"] = "WATCH AN AD\nAND CONTINUE",
            ["Загружаем рекламу..."] = "Loading ad...",
            ["Реклама недоступна. Попробуй ещё раз."] = "The ad is unavailable. Try again.",
            ["Возвращаемся в бой!"] = "Back to the fight!",
            ["Реклама недоступна"] = "Ad unavailable",

            // ---- weapon / damage words used inside composite HUD lines ----
            ["Меч"] = "Sword",
            ["Двуручный меч"] = "Greatsword",
            ["Копьё"] = "Spear",
            ["Боевой молот"] = "War hammer",
            ["Лук"] = "Bow",
            ["Дуэлянт"] = "Duelist",
            ["Сокрушитель"] = "Crusher",
            ["Скайрмишер"] = "Skirmisher",
            ["Танк"] = "Tank",
            ["Стрелок"] = "Archer",
            ["колющий"] = "piercing",
            ["тупой"] = "blunt",
            ["режущий"] = "slashing",
            ["огненный"] = "fire",
            ["дальний бой"] = "ranged",
            ["стрелы"] = "arrows",
            ["все цели"] = "all targets",
        };

    private sealed class Rule
    {
        public readonly Regex Pattern;
        public readonly string Replacement;

        public Rule(string pattern, string replacement)
        {
            Pattern = new Regex(pattern, RegexOptions.CultureInvariant);
            Replacement = replacement;
        }
    }

    private static readonly Rule[] Rules =
    {
        // pause / death / upgrade dynamic lines
        new Rule(@"^Волна: (\d+)   •   Рекорд: (\d+)$", "Wave: $1   •   Best: $2"),
        new Rule(@"^Рекорд: (\d+)$", "Best: $1"),
        new Rule(@"^ВОЛНА (\d+)$", "WAVE $1"),
        new Rule(@"^ВОЛНА (\d+) — МИНИ-БОСС$", "WAVE $1 — MINI-BOSS"),
        new Rule(@"^ВОЛНА (\d+) — СМЕНА ОРУЖИЯ$", "WAVE $1 — WEAPON SWAP"),
        new Rule(@"^ВОЛНА (\d+) ОТБИТА$", "WAVE $1 CLEARED"),
        new Rule(@"^Первая волна через (\d+) сек(   •   Рекорд: \d+)?$", "First wave in $1 s$2"),
        new Rule(@"^Волна отбита! Следующая через (\d+) сек   •   Оружие: кнопка(   •   Рекорд: \d+)?$",
            "Wave cleared! Next in $1 s   •   Weapon: button$2"),
        new Rule(@"^Волна отбита! Следующая через (\d+) сек(   •   Оружие: Z/X/C/V/F)?(   •   Рекорд: \d+)?$",
            "Wave cleared! Next in $1 s$2$3"),
        new Rule(@"^Зомби идут\.\.\. Осталось: (\d+)(   •   Рекорд: \d+)?$", "Zombies incoming... Left: $1$2"),
        new Rule(@"^Осталось зомби: (\d+)(   •   Рекорд: \d+)?$", "Zombies left: $1$2"),
        new Rule(@"^Улучшений за забег: (\d+)   •   Урон \+(\d+)%   •   Здоровье \+(\d+)$",
            "Upgrades this run: $1   •   Damage +$2%   •   Health +$3"),
        new Rule(@"^Зомби добрались до тебя\nВолна (\d+)   •   Рекорд: (\d+)(\nНОВЫЙ РЕКОРД!)?$",
            "The zombies got you\nWave $1   •   Best: $2$3"),

        // resources and storage
        new Rule(@"^Золото: (\d+)$", "Gold: $1"),
        new Rule(@"^Дерево: (\d+)$", "Wood: $1"),
        new Rule(@"^Камень: (\d+)$", "Stone: $1"),
        new Rule(@"^Дерево: (\d+)/(\d+) \(\+([\d.,]+)/с\)$", "Wood: $1/$2 (+$3/s)"),
        new Rule(@"^Камень: (\d+)/(\d+) \(\+([\d.,]+)/с\)$", "Stone: $1/$2 (+$3/s)"),
        new Rule(@"^Дерево: (\d+)/(\d+)$", "Wood: $1/$2"),
        new Rule(@"^Камень: (\d+)/(\d+)$", "Stone: $1/$2"),
        new Rule(@"^Склад: макс\. ур\. (\d+)$", "Storage: max lvl $1"),
        new Rule(@"^Склад ур\. (\d+) • (\d+) зол\. \(H\)$", "Storage lvl $1 • $2 gold (H)"),
        new Rule(@"^Построено: (.+)$", "Built: $1"),

        // building cost / missing resource combinations
        new Rule(@"^(\d+) зол\.$", "$1 gold"),
        new Rule(@"^(\d+) дер\.$", "$1 wood"),
        new Rule(@"^(\d+) кам\.$", "$1 stone"),
        new Rule(@"^(\d+) зол\. \+ (\d+) дер\.$", "$1 gold + $2 wood"),
        new Rule(@"^(\d+) зол\. \+ (\d+) кам\.$", "$1 gold + $2 stone"),
        new Rule(@"^(\d+) дер\. \+ (\d+) кам\.$", "$1 wood + $2 stone"),
        new Rule(@"^(\d+) кам\. \+ (\d+) дер\.$", "$1 stone + $2 wood"),
        new Rule(@"^(\d+) зол\. \+ (\d+) дер\. \+ (\d+) кам\.$", "$1 gold + $2 wood + $3 stone"),

        // selected building panel / build statuses
        new Rule(@"^ • ур\. (\d+)/(\d+)$", " • lvl $1/$2"),
        new Rule(@"^Прочность: (\d+) / (\d+)$", "Durability: $1 / $2"),
        new Rule(@"^Ремонт: (\d+) зол\. \(R\)$", "Repair: $1 gold (R)"),
        new Rule(@"^Улучшить: (\d+) зол\. \(U\)$", "Upgrade: $1 gold (U)"),
        new Rule(@"^Ремонт: не хватает (\d+) зол\.$", "Repair: need $1 more gold"),
        new Rule(@"^Улучшение: не хватает (\d+) зол\.$", "Upgrade: need $1 more gold"),
        new Rule(@"^Отремонтировано: (.+)$", "Repaired: $1"),
        new Rule(@"^Улучшено: (.+) \(ур\. (\d+)\)$", "Upgraded: $1 (lvl $2)"),
        new Rule(@"^Склад улучшен: ур\. (\d+)$", "Storage upgraded: lvl $1"),
        new Rule(@"^Не хватает ресурсов: (.+)$", "Not enough resources: $1"),
        new Rule(@"^Префаб постройки не назначен: (.+)$", "Building prefab is missing: $1"),

        // HUD counters
        new Rule(@"^(\d+) цель$", "$1 target"),
        new Rule(@"^(\d+) цели$", "$1 targets"),
        new Rule(@"^(\d+) целей$", "$1 targets"),
        new Rule(@"^урон (\d+)   радиус ([\d.,]+) м   (.+)$", "damage $1   radius $2 m   $3"),
        new Rule(@"^<b>Роль: (.+)</b>\n(.+)$", "<b>Role: $1</b>\n$2"),

        // new Yandex UI
        new Rule(@"^Ты: (\d+)   •   ([\d-]+) (волн|волна|волны)$", "You: $1   •   $2 waves"),
    };

    public static void SetLanguage(string language)
    {
        string normalized = Normalize(language);
        string value = normalized == "ru" ? "ru" : "en";
        if (value == Language) return;

        Language = value;
        Version++;
    }

    public static string Normalize(string language)
    {
        if (string.IsNullOrEmpty(language)) return "ru";
        string value = language.Trim().ToLowerInvariant();
        int dash = value.IndexOf('-');
        if (dash > 0) value = value.Substring(0, dash);
        int underscore = value.IndexOf('_');
        if (underscore > 0) value = value.Substring(0, underscore);
        return value;
    }

    /// <summary>Переводит готовую строку. В русском режиме возвращает её без изменений.</summary>
    public static string T(string text)
    {
        if (string.IsNullOrEmpty(text) || Language == "ru") return text;

        // Составные строки (статус + причина, «Построено: <название>») требуют
        // нескольких проходов: сначала правило/словарь, затем термины.
        string result = text;

        for (int pass = 0; pass < 4; pass++)
        {
            string before = result;

            if (RussianToEnglish.TryGetValue(result, out string exact))
            {
                result = exact;
            }
            else
            {
                bool ruleApplied = false;
                foreach (Rule rule in Rules)
                {
                    if (!rule.Pattern.IsMatch(result)) continue;
                    result = rule.Pattern.Replace(result, rule.Replacement);
                    ruleApplied = true;
                    break;
                }

                if (!ruleApplied)
                {
                    result = ApplyFallbackReplacements(result);
                }
            }

            if (!ContainsCyrillic(result)) return result;
            if (result == before && pass > 0) return result;
        }

        return result;
    }

    private static string ApplyFallbackReplacements(string text)
    {
        if (!ContainsCyrillic(text)) return text;

        // Смешанные строки вроде списка оружия: заменяем отдельные термины.
        string result = text;
        result = result.Replace("Не хватает ресурсов:", "Not enough resources:");
        result = result.Replace("Префаб постройки не назначен:", "Building prefab is missing:");
        result = result.Replace("Построено:", "Built:");
        result = result.Replace("Деревянная башня", "Wooden tower");
        result = result.Replace("Каменная башня", "Stone tower");
        result = result.Replace("Каменная баррикада", "Stone barricade");
        result = result.Replace("Баллиста", "Ballista");
        result = result.Replace("Шипы", "Spikes");
        result = result.Replace("Каменоломня", "Quarry");
        result = result.Replace("Лесопилка", "Sawmill");
        result = result.Replace("Двуручный меч", "Greatsword");
        result = result.Replace("Боевой молот", "War hammer");
        result = result.Replace("все цели", "all targets");
        result = Regex.Replace(result, @"(\d+)\s+цель\b", "$1 target");
        result = Regex.Replace(result, @"(\d+)\s+цели\b", "$1 targets");
        result = Regex.Replace(result, @"(\d+)\s+целей\b", "$1 targets");
        result = result.Replace("Скорость атаки", "Attack speed");
        result = result.Replace("Скорость стрельбы", "Fire rate");
        result = result.Replace("Радиус удара", "Attack radius");
        result = result.Replace("Максимум здоровья", "Max health");
        result = result.Replace("Восстановление HP", "HP regeneration");
        result = result.Replace("Добыча дерева и камня", "Wood and stone output");
        result = result.Replace("Сопротивление урону", "Damage resistance");
        result = result.Replace("Получаемый урон", "Damage taken");
        result = result.Replace("Золото с зомби", "Gold from zombies");
        result = result.Replace("Здоровье построек", "Building health");
        result = result.Replace("Урон башен", "Turret damage");
        result = result.Replace("Урон оружия", "Weapon damage");
        result = result.Replace("Роль: ", "Role: ");
        result = result.Replace("урон ", "damage ");
        result = result.Replace("радиус ", "radius ");
        result = result.Replace(" м", " m");
        result = result.Replace("вихрь", "whirlwind");
        result = result.Replace("колющий", "piercing");
        result = result.Replace("тупой", "blunt");
        result = result.Replace("режущий", "slashing");
        result = result.Replace("Прочность", "Durability");
        result = result.Replace("Улучшение", "Upgrade");
        result = result.Replace("Улучшить", "Upgrade");
        result = result.Replace("Ремонт", "Repair");
        result = result.Replace("Склад", "Storage");
        result = result.Replace("зол.", "gold");
        result = result.Replace("дер.", "wood");
        result = result.Replace("кам.", "stone");
        result = result.Replace("ур.", "lvl");
        result = result.Replace("не хватает", "need");
        result = result.Replace("Меч", "Sword");
        result = result.Replace("Копьё", "Spear");
        result = result.Replace("Лук", "Bow");
        result = result.Replace("Дуэлянт", "Duelist");
        result = result.Replace("Сокрушитель", "Crusher");
        result = result.Replace("Скайрмишер", "Skirmisher");
        result = result.Replace("Танк", "Tank");
        result = result.Replace("Стрелок", "Archer");
        result = result.Replace("огненный", "fire");
        result = result.Replace("дальний бой", "ranged");
        result = result.Replace("стрелы", "arrows");
        result = result.Replace("Двойное оружие", "Dual wield");
        result = result.Replace("Бессмертие", "Immortality");
        result = result.Replace("Огненное оружие", "Fire weapon");
        result = result.Replace("Заморозка", "Freeze");
        return result;
    }

    public static string Format(string template, params object[] args)
    {
        string translated = T(template);
        if (args == null || args.Length == 0) return translated;
        try { return string.Format(translated, args); }
        catch { return translated; }
    }

    private static bool ContainsCyrillic(string value)
    {
        foreach (char c in value)
        {
            if (c >= 'А' && c <= 'я') return true;
            if (c == 'Ё' || c == 'ё') return true;
        }
        return false;
    }
}
