using UnityEngine;

namespace YandexGames
{
    /// <summary>
    /// Project-level integration settings. Create the asset from
    /// "Yandex Games / Setup Project" or place it at
    /// Assets/Resources/YandexSettings.asset. A JSON file at
    /// Assets/Resources/YandexGamesConfig.json is used as a fallback so the
    /// project can be configured without opening Unity.
    /// </summary>
    [CreateAssetMenu(fileName = "YandexSettings", menuName = "Yandex Games/Settings")]
    public class YandexSettings : ScriptableObject
    {
        [Header("Backend")]
        [Tooltip("HTTPS URL of the separate backend, without a trailing slash. Empty disables backend sync.")]
        public string backendBaseUrl = "";

        [Header("Yandex SDK")]
        [Tooltip("Technical leaderboard name from the Yandex Games console.")]
        public string leaderboardName = "best_wave";

        [Tooltip("Show the leaderboard position in logs. The leaderboard itself is visible on the game page.")]
        public bool debugLogging = false;

        [Tooltip("Enable Yandex cloud saves (player.setData / player.getData).")]
        public bool enableCloudSaves = true;

        [Header("Ads")]
        [Tooltip("Master switch for all Yandex ads in this build.")]
        public bool enableAds = true;

        [Tooltip("Show a sticky banner on menus (requires the banner API to be enabled in the console).")]
        public bool useStickyBanner = false;

        [Tooltip("Offer a rewarded revive on the death screen.")]
        public bool enableRewardedRevive = true;

        [Tooltip("Offer one rewarded gold bonus on the wave reward screen.")]
        public bool enableWaveBonus = true;

        [Tooltip("Show an interstitial when the player restarts after death (user action).")]
        public bool enableRestartInterstitial = true;

        [Tooltip("Fallback interstitial cooldown. Remote config can override it.")]
        public int interstitialCooldownSeconds = 180;

        [Tooltip("Do not show the first interstitial during the first N seconds of a session.")]
        public int minSessionSecondsBeforeInterstitial = 90;

        [Tooltip("Gold awarded for an optional rewarded-video bonus between waves.")]
        public int rewardedBonusGold = 150;

        [Header("Game")]
        [Tooltip("Client version sent to the backend.")]
        public string clientVersion = "1.0.0";

        [Header("Debug")]
        [Tooltip("Verbose SDK/backend logs in the browser console.")]
        public bool verboseLogging = false;

        /// <summary>
        /// Loads the ScriptableObject asset when it exists, otherwise builds
        /// settings from Resources/YandexGamesConfig.json. Never returns null.
        /// </summary>
        public static YandexSettings Load()
        {
            YandexSettings asset = Resources.Load<YandexSettings>("YandexSettings");
            if (asset != null) return asset;

            YandexSettings settings = CreateInstance<YandexSettings>();
            TextAsset json = Resources.Load<TextAsset>("YandexGamesConfig");
            if (json == null) return settings;

            try
            {
                var data = Json.AsDictionary(Json.Deserialize(json.text));
                if (data == null) return settings;

                settings.backendBaseUrl = data.GetString("backendBaseUrl", settings.backendBaseUrl);
                settings.leaderboardName = data.GetString("leaderboardName", settings.leaderboardName);
                settings.enableAds = data.GetBool("enableAds", settings.enableAds);
                settings.useStickyBanner = data.GetBool("useStickyBanner", settings.useStickyBanner);
                settings.enableCloudSaves = data.GetBool("enableCloudSaves", settings.enableCloudSaves);
                settings.enableRewardedRevive = data.GetBool("enableRewardedRevive", settings.enableRewardedRevive);
                settings.enableWaveBonus = data.GetBool("enableWaveBonus", settings.enableWaveBonus);
                settings.enableRestartInterstitial =
                    data.GetBool("enableRestartInterstitial", settings.enableRestartInterstitial);
                settings.interstitialCooldownSeconds =
                    data.GetInt("interstitialCooldownSeconds", settings.interstitialCooldownSeconds);
                settings.minSessionSecondsBeforeInterstitial =
                    data.GetInt("minSessionSecondsBeforeInterstitial", settings.minSessionSecondsBeforeInterstitial);
                settings.rewardedBonusGold = data.GetInt("rewardedBonusGold", settings.rewardedBonusGold);
                settings.clientVersion = data.GetString("clientVersion", settings.clientVersion);
                settings.debugLogging = data.GetBool("debugLogging", settings.debugLogging);
                settings.verboseLogging = data.GetBool("verboseLogging", settings.verboseLogging);
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("[YandexGames] Bad YandexGamesConfig.json: " + exception.Message);
            }

            return settings;
        }
    }
}
