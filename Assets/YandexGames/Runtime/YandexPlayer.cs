using System;
using UnityEngine;

namespace YandexGames
{
    /// <summary>Player identity exposed by the Yandex SDK.</summary>
    public static class YandexPlayer
    {
        public static bool IsAuthorized { get; private set; }
        public static string Id { get; private set; } = string.Empty;
        public static string Name { get; private set; } = string.Empty;
        public static string Photo { get; private set; } = string.Empty;
        public static string Signature { get; private set; } = string.Empty;
        public static string Language { get; private set; } = "ru";

        public static string DisplayName =>
            string.IsNullOrEmpty(Name) ? Localization.T("Игрок") : Name;

        public static long ServerNowMs =>
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ServerTimeOffsetMs;

        public static long ServerTimeOffsetMs { get; private set; }

        public static void Refresh()
        {
            IsAuthorized = YandexBridge.PlayerAuthorized;
            Id = YandexBridge.PlayerId ?? string.Empty;
            Name = YandexBridge.PlayerName ?? string.Empty;
            Photo = YandexBridge.PlayerPhoto ?? string.Empty;
            Signature = YandexBridge.PlayerSignature ?? string.Empty;
            Language = YandexLocalization.Normalize(YandexBridge.Language);

            if (YandexBridge.ServerTimeMs > 0)
            {
                ServerTimeOffsetMs =
                    YandexBridge.ServerTimeMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }
        }

        /// <summary>Returns the current Yandex server time in milliseconds.</summary>
        public static long ServerNow()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ServerTimeOffsetMs;
        }

        public static void OpenAuthDialog(Action<bool> callback)
        {
            YandexBridge.OpenAuthDialog(result =>
            {
                if (result != null && result.Ok)
                {
                    Refresh();
                    callback?.Invoke(IsAuthorized);
                }
                else
                {
                    callback?.Invoke(false);
                }
            });
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsAuthorized = false;
            Id = string.Empty;
            Name = string.Empty;
            Photo = string.Empty;
            Signature = string.Empty;
            Language = "ru";
            ServerTimeOffsetMs = 0;
        }
    }
}
