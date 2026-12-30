using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace YandexGames
{
    /// <summary>
    /// Entry point of the Yandex Games integration. It owns the SDK bridge,
    /// save sync, ads and analytics, and stays alive across scene reloads.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class YandexGamesManager : MonoBehaviour
    {
        public static YandexGamesManager Instance { get; private set; }
        public static YandexSettings Settings { get; private set; }
        public static bool IsBridgeReady => YandexBridge.IsReady;

        private static Dictionary<string, object> remoteConfig;

        private YandexAds ads;
        private YandexGameLifecycle lifecycle;
        private YandexBackendClient backend;

        private bool servicesInitialized;
        private bool sceneLoaded;
        private bool bridgeReady;
        private bool bridgeFailed;
        private bool readySent;
        private int retryAttempt;
        private float nextRetryAt;
        private float nextAutoSaveAt;

        #if !LAN_PROTOTYPE
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        #endif
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<YandexGamesManager>() != null) return;

            GameObject holder = new GameObject("YandexGamesManager");
            DontDestroyOnLoad(holder);
            holder.AddComponent<YandexGamesManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            Settings = YandexSettings.Load();

            // Язык нужен до первого кадра: SDK подгружается асинхронно, а HUD
            // строятся сразу. После init язык уточняется по i18n.lang.
            Localization.SetLanguage(ResolveFallbackLanguage());
            YandexLocalization.SetLanguage(Localization.Language);

            backend = gameObject.AddComponent<YandexBackendClient>();
            backend.Configure(Settings);

            ads = gameObject.AddComponent<YandexAds>();
            lifecycle = gameObject.AddComponent<YandexGameLifecycle>();

            YandexBridge.Initialized += OnBridgeInitialized;
            YandexBridge.InitFailed += OnBridgeInitFailed;
            SceneManager.sceneLoaded += OnSceneLoaded;

            sceneLoaded = true;
            nextAutoSaveAt = Time.unscaledTime + 60f;
            nextRetryAt = Time.unscaledTime + 12f;

            if (YandexBridge.IsPlatform)
            {
                YandexBridge.Initialize(false, Settings.verboseLogging);
                StartCoroutine(WaitForBridgeRoutine());
            }
            else
            {
                StartCoroutine(LocalBootRoutine());
            }
        }

        private void OnDestroy()
        {
            YandexBridge.Initialized -= OnBridgeInitialized;
            YandexBridge.InitFailed -= OnBridgeInitFailed;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            YandexAnalytics.Tick();

            if (YandexBridge.IsPlatform && !bridgeReady &&
                Time.unscaledTime >= nextRetryAt && retryAttempt < 5)
            {
                retryAttempt++;
                nextRetryAt = Time.unscaledTime + 15f;
                bridgeFailed = false;
                YandexBridge.Initialize(true, Settings != null && Settings.verboseLogging);
            }

            if (YandexSaveSystem.IsInitialized && Time.unscaledTime >= nextAutoSaveAt)
            {
                int interval = GetConfigInt("client.sync_interval_seconds", 60);
                nextAutoSaveAt = Time.unscaledTime + Mathf.Clamp(interval, 20, 300);
                YandexSaveSystem.SaveNow("autosave");
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            YandexSaveSystem.SaveNow("application_pause", true);
            YandexAnalytics.Flush();
        }

        private void OnApplicationQuit()
        {
            YandexSaveSystem.SaveNow("application_quit", true);
            YandexAnalytics.Flush();
            YandexAds.SetMenuBanner(false);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            sceneLoaded = true;
            TrySendReady();
            YandexSaveSystem.OnSceneLoaded();
            if (lifecycle != null) lifecycle.RefreshAfterInit();
        }

        private IEnumerator LocalBootRoutine()
        {
            yield return null;

            YandexPlayer.Refresh();
            Localization.SetLanguage(ResolveFallbackLanguage());
            YandexLocalization.SetLanguage(Localization.Language);
            InitializeGameServices();
            lifecycle.RefreshAfterInit();
        }

        private IEnumerator WaitForBridgeRoutine()
        {
            float deadline = Time.unscaledTime + 50f;
            while (!bridgeReady && Time.unscaledTime < deadline)
            {
                yield return null;
            }

            if (!bridgeReady)
            {
                bridgeFailed = true;
                InitializeGameServices();
                lifecycle.RefreshAfterInit();
            }
        }

        private void OnBridgeInitialized()
        {
            bridgeReady = true;
            bridgeFailed = false;
            retryAttempt = 0;

            YandexPlayer.Refresh();
            Localization.SetLanguage(YandexPlayer.Language);
            YandexLocalization.SetLanguage(Localization.Language);

            InitializeGameServices();
            YandexSaveSystem.RequestCloudSync();
            lifecycle.RefreshAfterInit();
            TrySendReady();

            YandexLeaderboard.SubmitIfBest(PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0));
        }

        private void OnBridgeInitFailed(string error)
        {
            bridgeFailed = true;
            bridgeReady = false;
            nextRetryAt = Time.unscaledTime + 15f;

            if (!string.IsNullOrEmpty(error))
            {
                Debug.LogWarning("[YandexGames] SDK init failed: " + error);
            }

            // Без SDK берём язык браузера/системы, чтобы английская версия
            // не превращалась в русскую при недоступном /sdk.js.
            Localization.SetLanguage(ResolveFallbackLanguage());
            YandexLocalization.SetLanguage(Localization.Language);

            InitializeGameServices();
            lifecycle.RefreshAfterInit();
        }

        /// <summary>
        /// Язык для локального запуска и аварийного режима без SDK. В WebGL
        /// можно проверить английский через ?lang=en; в остальных случаях
        /// ориентируемся на язык системы.
        /// </summary>
        private static string ResolveFallbackLanguage()
        {
            string url = Application.absoluteURL;
            if (!string.IsNullOrEmpty(url))
            {
                int index = url.IndexOf("lang=", StringComparison.OrdinalIgnoreCase);
                if (index >= 0)
                {
                    string value = url.Substring(index + 5);
                    int end = value.IndexOf('&');
                    if (end >= 0) value = value.Substring(0, end);
                    int hash = value.IndexOf('#');
                    if (hash >= 0) value = value.Substring(0, hash);
                    if (!string.IsNullOrEmpty(value)) return Uri.UnescapeDataString(value);
                }
            }

            return Application.systemLanguage == SystemLanguage.Russian ? "ru" : "en";
        }

        private void InitializeGameServices()
        {
            if (servicesInitialized) return;
            servicesInitialized = true;

            YandexSaveSystem.Initialize(this);
            LoadRemoteConfig();

            YandexAnalytics.Track("session_start", new Dictionary<string, object>
            {
                ["language"] = YandexPlayer.Language,
                ["signed"] = YandexPlayer.IsAuthorized,
                ["yandex"] = YandexBridge.IsReady,
                ["version"] = Settings != null ? Settings.clientVersion : "1.0.0"
            });
        }

        private void LoadRemoteConfig()
        {
            if (backend == null || !backend.IsEnabled)
            {
                remoteConfig = null;
                return;
            }

            backend.FetchConfig(config =>
            {
                remoteConfig = config;
                nextAutoSaveAt = Time.unscaledTime + Mathf.Clamp(
                    GetConfigInt("client.sync_interval_seconds", 60), 20, 300);
            });
        }

        private void TrySendReady()
        {
            if (readySent || !bridgeReady || !sceneLoaded) return;

            readySent = true;
            StartCoroutine(SendReadyRoutine());
        }

        private IEnumerator SendReadyRoutine()
        {
            yield return null;
            YandexBridge.LoadingReady();
            lifecycle.RefreshAfterInit();
        }

        // -----------------------------------------------------------------
        // Public helpers used by gameplay UI
        // -----------------------------------------------------------------

        public static bool GetConfigBool(string path, bool fallback)
        {
            object value = GetConfigValue(path);
            if (value == null) return fallback;
            if (value is bool boolean) return boolean;
            if (value is long integer) return integer != 0;
            if (value is double number) return Math.Abs(number) > double.Epsilon;

            bool parsed;
            return bool.TryParse(Convert.ToString(value), out parsed) ? parsed : fallback;
        }

        public static int GetConfigInt(string path, int fallback)
        {
            object value = GetConfigValue(path);
            if (value == null) return fallback;

            try
            {
                if (value is long integer) return (int)integer;
                if (value is double number) return (int)number;
                return Convert.ToInt32(value);
            }
            catch
            {
                return fallback;
            }
        }

        public static bool FeatureEnabled(string feature, bool fallback)
        {
            return GetConfigBool("features." + feature, fallback);
        }

        private static object GetConfigValue(string path)
        {
            if (remoteConfig == null || string.IsNullOrEmpty(path)) return null;

            string[] parts = path.Split('.');
            object current = remoteConfig;

            foreach (string part in parts)
            {
                Dictionary<string, object> dictionary = current as Dictionary<string, object>;
                if (dictionary == null) return null;
                if (!dictionary.TryGetValue(part, out current)) return null;
            }

            return current;
        }

        public static void NotifyWaveCompleted(int wave, bool newRecord)
        {
            int best = WaveManager.Instance != null
                ? WaveManager.Instance.BestWave
                : PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);

            YandexAnalytics.Track("wave_completed", new Dictionary<string, object>
            {
                ["wave"] = wave,
                ["best_wave"] = best,
                ["record"] = newRecord
            });

            YandexSaveSystem.OnWaveCompleted(wave, best);
            if (Instance != null)
            {
                Instance.nextAutoSaveAt = Time.unscaledTime + 60f;
            }
        }

        public static void NotifyPlayerDied(int wave)
        {
            YandexSaveSystem.AddRun();
            YandexAnalytics.Track("player_death_screen", new Dictionary<string, object>
            {
                ["wave"] = wave
            });
            YandexSaveSystem.SaveNow("player_death", true);
        }

        public static void NotifyBestWaveChanged(int best)
        {
            YandexLeaderboard.SubmitIfBest(best);
            YandexSaveSystem.SaveNow("new_record");
        }

        public static void NotifyGoldEarned(int amount)
        {
            YandexSaveSystem.AddGoldEarned(amount);
        }

        public static void NotifyUpgradeChosen(string title, int wave)
        {
            YandexAnalytics.Track("upgrade_chosen", new Dictionary<string, object>
            {
                ["title"] = title ?? string.Empty,
                ["wave"] = wave
            });
        }

        public static void NotifyRewardedResult(string placement, bool success)
        {
            YandexAnalytics.Track("rewarded_result", new Dictionary<string, object>
            {
                ["placement"] = placement ?? string.Empty,
                ["success"] = success
            });

            if (success) YandexSaveSystem.SaveNow("rewarded_" + placement, true);
        }

        public static void NotifyRestart(bool adShown)
        {
            YandexAnalytics.Track("restart", new Dictionary<string, object>
            {
                ["ad"] = adShown
            });
            YandexSaveSystem.SaveNow("restart", true);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            Settings = null;
            remoteConfig = null;
        }
    }
}
