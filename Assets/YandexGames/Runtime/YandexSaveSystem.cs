using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace YandexGames
{
    /// <summary>
    /// Local, Yandex cloud and backend save synchronization. The local
    /// PlayerPrefs copy is always available; cloud/backend are best-effort.
    /// </summary>
    public static class YandexSaveSystem
    {
        private const string KillsKey = "YW.TotalKills";
        private const string GoldKey = "YW.TotalGold";
        private const string SecondsKey = "YW.PlaySeconds";
        private const string RunsKey = "YW.Runs";
        private const string UpdatedKey = "YW.SaveUpdatedAt";
        private const string RevisionKey = "YW.BackendRevision";
        private const string CloudKey = "save";

        private static MonoBehaviour runner;
        private static bool initialized;
        private static bool syncing;
        private static float lastSaveAt = -100f;
        private static float secondsCarry;
        private static int revision;

        public static bool IsInitialized => initialized;
        public static bool IsSyncing => syncing;
        public static int Revision => revision;
        public static int BestWave => PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);

        public static void Initialize(MonoBehaviour host)
        {
            if (initialized || host == null) return;

            runner = host;
            initialized = true;
            revision = PlayerPrefs.GetInt(RevisionKey, 0);
            if (!PlayerPrefs.HasKey(UpdatedKey)) SaveUpdatedAt(0);

            runner.StartCoroutine(SyncRoutine());
        }

        public static void AddKill()
        {
            PlayerPrefs.SetInt(KillsKey, PlayerPrefs.GetInt(KillsKey, 0) + 1);
        }

        public static void AddGoldEarned(int amount)
        {
            if (amount <= 0) return;
            PlayerPrefs.SetInt(GoldKey, PlayerPrefs.GetInt(GoldKey, 0) + amount);
        }

        public static void AddRun()
        {
            PlayerPrefs.SetInt(RunsKey, PlayerPrefs.GetInt(RunsKey, 0) + 1);
        }

        public static void AddPlaySeconds(float seconds)
        {
            if (seconds <= 0f) return;
            secondsCarry += seconds;
            if (secondsCarry < 1f) return;

            int whole = Mathf.FloorToInt(secondsCarry);
            secondsCarry -= whole;
            PlayerPrefs.SetInt(SecondsKey, PlayerPrefs.GetInt(SecondsKey, 0) + whole);
        }

        public static void OnWaveCompleted(int wave, int bestWave)
        {
            if (bestWave > PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0))
            {
                PlayerPrefs.SetInt(UpgradeSystem.BestWaveKey, bestWave);
            }

            YandexLeaderboard.SubmitIfBest(bestWave);
            SaveNow("wave_" + wave);
        }

        public static void OnSceneLoaded()
        {
            ApplyBestToWaveManager();
        }

        /// <summary>Re-runs the cloud/backend merge after a late SDK login.</summary>
        public static void RequestCloudSync()
        {
            if (!initialized || syncing || runner == null) return;
            runner.StartCoroutine(SyncRoutine());
        }

        public static void SaveNow(string reason, bool force = false)
        {
            if (!initialized) return;
            if (!force && Time.unscaledTime - lastSaveAt < 2f) return;
            lastSaveAt = Time.unscaledTime;

            int liveBest = WaveManager.Instance != null
                ? WaveManager.Instance.BestWave
                : PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);
            if (liveBest > PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0))
            {
                PlayerPrefs.SetInt(UpgradeSystem.BestWaveKey, liveBest);
            }

            long updatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Dictionary<string, object> data = BuildData(updatedAt);
            SaveUpdatedAt(updatedAt);
            PlayerPrefs.Save();

            if (syncing) return;

            PushCloud(data);
            PushBackend(data, 0);

            if (!string.IsNullOrEmpty(reason) &&
                YandexGamesManager.Settings != null &&
                YandexGamesManager.Settings.verboseLogging)
            {
                Debug.Log("[YandexGames] Save: " + reason + " revision=" + revision);
            }
        }

        private static IEnumerator SyncRoutine()
        {
            syncing = true;

            Dictionary<string, object> local = BuildData(GetUpdatedAt());
            Dictionary<string, object> merged = local;

            if (YandexBridge.IsReady && YandexGamesManager.Settings != null &&
                YandexGamesManager.Settings.enableCloudSaves)
            {
                bool done = false;
                YandexResult cloudResult = null;

                YandexBridge.PlayerGetData(new[] { CloudKey }, result =>
                {
                    cloudResult = result;
                    done = true;
                });

                float deadline = Time.unscaledTime + 15f;
                while (!done && Time.unscaledTime < deadline) yield return null;

                if (cloudResult != null && cloudResult.Ok)
                {
                    Dictionary<string, object> cloud = ExtractCloudSave(cloudResult.DataDictionary);
                    if (cloud != null) merged = Merge(merged, cloud);
                }
                else if (cloudResult != null)
                {
                    Debug.Log("[YandexGames] Cloud save unavailable: " + cloudResult.Error);
                }
            }

            YandexBackendClient backend = YandexBackendClient.Instance;
            if (backend != null && backend.IsEnabled)
            {
                bool authDone = false;
                bool authOk = false;
                backend.Authenticate(ok =>
                {
                    authOk = ok;
                    authDone = true;
                });

                float authDeadline = Time.unscaledTime + 30f;
                while (!authDone && Time.unscaledTime < authDeadline) yield return null;

                if (authOk)
                {
                    bool saveDone = false;
                    bool saveOk = false;
                    int backendRevision = 0;
                    Dictionary<string, object> backendData = null;

                    backend.GetSave((ok, rev, data, error) =>
                    {
                        saveOk = ok;
                        backendRevision = rev;
                        backendData = data;
                        saveDone = true;
                    });

                    float saveDeadline = Time.unscaledTime + 25f;
                    while (!saveDone && Time.unscaledTime < saveDeadline) yield return null;

                    if (saveOk)
                    {
                        revision = backendRevision;
                        PlayerPrefs.SetInt(RevisionKey, revision);
                        if (backendData != null) merged = Merge(merged, backendData);
                    }
                }
            }

            ApplyMerged(merged);
            syncing = false;

            YandexLeaderboard.SubmitIfBest(PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0));
            SaveNow("startup", true);
        }

        private static Dictionary<string, object> BuildData(long updatedAt)
        {
            int best = PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);
            if (WaveManager.Instance != null && WaveManager.Instance.BestWave > best)
            {
                best = WaveManager.Instance.BestWave;
            }

            return new Dictionary<string, object>
            {
                ["schema"] = 1,
                ["best_wave"] = best,
                ["total_kills"] = PlayerPrefs.GetInt(KillsKey, 0),
                ["total_gold_earned"] = PlayerPrefs.GetInt(GoldKey, 0),
                ["play_seconds"] = PlayerPrefs.GetInt(SecondsKey, 0),
                ["runs"] = PlayerPrefs.GetInt(RunsKey, 0),
                ["master_volume"] = (double)PlayerPrefs.GetFloat("MasterVolume", 0.85f),
                ["mouse_sensitivity"] = (double)PlayerPrefs.GetFloat("MouseSensitivity", 2.8f),
                ["updated_at"] = updatedAt
            };
        }

        private static Dictionary<string, object> Merge(
            Dictionary<string, object> local, Dictionary<string, object> remote)
        {
            if (local == null) return remote;
            if (remote == null) return local;

            Dictionary<string, object> result = new Dictionary<string, object>(local);
            string[] maximumKeys =
            {
                "best_wave", "total_kills", "total_gold_earned", "play_seconds", "runs"
            };

            foreach (string key in maximumKeys)
            {
                long left = local.GetLong(key, 0);
                long right = remote.GetLong(key, 0);
                if (right > left) result[key] = right;
            }

            long localUpdated = local.GetLong("updated_at", 0);
            long remoteUpdated = remote.GetLong("updated_at", 0);

            if (remoteUpdated > localUpdated)
            {
                result["updated_at"] = remoteUpdated;
                result["master_volume"] = GetFloat(remote, "master_volume", 0.85f);
                result["mouse_sensitivity"] = GetFloat(remote, "mouse_sensitivity", 2.8f);
            }

            return result;
        }

        private static void ApplyMerged(Dictionary<string, object> merged)
        {
            if (merged == null) return;

            int best = (int)Math.Min(merged.GetLong("best_wave", 0), int.MaxValue);
            if (best > PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0))
            {
                PlayerPrefs.SetInt(UpgradeSystem.BestWaveKey, best);
            }

            SetMax(KillsKey, merged.GetLong("total_kills", 0));
            SetMax(GoldKey, merged.GetLong("total_gold_earned", 0));
            SetMax(SecondsKey, merged.GetLong("play_seconds", 0));
            SetMax(RunsKey, merged.GetLong("runs", 0));

            long remoteUpdated = merged.GetLong("updated_at", 0);
            long localUpdated = GetUpdatedAt();

            if (remoteUpdated > localUpdated)
            {
                float volume = Mathf.Clamp01(GetFloat(merged, "master_volume", 0.85f));
                float sensitivity = Mathf.Clamp(GetFloat(merged, "mouse_sensitivity", 2.8f),
                    0.3f, 10f);

                GameAudio.SetMasterVolume(volume);
                PlayerPrefs.SetFloat("MouseSensitivity", sensitivity);

                CameraFollow camera = UnityEngine.Object.FindFirstObjectByType<CameraFollow>();
                if (camera != null) camera.MouseSensitivity = sensitivity;

                SaveUpdatedAt(remoteUpdated);
            }

            PlayerPrefs.Save();
            ApplyBestToWaveManager();
        }

        private static void ApplyBestToWaveManager()
        {
            int best = PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);
            if (WaveManager.Instance != null) WaveManager.Instance.ApplyExternalBestWave(best);
        }

        private static void PushCloud(Dictionary<string, object> data)
        {
            if (!YandexBridge.IsReady) return;
            if (YandexGamesManager.Settings == null ||
                !YandexGamesManager.Settings.enableCloudSaves) return;

            var payload = new Dictionary<string, object> { [CloudKey] = data };
            YandexBridge.PlayerSetData(payload, result =>
            {
                if (result == null || !result.Ok)
                {
                    Debug.LogWarning("[YandexGames] Cloud save failed: " +
                                     (result != null ? result.Error : "no result"));
                }
            });
        }

        private static void PushBackend(Dictionary<string, object> data, int attempt)
        {
            YandexBackendClient backend = YandexBackendClient.Instance;
            if (backend == null || !backend.IsEnabled) return;

            backend.PutSave(data, revision, (ok, newRevision, current, error) =>
            {
                if (ok)
                {
                    revision = newRevision;
                    PlayerPrefs.SetInt(RevisionKey, revision);
                    PlayerPrefs.Save();
                    return;
                }

                if (error == "conflict" && current != null && attempt < 2)
                {
                    revision = newRevision;
                    Dictionary<string, object> merged = Merge(data, current);
                    ApplyMerged(merged);
                    PushBackend(merged, attempt + 1);
                }
            });
        }

        private static Dictionary<string, object> ExtractCloudSave(
            Dictionary<string, object> root)
        {
            if (root == null) return null;

            object value;
            if (root.TryGetValue(CloudKey, out value))
            {
                Dictionary<string, object> nested = value as Dictionary<string, object>;
                if (nested != null) return nested;

                string encoded = value as string;
                if (!string.IsNullOrEmpty(encoded))
                {
                    try
                    {
                        return Json.Deserialize(encoded) as Dictionary<string, object>;
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("[YandexGames] Bad cloud save JSON: " + exception.Message);
                    }
                }
            }

            return root.ContainsKey("best_wave") ? root : null;
        }

        private static void SetMax(string key, long value)
        {
            int current = PlayerPrefs.GetInt(key, 0);
            int clamped = (int)Math.Min(Math.Max(0L, value), int.MaxValue);
            if (clamped > current) PlayerPrefs.SetInt(key, clamped);
        }

        private static long GetUpdatedAt()
        {
            string value = PlayerPrefs.GetString(UpdatedKey, "0");
            long parsed;
            return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture,
                out parsed) ? parsed : 0L;
        }

        private static void SaveUpdatedAt(long value)
        {
            PlayerPrefs.SetString(UpdatedKey,
                Math.Max(0L, value).ToString(CultureInfo.InvariantCulture));
        }

        private static float GetFloat(
            Dictionary<string, object> data, string key, float fallback)
        {
            if (data == null || !data.TryGetValue(key, out object value) || value == null)
            {
                return fallback;
            }

            if (value is double number) return (float)number;
            if (value is long integer) return integer;
            if (value is int intValue) return intValue;

            float parsed;
            if (float.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }

            return fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            runner = null;
            initialized = false;
            syncing = false;
            lastSaveAt = -100f;
            secondsCarry = 0f;
            revision = 0;
        }
    }
}
