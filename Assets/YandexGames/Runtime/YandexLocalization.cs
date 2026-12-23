using System.Collections.Generic;
using UnityEngine;

namespace YandexGames
{
    /// <summary>
    /// Localization for the Yandex-specific UI (ads, revive, bonus). The game
    /// declares RU and EN, so every other platform language falls back to EN
    /// to stay consistent with the in-game texts.
    /// </summary>
    public static class YandexLocalization
    {
        public static string Language { get; private set; } = "ru";

        private static readonly Dictionary<string, Dictionary<string, string>> Strings =
            new Dictionary<string, Dictionary<string, string>>
            {
                ["ru"] = new Dictionary<string, string>
                {
                    ["revive_button"] = "СМОТРЕТЬ РЕКЛАМУ\nИ ПРОДОЛЖИТЬ",
                    ["revive_loading"] = "Загружаем рекламу...",
                    ["revive_failed"] = "Реклама недоступна. Попробуй ещё раз.",
                    ["revive_reward"] = "Возвращаемся в бой!",
                    ["restart_ad"] = "Загружаем рекламу...",
                    ["wave_bonus"] = "РЕКЛАМА: РЕМОНТ И ЛЕЧЕНИЕ",
                    ["wave_bonus_done"] = "РЕМОНТ И ЛЕЧЕНИЕ ПОЛУЧЕНЫ",
                    ["wave_bonus_failed"] = "Реклама недоступна",
                    ["ad_unavailable"] = "Реклама недоступна",
                    ["menu_banner"] = "",
                    ["leaderboard"] = "ЛИДЕРБОРД",
                },
                ["en"] = new Dictionary<string, string>
                {
                    ["revive_button"] = "WATCH AN AD\nAND CONTINUE",
                    ["revive_loading"] = "Loading ad...",
                    ["revive_failed"] = "The ad is unavailable. Try again.",
                    ["revive_reward"] = "Back to the fight!",
                    ["restart_ad"] = "Loading ad...",
                    ["wave_bonus"] = "WATCH AD: REPAIR AND HEAL",
                    ["wave_bonus_done"] = "REPAIR AND HEAL RECEIVED",
                    ["wave_bonus_failed"] = "Ad unavailable",
                    ["ad_unavailable"] = "Ad unavailable",
                    ["menu_banner"] = "",
                    ["leaderboard"] = "LEADERBOARD",
                },
            };

        public static void SetLanguage(string language)
        {
            string normalized = Normalize(language);
            Language = normalized == "ru" ? "ru" : "en";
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

        public static string Get(string key, params object[] args)
        {
            Dictionary<string, string> table = Strings.TryGetValue(Language, out Dictionary<string, string> current)
                ? current
                : Strings["ru"];
            if (!table.TryGetValue(key, out string value) && !Strings["ru"].TryGetValue(key, out value))
            {
                value = key;
            }
            if (args != null && args.Length > 0)
            {
                try { value = string.Format(value, args); }
                catch { }
            }
            return value;
        }
    }
}
