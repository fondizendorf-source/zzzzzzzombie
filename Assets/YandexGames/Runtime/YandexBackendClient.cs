using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Networking;

namespace YandexGames
{
    /// <summary>
    /// Client for the separate Zombie Waves backend. Every operation is
    /// optional and fails silently: local saves remain the source of truth.
    /// </summary>
    public sealed class YandexBackendClient : MonoBehaviour
    {
        private sealed class ApiResponse
        {
            public bool Ok;
            public long Status;
            public object Data;
            public string Error = string.Empty;

            public Dictionary<string, object> Dictionary => Data as Dictionary<string, object>;
            public List<object> DataList => Data as List<object>;

            public static ApiResponse Failure(string error, long status = 0)
            {
                return new ApiResponse { Ok = false, Status = status, Error = error };
            }
        }

        private const string TokenKey = "YW.BackendToken";
        private const string TokenExpiresKey = "YW.BackendTokenExpires";
        private const string DeviceKey = "YW.DeviceId";

        public static YandexBackendClient Instance { get; private set; }

        public bool IsEnabled { get; private set; }
        public bool IsAuthenticated { get; private set; }
        public string PlayerId { get; private set; } = string.Empty;

        private string baseUrl = string.Empty;
        private string token = string.Empty;
        private long tokenExpiresAt;
        private string clientVersion = "1.0.0";
        private bool authenticating;
        private readonly List<Action<bool>> authWaiters = new List<Action<bool>>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            token = PlayerPrefs.GetString(TokenKey, string.Empty);
            tokenExpiresAt = PlayerPrefs.GetInt(TokenExpiresKey, 0);
            IsAuthenticated = IsTokenValid();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Configure(YandexSettings settings)
        {
            baseUrl = settings != null ? (settings.backendBaseUrl ?? string.Empty).Trim() : string.Empty;
            baseUrl = baseUrl.TrimEnd('/');
            clientVersion = settings != null ? settings.clientVersion : "1.0.0";

            IsEnabled = baseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(baseUrl) && !IsEnabled)
            {
                Debug.LogWarning("[YandexGames] Backend URL must start with http(s)://: " + baseUrl);
            }

            if (!string.IsNullOrEmpty(token) && !IsTokenValid()) ClearToken();
        }

        public void Authenticate(Action<bool> callback)
        {
            if (!IsEnabled)
            {
                callback?.Invoke(false);
                return;
            }

            if (IsTokenValid())
            {
                IsAuthenticated = true;
                callback?.Invoke(true);
                return;
            }

            if (authenticating)
            {
                if (callback != null) authWaiters.Add(callback);
                return;
            }

            authenticating = true;
            if (callback != null) authWaiters.Add(callback);
            StartCoroutine(AuthenticateRoutine());
        }

        private IEnumerator AuthenticateRoutine()
        {
            ApiResponse response = null;

            if (YandexPlayer.IsAuthorized && !string.IsNullOrEmpty(YandexPlayer.Signature))
            {
                var signedBody = new Dictionary<string, object>
                {
                    ["signature"] = YandexPlayer.Signature,
                    ["yandex_id"] = YandexPlayer.Id,
                    ["display_name"] = YandexPlayer.DisplayName,
                    ["language"] = YandexPlayer.Language
                };

                yield return SendRequest("POST", "/auth/yandex", Json.Serialize(signedBody), false,
                    result => response = result);

                if (response != null && response.Ok)
                {
                    ApplyAuth(response);
                }
                else if (response != null)
                {
                    Debug.LogWarning("[YandexGames] Signed auth failed, using guest account: " +
                                     response.Status + " " + response.Error);
                }
            }

            if ((response == null || !response.Ok))
            {
                var guestBody = new Dictionary<string, object>
                {
                    ["guestId"] = GetDeviceId(),
                    ["name"] = YandexPlayer.DisplayName,
                    ["language"] = YandexPlayer.Language
                };

                response = null;
                yield return SendRequest("POST", "/auth/guest", Json.Serialize(guestBody), false,
                    result => response = result);

                if (response != null && response.Ok) ApplyAuth(response);
            }

            bool success = response != null && response.Ok && IsAuthenticated;
            authenticating = false;

            Action<bool>[] waiters = authWaiters.ToArray();
            authWaiters.Clear();
            foreach (Action<bool> waiter in waiters)
            {
                try { waiter?.Invoke(success); }
                catch (Exception exception) { Debug.LogException(exception); }
            }
        }

