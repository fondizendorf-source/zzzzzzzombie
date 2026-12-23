using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace YandexGames
{
    public enum YandexSdkState
    {
        Disabled,
        Initializing,
        Ready,
        Failed
    }

    /// <summary>Result of one asynchronous SDK request.</summary>
    public sealed class YandexResult
    {
        public bool Ok { get; private set; }
        public object Data { get; private set; }
        public string Error { get; private set; }

        public Dictionary<string, object> DataDictionary => Data as Dictionary<string, object>;
        public List<object> DataList => Data as List<object>;

        public static YandexResult Success(object data)
        {
            return new YandexResult { Ok = true, Data = data, Error = string.Empty };
        }

        public static YandexResult Failure(string error)
        {
            return new YandexResult { Ok = false, Data = null, Error = error ?? "Unknown error" };
        }

        public string GetString(string key, string fallback = "")
        {
            return DataDictionary.GetString(key, fallback);
        }

        public int GetInt(string key, int fallback = 0)
        {
            return DataDictionary.GetInt(key, fallback);
        }

        public long GetLong(string key, long fallback = 0)
        {
            return DataDictionary.GetLong(key, fallback);
        }

        public bool GetBool(string key, bool fallback = false)
        {
            return DataDictionary.GetBool(key, fallback);
        }
    }

    /// <summary>
    /// Thin C# facade over YandexGamesBridge.jslib. The SDK is optional: on
    /// non-WebGL platforms and when the script cannot be loaded every call
    /// fails gracefully and the game keeps working with local saves.
    /// </summary>
    public static class YandexBridge
    {
        public const string ReceiverName = "YandexGamesBridgeReceiver";

        private sealed class PendingRequest
        {
            public Action<YandexResult> Callback;
            public float Deadline;
            public string Method;
        }

        private static readonly Dictionary<string, PendingRequest> Pending =
            new Dictionary<string, PendingRequest>();

        private static YandexBridgeReceiver receiver;
        private static bool initRequested;
        private static bool initializedRaised;
        private static bool adOpenedRaised;
        private static int nextRequestId = 1;

        public static YandexSdkState State { get; private set; } = YandexSdkState.Disabled;
        public static bool IsPlatform => Application.platform == RuntimePlatform.WebGLPlayer;
        public static bool IsReady => State == YandexSdkState.Ready;
        public static bool HasFailed => State == YandexSdkState.Failed;
        public static string LastInitError { get; private set; } = string.Empty;

        public static bool PlayerAuthorized { get; private set; }
        public static string PlayerId { get; private set; } = string.Empty;
        public static string PlayerName { get; private set; } = string.Empty;
        public static string PlayerPhoto { get; private set; } = string.Empty;
        public static string PlayerSignature { get; private set; } = string.Empty;
        public static string Language { get; private set; } = "ru";
        public static long ServerTimeMs { get; private set; }

        public static event Action Initialized;
        public static event Action<string> InitFailed;
        public static event Action PauseRequested;
        public static event Action ResumeRequested;
        public static event Action<bool> VisibilityChanged;
        public static event Action AdOpened;
        public static event Action<bool, bool> AdClosed;
        public static event Action AdRewarded;
        public static event Action<string> AdError;

        /// <summary>Starts the SDK. Safe to call more than once.</summary>
        public static void Initialize(bool force = false, bool verbose = false)
        {
            if (!IsPlatform)
            {
                State = YandexSdkState.Disabled;
                return;
            }

            if (initRequested && !force) return;
            if (State == YandexSdkState.Ready) return;

            EnsureReceiver();
            initRequested = true;
            initializedRaised = false;
            LastInitError = string.Empty;
            State = YandexSdkState.Initializing;

            var config = new Dictionary<string, object>
            {
                ["verbose"] = verbose,
                ["requestedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                YandexGames_Init(ReceiverName, Json.Serialize(config));
            }
            catch (Exception exception)
            {
                State = YandexSdkState.Failed;
                LastInitError = exception.Message;
                InitFailed?.Invoke(LastInitError);
            }
#else
            State = YandexSdkState.Disabled;
#endif
        }

        public static void LoadingReady()
        {
            if (!IsReady) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            try { YandexGames_LoadingReady(); }
            catch (Exception exception) { Log("LoadingAPI.ready failed: " + exception.Message); }
#endif
        }

        public static void GameplayStart()
        {
            if (!IsReady) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            try { YandexGames_GameplayStart(); }
            catch (Exception exception) { Log("GameplayAPI.start failed: " + exception.Message); }
#endif
        }

        public static void GameplayStop()
        {
            if (!IsReady) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            try { YandexGames_GameplayStop(); }
            catch (Exception exception) { Log("GameplayAPI.stop failed: " + exception.Message); }
#endif
        }

        public static void ShowFullscreen(Action<YandexResult> callback)
        {
            Send("ShowFullscreen",
                id => CallShowFullscreen(id), callback, 180f);
        }

        public static void ShowRewarded(Action<YandexResult> callback)
        {
            Send("ShowRewarded",
                id => CallShowRewarded(id), callback, 180f);
        }

        public static void SetBanner(bool show, Action<YandexResult> callback = null)
        {
            Send("SetBanner",
                id => CallSetBanner(id, show ? 1 : 0), callback, 20f);
        }

        public static void GetBannerStatus(Action<YandexResult> callback)
        {
            Send("GetBannerStatus", CallGetBannerStatus, callback, 20f);
        }

        public static void PlayerGetData(string[] keys, Action<YandexResult> callback)
        {
            string keysJson = Json.Serialize(keys ?? new string[0]);
            Send("PlayerGetData",
                id => CallPlayerGetData(id, keysJson), callback, 25f);
        }

        public static void PlayerSetData(Dictionary<string, object> data, Action<YandexResult> callback)
        {
            string dataJson = Json.Serialize(data ?? new Dictionary<string, object>());
            Send("PlayerSetData",
                id => CallPlayerSetData(id, dataJson), callback, 30f);
        }

        public static void OpenAuthDialog(Action<YandexResult> callback)
        {
            Send("OpenAuthDialog", CallOpenAuthDialog, result =>
            {
                if (result != null && result.Ok)
                {
                    Dictionary<string, object> player = result.DataDictionary.GetDictionary("player");
                    if (player != null) ApplyPlayer(player);
                }
                callback?.Invoke(result);
            }, 180f);
        }

        public static void LeaderboardSetScore(
            string board, int score, string extraData, Action<YandexResult> callback = null)
        {
            string safeBoard = board ?? string.Empty;
            string safeExtra = extraData ?? string.Empty;
            Send("LeaderboardSetScore",
                id => CallLeaderboardSetScore(id, safeBoard, score, safeExtra), callback, 30f);
        }

        public static void LeaderboardGetEntries(
            string board, int top, int around, Action<YandexResult> callback)
        {
            string safeBoard = board ?? string.Empty;
            Send("LeaderboardGetEntries",
                id => CallLeaderboardGetEntries(id, safeBoard, top, around), callback, 30f);
        }

        public static void Purchase(string productId, Action<YandexResult> callback)
        {
            string safeProduct = productId ?? string.Empty;
            Send("Purchase", id => CallPurchase(id, safeProduct), callback, 300f);
        }

        public static void GetPurchases(Action<YandexResult> callback)
        {
            Send("GetPurchases", CallGetPurchases, callback, 30f);
        }

        public static void ConsumePurchase(string purchaseToken, Action<YandexResult> callback)
        {
            string safeToken = purchaseToken ?? string.Empty;
            Send("ConsumePurchase", id => CallConsumePurchase(id, safeToken), callback, 30f);
        }

        public static void CanReview(Action<YandexResult> callback)
        {
            Send("CanReview", CallCanReview, callback, 20f);
        }

        public static void RequestReview(Action<YandexResult> callback)
        {
            Send("RequestReview", CallRequestReview, callback, 180f);
        }

        public static void GetFlags(Action<YandexResult> callback)
        {
            Send("GetFlags", CallGetFlags, callback, 20f);
        }

        public static void IsAvailable(string methodName, Action<YandexResult> callback)
        {
            string safeMethod = methodName ?? string.Empty;
            Send("IsAvailable", id => CallIsAvailable(id, safeMethod), callback, 20f);
        }

        /// <summary>Called by YandexBridgeReceiver once per frame.</summary>
        public static void Tick()
        {
            if (Pending.Count == 0) return;

            float now = Time.unscaledTime;
            List<string> expired = null;
            foreach (KeyValuePair<string, PendingRequest> pair in Pending)
            {
                if (now < pair.Value.Deadline) continue;
                if (expired == null) expired = new List<string>();
                expired.Add(pair.Key);
            }

            if (expired == null) return;

            foreach (string id in expired)
            {
                PendingRequest request;
                if (!Pending.TryGetValue(id, out request)) continue;
                Pending.Remove(id);
                request.Callback?.Invoke(YandexResult.Failure(
                    request.Method + " timed out"));
            }
        }

        internal static void HandleMessage(string json)
        {
            if (string.IsNullOrEmpty(json)) return;

            try
            {
                Dictionary<string, object> envelope =
                    Json.Deserialize(json) as Dictionary<string, object>;
                if (envelope == null) return;

                string type = envelope.GetString("type");
                if (type == "response")
                {
                    HandleResponse(envelope);
                }
                else if (type == "event")
                {
                    HandleEvent(envelope.GetString("name"), envelope.GetDictionary("data"));
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[YandexGames] Could not parse SDK message: " + exception.Message);
            }
        }

        private static void HandleResponse(Dictionary<string, object> envelope)
        {
            string id = envelope.GetString("id");
            PendingRequest request;
            if (!Pending.TryGetValue(id, out request)) return;
            Pending.Remove(id);

            bool ok = envelope.GetBool("ok");
            object data = null;
            envelope.TryGetValue("data", out data);
            string error = envelope.GetString("error");

            request.Callback?.Invoke(ok
                ? YandexResult.Success(data)
                : YandexResult.Failure(error));
        }

        private static void HandleEvent(string name, Dictionary<string, object> data)
        {
            switch (name)
            {
                case "init":
                    State = YandexSdkState.Ready;
                    LastInitError = string.Empty;
                    Language = data.GetString("language", "ru");
                    ServerTimeMs = data.GetLong("serverTime", 0L);
                    if (ServerTimeMs <= 0)
                    {
                        ServerTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    }
                    ApplyPlayer(data.GetDictionary("player"));
                    if (!initializedRaised)
                    {
                        initializedRaised = true;
                        Initialized?.Invoke();
                    }
                    break;

                case "init_error":
                    State = YandexSdkState.Failed;
                    LastInitError = data.GetString("message", "SDK initialization failed");
                    InitFailed?.Invoke(LastInitError);
                    break;

                case "pause":
                    PauseRequested?.Invoke();
                    break;

                case "resume":
                    ResumeRequested?.Invoke();
                    break;

                case "visibility":
                    VisibilityChanged?.Invoke(!data.GetBool("hidden", false));
                    break;

                case "ad_opened":
                    if (!adOpenedRaised)
                    {
                        adOpenedRaised = true;
                        AdOpened?.Invoke();
                    }
                    break;

                case "ad_rewarded":
                    AdRewarded?.Invoke();
                    break;

                case "ad_error":
                    AdError?.Invoke(data.GetString("message", "Advertisement error"));
                    break;

                case "ad_closed":
                    adOpenedRaised = false;
                    AdClosed?.Invoke(
                        data.GetBool("wasShown", false),
                        data.GetBool("rewarded", false));
                    break;
            }
        }

        private static void ApplyPlayer(Dictionary<string, object> player)
        {
            if (player == null) return;

            PlayerAuthorized = player.GetBool("authorized", false);
            PlayerId = player.GetString("id");
            PlayerName = player.GetString("name");
            PlayerPhoto = player.GetString("photo");
            PlayerSignature = player.GetString("signature");
        }

        private static void ApplyPlayerFromResult(YandexResult result)
        {
            if (result == null || result.DataDictionary == null) return;
            Dictionary<string, object> player = result.DataDictionary.GetDictionary("player");
            if (player != null) ApplyPlayer(player);
        }

        private static string BeginRequest(
            string method, Action<YandexResult> callback, float timeoutSeconds)
        {
            if (!IsPlatform)
            {
                callback?.Invoke(YandexResult.Failure("Yandex SDK is only available in WebGL"));
                return null;
            }

            if (!IsReady)
            {
                callback?.Invoke(YandexResult.Failure("Yandex SDK is not ready"));
                return null;
            }

            string id = nextRequestId.ToString(CultureInfo.InvariantCulture);
            nextRequestId++;

            if (callback != null)
            {
                Pending[id] = new PendingRequest
                {
                    Callback = callback,
                    Deadline = Time.unscaledTime + Mathf.Max(1f, timeoutSeconds),
                    Method = method
                };
            }

            return id;
        }

        private static void Send(
            string method, Action<string> nativeCall, Action<YandexResult> callback,
            float timeoutSeconds)
        {
            string id = BeginRequest(method, callback, timeoutSeconds);
            if (id == null) return;

            try
            {
                nativeCall(id);
            }
            catch (Exception exception)
            {
                PendingRequest request;
                if (Pending.TryGetValue(id, out request)) Pending.Remove(id);
                callback?.Invoke(YandexResult.Failure(method + ": " + exception.Message));
            }
        }

        private static void EnsureReceiver()
        {
            if (receiver != null) return;

            receiver = UnityEngine.Object.FindFirstObjectByType<YandexBridgeReceiver>();
            if (receiver != null) return;

            GameObject holder = new GameObject(ReceiverName);
            UnityEngine.Object.DontDestroyOnLoad(holder);
            receiver = holder.AddComponent<YandexBridgeReceiver>();
        }

        private static void Log(string message)
        {
            Debug.Log("[YandexGames] " + message);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Pending.Clear();
            receiver = null;
            initRequested = false;
            initializedRaised = false;
            adOpenedRaised = false;
            nextRequestId = 1;
            State = YandexSdkState.Disabled;
            LastInitError = string.Empty;
            PlayerAuthorized = false;
            PlayerId = string.Empty;
            PlayerName = string.Empty;
            PlayerPhoto = string.Empty;
            PlayerSignature = string.Empty;
            Language = "ru";
            ServerTimeMs = 0;
            initializedRaised = false;
        }

        // -----------------------------------------------------------------
        // Native entry points. The lambdas keep every DllImport behind a
        // WebGL-only compilation guard.
        // -----------------------------------------------------------------

        private static void CallShowFullscreen(string id)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_ShowFullscreen(id);
#endif
        }

        private static void CallShowRewarded(string id)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_ShowRewarded(id);
#endif
        }

        private static void CallSetBanner(string id, int show)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_SetBanner(id, show);
#endif
        }

        private static void CallGetBannerStatus(string id)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_GetBannerStatus(id);
#endif
        }

        private static void CallPlayerGetData(string id, string keysJson)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_PlayerGetData(id, keysJson);
