using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace YandexGames
{
    /// <summary>
    /// Yandex rewarded/fullscreen ads plus an optional sticky banner.
    /// Gameplay is paused and muted only while an ad is actually open.
    /// </summary>
    public sealed class YandexAds : MonoBehaviour
    {
        private const string LastInterstitialKey = "YW.LastInterstitialAt";

        public static YandexAds Instance { get; private set; }
        public static bool IsShowing { get; private set; }

        private bool bannerWanted;
        private bool bannerVisible;
        private bool bannerBusy;
        private Coroutine bannerRoutine;

        private bool pending;
        private bool pendingRewarded;
        private bool adOpen;
        private bool responseReceived;
        private bool responseOk;
        private bool responseRewarded;
        private bool rewardSeen;
        private bool shownThisRequest;
        private bool finishScheduled;
        private float finishAt;

        private Action<bool> pendingCallback;
        private string pendingPlacement = string.Empty;
        private string responseError = string.Empty;

        private float sessionStartedAt;
        private int interstitialsShown;

        public bool RewardedEnabled
        {
            get
            {
                YandexSettings settings = YandexGamesManager.Settings;
                return settings != null &&
                       settings.enableAds &&
                       YandexBridge.IsReady &&
                       YandexGamesManager.GetConfigBool("ads.rewarded_enabled", true);
            }
        }

        public bool InterstitialEnabled
        {
            get
            {
                YandexSettings settings = YandexGamesManager.Settings;
                return settings != null &&
                       settings.enableAds &&
                       YandexBridge.IsReady &&
                       YandexGamesManager.GetConfigBool("ads.interstitial_enabled", true);
            }
        }

        public bool CanOfferRevive =>
            RewardedEnabled &&
            YandexGamesManager.Settings != null &&
            YandexGamesManager.Settings.enableRewardedRevive &&
            YandexGamesManager.GetConfigBool("ads.rewarded_revive", true) &&
            !pending;

        public bool CanOfferWaveBonus =>
            RewardedEnabled &&
            YandexGamesManager.Settings != null &&
            YandexGamesManager.Settings.enableWaveBonus &&
            !pending;

        public int WaveBonusGold
        {
            get
            {
                YandexSettings settings = YandexGamesManager.Settings;
                int configured = settings != null ? settings.rewardedBonusGold : 150;
                return Mathf.Max(25, configured);
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            sessionStartedAt = Time.realtimeSinceStartup;

            YandexBridge.AdOpened += OnAdOpened;
            YandexBridge.AdClosed += OnAdClosed;
            YandexBridge.AdRewarded += OnAdRewarded;
            YandexBridge.AdError += OnAdError;
            YandexBridge.Initialized += RefreshBanner;
        }

        private void OnDestroy()
        {
            YandexBridge.AdOpened -= OnAdOpened;
            YandexBridge.AdClosed -= OnAdClosed;
            YandexBridge.AdRewarded -= OnAdRewarded;
            YandexBridge.AdError -= OnAdError;
            YandexBridge.Initialized -= RefreshBanner;

            if (pending)
            {
                Action<bool> callback = pendingCallback;
                pending = false;
                pendingCallback = null;
                callback?.Invoke(false);
            }

            if (adOpen)
            {
                adOpen = false;
                IsShowing = false;
                ResumeAfterAd();
            }

            if (Instance == this) Instance = null;
        }

        public static void SetMenuBanner(bool show)
        {
            if (Instance != null) Instance.SetMenuBannerInternal(show);
        }

        public static bool IsRewardedAvailable =>
            Instance != null && Instance.RewardedEnabled && !Instance.pending;

        public static int RewardedBonusGold =>
            Instance != null ? Instance.WaveBonusGold : 150;

        /// <summary>
        /// Convenience wrapper for gameplay UI. Returns false immediately when
        /// no rewarded ad can be shown; otherwise the result arrives through
        /// exactly one of the callbacks.
        /// </summary>
        public static bool TryShowRewarded(
            string placement, Action onRewarded, Action<string> onFailed = null)
        {
            if (Instance == null)
            {
                onFailed?.Invoke("unavailable");
                return false;
            }

            if (!Instance.RewardedEnabled || Instance.pending || !YandexBridge.IsReady)
            {
                onFailed?.Invoke("unavailable");
                return false;
            }

            Instance.ShowRewarded(placement, success =>
            {
                if (success)
                {
                    try { onRewarded?.Invoke(); }
                    catch (Exception exception) { Debug.LogException(exception); }
                }
                else
                {
                    try { onFailed?.Invoke("reward_not_granted"); }
                    catch (Exception exception) { Debug.LogException(exception); }
                }
            });

            return true;
        }

        /// <summary>Shows an interstitial only if all platform rules allow it.</summary>
        public static bool TryShowInterstitial(string placement, Action<bool> callback = null)
        {
            if (Instance == null || !Instance.CanShowInterstitial())
            {
                callback?.Invoke(false);
                return false;
            }

            Instance.ShowInterstitial(placement, callback);
            return true;
        }

        public void ShowRewarded(string placement, Action<bool> callback)
        {
            if (!RewardedEnabled || pending || !YandexBridge.IsReady)
            {
                callback?.Invoke(false);
                return;
            }

            BeginRequest(true, placement, callback);
            YandexAnalytics.Track("rewarded_requested", new Dictionary<string, object>
            {
                ["placement"] = placement
            });

            YandexBridge.ShowRewarded(OnAdResponse);
        }

        public void ShowInterstitial(string placement, Action<bool> callback)
        {
            if (!CanShowInterstitial())
            {
                callback?.Invoke(false);
                return;
            }

            BeginRequest(false, placement, callback);
            YandexAnalytics.Track("interstitial_requested", new Dictionary<string, object>
            {
                ["placement"] = placement
            });

            YandexBridge.ShowFullscreen(OnAdResponse);
        }

        public bool CanShowInterstitial()
        {
            YandexSettings settings = YandexGamesManager.Settings;
            if (settings == null || !settings.enableAds || !settings.enableRestartInterstitial) return false;
            if (!InterstitialEnabled || pending || IsShowing) return false;
            if (YandexGamesManager.GetConfigBool("ads.interstitial_enabled", true) == false) return false;

            int maxPerSession = YandexGamesManager.GetConfigInt("ads.interstitials_per_session", 6);
            if (maxPerSession > 0 && interstitialsShown >= maxPerSession) return false;

            int cooldown = YandexGamesManager.GetConfigInt(
                "ads.interstitial_cooldown_seconds", settings.interstitialCooldownSeconds);
            int minSession = YandexGamesManager.GetConfigInt(
                "ads.min_session_seconds_before_interstitial",
                settings.minSessionSecondsBeforeInterstitial);

            if (Time.realtimeSinceStartup - sessionStartedAt < Mathf.Max(0, minSession)) return false;

            long lastShown;
            string stored = PlayerPrefs.GetString(LastInterstitialKey, "0");
            if (!long.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out lastShown)) lastShown = 0L;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (cooldown > 0 && now - lastShown < cooldown) return false;

            return true;
        }

        private void BeginRequest(bool rewarded, string placement, Action<bool> callback)
        {
            pending = true;
            pendingRewarded = rewarded;
            pendingPlacement = placement ?? string.Empty;
            pendingCallback = callback;
            responseReceived = false;
            responseOk = false;
            responseRewarded = false;
            rewardSeen = false;
            shownThisRequest = false;
            responseError = string.Empty;
            finishScheduled = false;
        }

        private void OnAdResponse(YandexResult result)
        {
            responseReceived = true;
            responseOk = result != null && result.Ok;
            responseError = result != null ? result.Error : "No result";

            if (result != null && result.DataDictionary != null)
            {
                responseRewarded = result.GetBool("rewarded", false);
            }

            if (!pending) return;

            if (adOpen)
            {
                // Normally ad_closed arrives right after this response.
                finishScheduled = true;
                finishAt = Time.unscaledTime + 3f;
                return;
            }

            Finish(ComputeSuccess());
        }

        private bool ComputeSuccess()
        {
            if (pendingRewarded)
            {
                return responseRewarded || rewardSeen;
            }

            return responseOk;
        }

        private void OnAdOpened()
        {
            if (adOpen) return;
            adOpen = true;
            IsShowing = true;
            if (pending) shownThisRequest = true;

            if (bannerVisible)
            {
                ApplyBanner(false);
            }

            YandexGameLifecycle.SuspendForAd();
            YandexGameLifecycle.SetAdAudioMuted(true);
            GameTime.Pause(this);

            YandexAnalytics.Track("ad_opened", new Dictionary<string, object>
            {
                ["placement"] = pendingPlacement,
                ["rewarded"] = pendingRewarded
            });
        }

        private void OnAdClosed(bool wasShown, bool rewarded)
        {
            if (!adOpen && !IsShowing)
            {
                if (pending)
                {
                    responseRewarded = responseRewarded || rewarded;
                    Finish(ComputeSuccess());
                }
                return;
            }

            adOpen = false;
            IsShowing = false;
            ResumeAfterAd();

            if (pending)
            {
                responseRewarded = responseRewarded || rewarded;
                Finish(pendingRewarded ? (responseRewarded || rewardSeen) : wasShown);
            }

            if (bannerWanted)
            {
                if (bannerRoutine != null) StopCoroutine(bannerRoutine);
                bannerRoutine = StartCoroutine(ShowBannerDelayed());
            }
        }

        private void OnAdRewarded()
        {
            rewardSeen = true;
            responseRewarded = true;
        }

        private void OnAdError(string message)
        {
            responseError = message ?? "Advertisement error";
            if (!pending || adOpen) return;

            finishScheduled = true;
            finishAt = Time.unscaledTime + 0.5f;
        }

        private void Update()
        {
            if (!finishScheduled || !pending) return;
            if (Time.unscaledTime < finishAt) return;

            finishScheduled = false;
            if (adOpen)
            {
                adOpen = false;
                IsShowing = false;
                ResumeAfterAd();
            }

            Finish(ComputeSuccess());
        }

        private void Finish(bool success)
        {
            if (!pending) return;

            Action<bool> callback = pendingCallback;
            bool rewarded = pendingRewarded;
            string placement = pendingPlacement;
            bool wasOpen = adOpen;
            bool wasShown = shownThisRequest;

            pending = false;
            pendingCallback = null;
            pendingPlacement = string.Empty;
            shownThisRequest = false;
            finishScheduled = false;

            if (wasOpen)
            {
                adOpen = false;
                IsShowing = false;
                ResumeAfterAd();
            }

            if (!rewarded && wasShown)
            {
                RecordInterstitialShown();
            }

            YandexAnalytics.Track(rewarded ? "rewarded_finished" : "interstitial_finished",
                new Dictionary<string, object>
                {
                    ["placement"] = placement,
                    ["success"] = success,
                    ["error"] = responseError
                });

            try { callback?.Invoke(success); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private void ResumeAfterAd()
        {
            YandexGameLifecycle.SetAdAudioMuted(false);
            YandexGameLifecycle.ResumeFromAd();
            GameTime.Resume(this);
        }

        private void RecordInterstitialShown()
        {
            interstitialsShown++;
            PlayerPrefs.SetString(LastInterstitialKey,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }

        private void SetMenuBannerInternal(bool show)
        {
            bannerWanted = show;

            YandexSettings settings = YandexGamesManager.Settings;
            if (settings == null || !settings.enableAds || !settings.useStickyBanner)
            {
                if (bannerVisible) ApplyBanner(false);
                return;
            }

            if (!YandexGamesManager.GetConfigBool("ads.banner_enabled", true))
            {
                if (bannerVisible) ApplyBanner(false);
                return;
            }

            if (!YandexBridge.IsReady)
            {
                return;
            }

            if (IsShowing)
            {
                if (bannerVisible) ApplyBanner(false);
                return;
            }

            if (bannerVisible == show) return;

            if (bannerRoutine != null)
            {
                StopCoroutine(bannerRoutine);
                bannerRoutine = null;
            }

            ApplyBanner(show);
        }

        private void ApplyBanner(bool show)
        {
            if (bannerBusy) return;
            bannerBusy = true;

            YandexBridge.SetBanner(show, result =>
            {
                bannerBusy = false;
                if (result != null && result.Ok)
                {
                    bannerVisible = show;
                }
                else if (show)
                {
                    Debug.LogWarning("[YandexGames] Banner failed: " +
                                     (result != null ? result.Error : "no result"));
                }

                if (!IsShowing && bannerVisible != bannerWanted)
                {
                    ApplyBanner(bannerWanted);
                }
            });
        }

        private void RefreshBanner()
        {
            if (bannerWanted && !IsShowing) SetMenuBannerInternal(true);
        }

        private IEnumerator ShowBannerDelayed()
        {
            yield return new WaitForSecondsRealtime(0.8f);
            bannerRoutine = null;
            if (bannerWanted && !IsShowing) ApplyBanner(true);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            IsShowing = false;
        }
    }
}
