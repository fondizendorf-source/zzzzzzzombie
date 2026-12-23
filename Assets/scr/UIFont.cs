using UnityEngine;

/// <summary>
/// Общий шрифт HUD. Встроенный LegacyRuntime.ttf в WebGL содержит только
/// латиницу, поэтому кириллица пропадала в собранной игре. Берём Inter
/// (SIL OFL) из Resources: он покрывает RU и EN, а встроенный шрифт
/// остаётся резервом для редактора и нестандартных сборок.
/// </summary>
public static class UIFont
{
    private static Font cached;
    private static bool loaded;

    public static Font Get()
    {
        if (loaded) return cached;
        loaded = true;

        cached = Resources.Load<Font>("Fonts/Inter-Regular");

        if (cached == null)
        {
            try { cached = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        }

        if (cached == null)
        {
            try { cached = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        }

        if (cached == null)
        {
            Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
            if (fonts != null && fonts.Length > 0) cached = fonts[0];
        }

        return cached;
    }
}