#endif
        }

        private static void CallPlayerSetData(string id, string dataJson)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_PlayerSetData(id, dataJson);
#endif
        }

        private static void CallOpenAuthDialog(string id)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_OpenAuthDialog(id);
#endif
        }

        private static void CallLeaderboardSetScore(
            string id, string board, int score, string extraData)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_LeaderboardSetScore(id, board, score, extraData);
#endif
        }

        private static void CallLeaderboardGetEntries(
            string id, string board, int top, int around)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_LeaderboardGetEntries(id, board, top, around);
#endif
        }

        private static void CallPurchase(string id, string productId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_Purchase(id, productId);
#endif
        }

        private static void CallGetPurchases(string id)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_GetPurchases(id);
#endif
        }

        private static void CallConsumePurchase(string id, string purchaseToken)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_ConsumePurchase(id, purchaseToken);
#endif
        }

        private static void CallCanReview(string id)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_CanReview(id);
#endif
        }

        private static void CallRequestReview(string id)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_RequestReview(id);
#endif
        }

        private static void CallGetFlags(string id)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_GetFlags(id);
#endif
        }

        private static void CallIsAvailable(string id, string methodName)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            YandexGames_IsAvailable(id, methodName);
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void YandexGames_Init(
            string callbackObject, string configJson);
        [DllImport("__Internal")] private static extern void YandexGames_LoadingReady();
        [DllImport("__Internal")] private static extern void YandexGames_GameplayStart();
        [DllImport("__Internal")] private static extern void YandexGames_GameplayStop();
        [DllImport("__Internal")] private static extern void YandexGames_ShowFullscreen(
            string requestId);
        [DllImport("__Internal")] private static extern void YandexGames_ShowRewarded(
            string requestId);
        [DllImport("__Internal")] private static extern void YandexGames_SetBanner(
            string requestId, int show);
        [DllImport("__Internal")] private static extern void YandexGames_GetBannerStatus(
            string requestId);
        [DllImport("__Internal")] private static extern void YandexGames_PlayerGetData(
            string requestId, string keysJson);
        [DllImport("__Internal")] private static extern void YandexGames_PlayerSetData(
            string requestId, string dataJson);
        [DllImport("__Internal")] private static extern void YandexGames_OpenAuthDialog(
            string requestId);
        [DllImport("__Internal")] private static extern void YandexGames_LeaderboardSetScore(
            string requestId, string board, int score, string extraData);
        [DllImport("__Internal")] private static extern void YandexGames_LeaderboardGetEntries(
            string requestId, string board, int top, int around);
        [DllImport("__Internal")] private static extern void YandexGames_Purchase(
            string requestId, string productId);
        [DllImport("__Internal")] private static extern void YandexGames_GetPurchases(
            string requestId);
        [DllImport("__Internal")] private static extern void YandexGames_ConsumePurchase(
            string requestId, string purchaseToken);
        [DllImport("__Internal")] private static extern void YandexGames_CanReview(
            string requestId);
        [DllImport("__Internal")] private static extern void YandexGames_RequestReview(
            string requestId);
        [DllImport("__Internal")] private static extern void YandexGames_GetFlags(
            string requestId);
        [DllImport("__Internal")] private static extern void YandexGames_IsAvailable(
            string requestId, string methodName);
#endif
    }

    /// <summary>Receives JSON envelopes sent by the JavaScript bridge.</summary>
    public sealed class YandexBridgeReceiver : MonoBehaviour
    {
        private void Awake()
        {
            gameObject.name = YandexBridge.ReceiverName;
            DontDestroyOnLoad(gameObject);
        }

        // SendMessage target, keep the exact name and signature.
        public void OnYandexMessage(string json)
        {
            YandexBridge.HandleMessage(json);
        }

        private void Update()
        {
            YandexBridge.Tick();
        }
    }
}