        private void ApplyAuth(ApiResponse response)
        {
            Dictionary<string, object> data = response.Dictionary;
            if (data == null) return;

            string newToken = data.GetString("token");
            int expiresIn = data.GetInt("expiresIn", data.GetInt("expires_in", 0));
            if (string.IsNullOrEmpty(newToken) || expiresIn <= 0) return;

            token = newToken;
            tokenExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + expiresIn;
            IsAuthenticated = true;

            Dictionary<string, object> player = data.GetDictionary("player");
            if (player != null) PlayerId = player.GetString("id");

            PlayerPrefs.SetString(TokenKey, token);
            PlayerPrefs.SetInt(TokenExpiresKey, (int)Math.Min(tokenExpiresAt, int.MaxValue));
            PlayerPrefs.Save();
        }

        public void GetSave(Action<bool, int, Dictionary<string, object>, string> callback)
        {
            SendAuthorized("GET", "/saves/profile", null, response =>
            {
                if (callback == null) return;
                if (response == null || !response.Ok)
                {
                    callback(false, 0, null, response != null ? response.Error : "No response");
                    return;
                }

                Dictionary<string, object> data = response.Dictionary;
                int revision = data.GetInt("revision", 0);
                Dictionary<string, object> save = data.GetDictionary("value");
                if (save == null) save = new Dictionary<string, object>();
                callback(true, revision, save, string.Empty);
            });
        }

        public void PutSave(
            Dictionary<string, object> data, int revision,
            Action<bool, int, Dictionary<string, object>, string> callback)
        {
            var body = new Dictionary<string, object>
            {
                ["value"] = data ?? new Dictionary<string, object>(),
                ["baseRevision"] = Mathf.Max(0, revision)
            };

            SendAuthorized("PUT", "/saves/profile", Json.Serialize(body), response =>
            {
                if (callback == null) return;

                if (response != null && response.Ok)
                {
                    Dictionary<string, object> result = response.Dictionary;
                    callback(true, result.GetInt("revision", revision),
                        data, string.Empty);
                    return;
                }

                if (response != null && response.Status == 409)
                {
                    Dictionary<string, object> current = response.Dictionary != null
                        ? response.Dictionary.GetDictionary("current")
                        : null;
                    int currentRevision = current != null ? current.GetInt("revision", 0) : 0;
                    Dictionary<string, object> currentData = current != null
                        ? current.GetDictionary("value")
                        : null;
                    callback(false, currentRevision, currentData, "conflict");
                    return;
                }

                callback(false, revision, null,
                    response != null ? response.Error : "No response");
            });
        }

        public void SubmitScore(int score, Action<bool> callback)
        {
            var body = new Dictionary<string, object>
            {
                ["score"] = Mathf.Max(0, score),
                ["extra_data"] = YandexPlayer.DisplayName
            };

            SendAuthorized("POST", "/leaderboard/best_wave/score", Json.Serialize(body), response =>
            {
                callback?.Invoke(response != null && response.Ok);
            });
        }

        public void GetLeaderboard(
            int limit, Action<bool, Dictionary<string, object>, string> callback)
        {
            string safeLimit = Mathf.Clamp(limit, 1, 100).ToString(CultureInfo.InvariantCulture);
            SendAuthorized("GET", "/leaderboard?metric=best_wave&limit=" + safeLimit, null, response =>
            {
                if (response == null || !response.Ok)
                {
                    callback?.Invoke(false, null,
                        response != null ? response.Error : "No response");
                    return;
                }

                callback?.Invoke(true, response.Dictionary, string.Empty);
            });
        }

        public void FetchConfig(Action<Dictionary<string, object>> callback)
        {
            if (!IsEnabled)
            {
                callback?.Invoke(null);
                return;
            }

            StartCoroutine(SendRequest("GET", "/config", null, false, response =>
            {
                callback?.Invoke(response != null && response.Ok
                    ? response.Dictionary
                    : null);
            }));
        }

        public void TrackEvents(List<object> events, Action<bool> callback)
        {
            if (!IsEnabled || events == null || events.Count == 0)
            {
                callback?.Invoke(false);
                return;
            }

            var body = new Dictionary<string, object> { ["events"] = events };
            bool authorized = IsTokenValid();

            StartCoroutine(SendRequest("POST", "/events", Json.Serialize(body),
                authorized, response =>
                {
                    if (authorized && response != null && response.Status == 401)
                    {
                        StartCoroutine(SendRequest("POST", "/events",
                            Json.Serialize(body), false, retry =>
                            {
                                callback?.Invoke(retry != null && retry.Ok);
                            }));
                        return;
                    }

                    callback?.Invoke(response != null && response.Ok);
                }));
        }

