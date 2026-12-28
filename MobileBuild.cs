/// <summary>
/// Признак мобильной сборки. Символ YANDEX_MOBILE выставляет
/// BuildYandexGames.BuildMobile(), поэтому обычная WebGL-сборка для ПК
/// остаётся без touch-управления.
/// </summary>
public static class MobileBuild
{
#if YANDEX_MOBILE
    public const bool IsMobile = true;
#else
    public const bool IsMobile = false;
#endif
}
