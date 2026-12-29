using UnityEngine;

/// <summary>
/// Раскладка экранного управления мобильной сборки. Выбирается в меню паузы
/// и сохраняется в PlayerPrefs, чтобы не сбрасываться между запусками.
/// </summary>
public static class MobileControlLayout
{
    public const string PrefsKey = "MobileControlLayout";
    public const int Count = 3;

    public const int Standard = 0; // джойстик слева, удар/нож справа, постройки слева над джойстиком
    public const int Mirrored = 1; // зеркально для левши: джойстик справа, удар/нож слева
    public const int Combat = 2;   // джойстик слева, удар/нож справа, постройки по центру внизу

    private static bool loaded;
    private static int current;

    public static int Current
    {
        get
        {
            EnsureLoaded();
            return current;
        }
    }

    private static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        current = Mathf.Clamp(PlayerPrefs.GetInt(PrefsKey, Standard), 0, Count - 1);
    }

    /// <summary>Переключает раскладку по кругу и сохраняет выбор.</summary>
    public static int Cycle()
    {
        EnsureLoaded();
        Set((current + 1) % Count);
        return current;
    }

    public static void Set(int layout)
    {
        EnsureLoaded();
        current = Mathf.Clamp(layout, 0, Count - 1);
        PlayerPrefs.SetInt(PrefsKey, current);
        PlayerPrefs.Save();
    }

    public static string GetDisplayName(int layout)
    {
        switch (Mathf.Clamp(layout, 0, Count - 1))
        {
            case Mirrored: return Localization.T("Зеркальная");
            case Combat: return Localization.T("Боевая");
            default: return Localization.T("Стандартная");
        }
    }

    public static string GetDescription(int layout)
    {
        switch (Mathf.Clamp(layout, 0, Count - 1))
        {
            case Mirrored:
                return Localization.T("Джойстик справа, удар и нож слева, постройки над джойстиком");
            case Combat:
                return Localization.T("Джойстик слева, удар справа, кнопки построек внизу по центру");
            default:
                return Localization.T("Джойстик слева, удар и нож справа, постройки над джойстиком");
        }
    }
}
