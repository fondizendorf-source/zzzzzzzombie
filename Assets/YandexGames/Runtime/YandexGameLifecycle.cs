using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace YandexGames
{
    /// <summary>
    /// Keeps the Yandex lifecycle in sync with the game: GameplayAPI,
    /// platform pause/resume, visibility changes, ad audio and counters.
    /// </summary>
    public sealed class YandexGameLifecycle : MonoBehaviour
    {
        public static YandexGameLifecycle Instance { get; private set; }

        private readonly HashSet<string> muteReasons = new HashSet<string>();

        private PlayerHealth player;
        private bool platformPaused;
        private bool adSuspended;
        private bool gameplayStarted;
        private float rebindTimer;

        public static bool IsGameplayActive =>
            Instance != null && Instance.gameplayStarted;

        public static bool IsPlatformPaused =>
            Instance != null && Instance.platformPaused;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;

            YandexBridge.PauseRequested += OnPlatformPause;
            YandexBridge.ResumeRequested += OnPlatformResume;
            YandexBridge.VisibilityChanged += OnVisibilityChanged;
            YandexBridge.Initialized += OnBridgeInitialized;
            GameTime.PauseChanged += OnPauseChanged;
            PlayerHealth.Died += OnPlayerDied;
            PlayerHealth.Revived += OnPlayerRevived;
            EnemyHealth.AnyZombieKilled += OnZombieKilled;
            SceneManager.sceneLoaded += OnSceneLoaded;

            if (!GameTime.IsPaused) ApplyMute();
        }

        private void OnDestroy()
        {
            YandexBridge.PauseRequested -= OnPlatformPause;
            YandexBridge.ResumeRequested -= OnPlatformResume;
            YandexBridge.VisibilityChanged -= OnVisibilityChanged;
            YandexBridge.Initialized -= OnBridgeInitialized;
            GameTime.PauseChanged -= OnPauseChanged;
            PlayerHealth.Died -= OnPlayerDied;
            PlayerHealth.Revived -= OnPlayerRevived;
            EnemyHealth.AnyZombieKilled -= OnZombieKilled;
            SceneManager.sceneLoaded -= OnSceneLoaded;

            player = null;
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            BindPlayer();
            RefreshAfterInit();
        }

        private void Update()
        {
            rebindTimer -= Time.unscaledDeltaTime;
            if (rebindTimer <= 0f)
            {
                rebindTimer = 1f;
                BindPlayer();
            }

            if (!gameplayStarted || player == null || player.IsDead) return;
            if (GameTime.IsPaused || platformPaused || adSuspended) return;

            YandexSaveSystem.AddPlaySeconds(Time.unscaledDeltaTime);
        }

        public void RefreshAfterInit()
        {
            UpdateGameplayState();
        }

        public static void SuspendForAd()
        {
            if (Instance == null) return;
            Instance.adSuspended = true;
            Instance.UpdateGameplayState();
        }

        public static void ResumeFromAd()
        {
            if (Instance == null) return;
            Instance.adSuspended = false;
            Instance.UpdateGameplayState();
        }

        public static void SetAdAudioMuted(bool muted)
        {
            if (Instance == null) return;
            Instance.SetMuteReason("ad", muted);
        }

        private void OnBridgeInitialized()
        {
            UpdateGameplayState();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            BindPlayer();
            UpdateGameplayState();
        }

        private void BindPlayer()
        {
            PlayerHealth found = FindFirstObjectByType<PlayerHealth>();
            if (found == player) return;

            player = found;
            UpdateGameplayState();
        }

        private void OnPauseChanged(bool paused)
        {
            UpdateGameplayState();
        }

        private void UpdateGameplayState()
        {
            bool shouldPlay =
                player != null &&
                !player.IsDead &&
                !GameTime.IsPaused &&
                !platformPaused &&
                !adSuspended &&
                !YandexAds.IsShowing;

            if (shouldPlay == gameplayStarted)
            {
                if (shouldPlay && YandexBridge.IsReady) YandexBridge.GameplayStart();
                return;
            }

            gameplayStarted = shouldPlay;

            if (!YandexBridge.IsReady) return;

            if (shouldPlay) YandexBridge.GameplayStart();
            else YandexBridge.GameplayStop();
        }

        private void OnPlayerDied(PlayerHealth deadPlayer)
        {
            gameplayStarted = false;
            if (YandexBridge.IsReady) YandexBridge.GameplayStop();

            YandexAnalytics.Track("player_died", new Dictionary<string, object>
            {
                ["wave"] = WaveManager.Instance != null ? WaveManager.Instance.CurrentWave : 0
            });

            YandexSaveSystem.SaveNow("player_died");
        }

        private void OnPlayerRevived(PlayerHealth revivedPlayer)
        {
            YandexAds.SetMenuBanner(false);
            UpdateGameplayState();
            YandexSaveSystem.SaveNow("revive");
        }

        private void OnZombieKilled(EnemyHealth zombie)
        {
            YandexSaveSystem.AddKill();
        }

        private void OnPlatformPause()
        {
            if (platformPaused) return;
            platformPaused = true;

            GameTime.Pause(this);
            SetMuteReason("platform", true);
            YandexSaveSystem.SaveNow("platform_pause");
            YandexAnalytics.Flush();
            UpdateGameplayState();
        }

        private void OnPlatformResume()
        {
            if (!platformPaused) return;
            platformPaused = false;

            SetMuteReason("platform", false);
            GameTime.Resume(this);
            UpdateGameplayState();
        }

        private void OnVisibilityChanged(bool visible)
        {
            if (visible) OnPlatformResume();
            else OnPlatformPause();
        }

        private void SetMuteReason(string reason, bool muted)
        {
            if (muted) muteReasons.Add(reason);
            else muteReasons.Remove(reason);
            ApplyMute();
        }

        private void ApplyMute()
        {
            GameAudio.LoadVolume();
            AudioListener.volume = muteReasons.Count > 0 ? 0f : GameAudio.MasterVolume;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (hasFocus) OnPlatformResume();
            else OnPlatformPause();
#endif
        }

        private void OnApplicationPause(bool paused)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (paused) OnPlatformPause();
            else OnPlatformResume();
#endif
        }
    }
}