        public void VerifyPurchases(
            List<string> signatures, Action<bool, List<object>, string> callback)
        {
            if (!IsEnabled || signatures == null || signatures.Count == 0)
            {
                callback?.Invoke(false, null, "Backend is disabled");
                return;
            }

            var body = new Dictionary<string, object> { ["signatures"] = signatures };
            SendAuthorized("POST", "/purchases/verify-list", Json.Serialize(body), response =>
            {
                if (response == null || !response.Ok)
                {
                    callback?.Invoke(false, null,
                        response != null ? response.Error : "No response");
                    return;
                }

                callback?.Invoke(true, response.Dictionary.GetList("items"), string.Empty);
            });
        }

        public void GetEntitlements(Action<bool, List<object>> callback)
        {
            SendAuthorized("GET", "/purchases/entitlements", null, response =>
            {
                callback?.Invoke(response != null && response.Ok,
                    response != null ? response.DataList : null);
            });
        }

        private void EnsureAuthenticated(Action<bool> callback)
        {
            if (!IsEnabled)
            {
                callback(false);
                return;
            }

            if (IsTokenValid())
            {
                IsAuthenticated = true;
                callback(true);
                return;
            }

            Authenticate(callback);
        }

        private void SendAuthorized(
            string method, string path, string body, Action<ApiResponse> callback)
        {
            EnsureAuthenticated(ok =>
            {
                if (!ok)
                {
                    callback?.Invoke(ApiResponse.Failure("Backend authentication failed"));
                    return;
                }

                StartCoroutine(SendRequest(method, path, body, true, response =>
                {
                    if (response != null && response.Status == 401)
                    {
                        ClearToken();
                        EnsureAuthenticated(retryAuth =>
                        {
                            if (!retryAuth)
                            {
                                callback?.Invoke(response);
                                return;
                            }

                            StartCoroutine(SendRequest(method, path, body, true,
                                retryResponse => callback?.Invoke(retryResponse)));
                        });
                        return;
                    }

                    callback?.Invoke(response);
                }));
            });
        }

        private IEnumerator SendRequest(
            string method, string path, string body, bool authorized,
            Action<ApiResponse> callback)
        {
            if (!IsEnabled)
            {
                callback?.Invoke(ApiResponse.Failure("Backend is disabled"));
                yield break;
            }

            if (authorized && string.IsNullOrEmpty(token))
            {
                callback?.Invoke(ApiResponse.Failure("No access token", 401));
                yield break;
            }

            string url = baseUrl + "/api/v1" + path;
            using (UnityWebRequest request = new UnityWebRequest(url, method))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = 20;
                request.SetRequestHeader("Accept", "application/json");
                request.SetRequestHeader("X-Client-Version", clientVersion ?? "1.0.0");

                if (authorized && !string.IsNullOrEmpty(token))
                {
                    request.SetRequestHeader("Authorization", "Bearer " + token);
                }

                if (!string.IsNullOrEmpty(body) && method != "GET")
                {
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(body);
                    request.uploadHandler = new UploadHandlerRaw(bytes);
                    request.SetRequestHeader("Content-Type", "application/json");
                }

                yield return request.SendWebRequest();

                long status = request.responseCode;
                string text = request.downloadHandler != null
                    ? request.downloadHandler.text
                    : string.Empty;

                if ((status == 0 && request.result != UnityWebRequest.Result.Success) || status >= 500)
                {
                    string error = string.IsNullOrEmpty(request.error)
                        ? "HTTP " + status
                        : request.error;
                    callback?.Invoke(ApiResponse.Failure(error, status));
                    yield break;
                }

                object parsed = null;
                if (!string.IsNullOrEmpty(text))
                {
                    try { parsed = Json.Deserialize(text); }
                    catch (Exception exception)
                    {
                        callback?.Invoke(ApiResponse.Failure("Bad JSON: " + exception.Message, status));
                        yield break;
                    }
                }

                callback?.Invoke(new ApiResponse
                {
                    Ok = status >= 200 && status < 300,
                    Status = status,
                    Data = parsed,
                    Error = status >= 200 && status < 300 ? string.Empty : "HTTP " + status
                });
            }
        }

        private bool IsTokenValid()
        {
            return !string.IsNullOrEmpty(token) &&
                   tokenExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60;
        }

        private void ClearToken()
        {
            token = string.Empty;
            tokenExpiresAt = 0;
            IsAuthenticated = false;
            PlayerId = string.Empty;
            PlayerPrefs.DeleteKey(TokenKey);
            PlayerPrefs.DeleteKey(TokenExpiresKey);
        }

        private static string GetDeviceId()
        {
            string id = PlayerPrefs.GetString(DeviceKey, string.Empty);
            if (!string.IsNullOrEmpty(id)) return id;

            id = Guid.NewGuid().ToString("N");
            PlayerPrefs.SetString(DeviceKey, id);
            PlayerPrefs.Save();
            return id;
        }
    }
}
