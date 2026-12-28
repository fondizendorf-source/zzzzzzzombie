using UnityEngine;

/// <summary>
/// Определяет мобильный режим управления.
/// YANDEX_MOBILE принудительно включает его для мобильной сборки Яндекс Игр.
/// Для обычной WebGL-сборки дополнительно проверяем реальное устройство:
/// это включает сенсорный интерфейс при открытии GitHub Pages на телефоне.
/// </summary>
public static class MobileBuild
{
    public static bool IsMobile
    {
        get
        {
#if YANDEX_MOBILE
            return true;
#else
            return Application.isMobilePlatform ||
                   (!Application.isEditor && Input.touchSupported);
#endif
        }
    }
}
