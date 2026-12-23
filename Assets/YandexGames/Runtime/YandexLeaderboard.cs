using System;
using System.Collections.Generic;
using UnityEngine;

namespace YandexGames
{
    /// <summary>One row shown by the in-game leaderboard window.</summary>
    public sealed class BackendLeaderboardEntry
    {
        public int Rank;
        public string Name = string.Empty;
        public int BestWave;
        public int BestScore;
        public int TotalKills;
        public bool IsMe;
    }

    /// <summary>
    /// Result of a leaderboard request. The backend is preferred because it
    /// also includes anonymous players; the official Yandex board is used as
    /// a fallback when the backend is not configured.
    /// </summary>
    public sealed class BackendLeaderboardResult
    {
        public bool Ok;
        public string Error = string.Empty;
        public string Source = string.Empty;
        public List<BackendLeaderboardEntry> Entries = new List<BackendLeaderboardEntry>();
        public BackendLeaderboardEntry Me;
    }

    /// <summary>Submits the best wave to the Yandex leaderboard once per record.</summary>
    public static class YandexLeaderboard
    {
        private const string LastSubmittedKey = "YW.LastLeaderboardScore";
        private const string BackendLastSubmittedKey = "YW.BackendLastLeaderboardScore";

        public static void SubmitIfBest(int score)
        {
            if (score <= 0) return;

            SubmitBackendIfBest(score);

            if (!YandexBridge.IsReady) return;
            if (!YandexGamesManager.FeatureEnabled("yandex_leaderboard", true)) return;

            int lastSubmitted = PlayerPrefs.GetInt(LastSubmittedKey, 0);
            if (score <= lastSubmitted) return;

            YandexSettings settings = YandexGamesManager.Settings;
            string board = settings != null && !string.IsNullOrEmpty(settings.leaderboardName)
                ? settings.leaderboardName
                : "best_wave";
            string extra = YandexPlayer.DisplayName;
            if (extra.Length > 100) extra = extra.Substring(0, 100);

            YandexBridge.LeaderboardSetScore(board, score, extra, result =>
            {
                if (result != null && result.Ok)
                {
                    PlayerPrefs.SetInt(LastSubmittedKey, score);
                    PlayerPrefs.Save();
                    if (settings != null && settings.debugLogging)
                    {
                        Debug.Log("[YandexGames] Leaderboard score submitted: " + score);
                    }
                }
                else
                {
                    Debug.LogWarning("[YandexGames] Leaderboard submit failed: " +
                                     (result != null ? result.Error : "no result"));
                }
            });
        }

        private static void SubmitBackendIfBest(int score)
        {
            YandexBackendClient backend = YandexBackendClient.Instance;
            if (backend == null || !backend.IsEnabled) return;

            if (score <= PlayerPrefs.GetInt(BackendLastSubmittedKey, 0)) return;

            backend.SubmitScore(score, success =>
            {
                if (!success) return;
                PlayerPrefs.SetInt(BackendLastSubmittedKey, score);
                PlayerPrefs.Save();
            });
        }

        public static void GetEntries(int top, int around, Action<YandexResult> callback)
        {
            YandexSettings settings = YandexGamesManager.Settings;
            string board = settings != null && !string.IsNullOrEmpty(settings.leaderboardName)
                ? settings.leaderboardName
                : "best_wave";
            YandexBridge.LeaderboardGetEntries(board, Mathf.Clamp(top, 1, 100),
                Mathf.Clamp(around, 0, 20), callback);
        }

        /// <summary>
        /// Fetches the backend board first and falls back to the Yandex board.
        /// The callback always runs exactly once.
        /// </summary>
        public static void Fetch(int limit, Action<BackendLeaderboardResult> callback)
        {
            limit = Mathf.Clamp(limit, 1, 100);

            YandexBackendClient backend = YandexBackendClient.Instance;
            if (backend != null && backend.IsEnabled)
            {
                backend.Authenticate(authenticated =>
                {
                    if (!authenticated)
                    {
                        FetchYandex(limit, callback);
                        return;
                    }

                    backend.GetLeaderboard(limit, (ok, data, error) =>
                    {
                        if (ok && data != null)
                        {
                            callback?.Invoke(ParseBackend(data));
                        }
                        else
                        {
                            FetchYandex(limit, callback);
                        }
                    });
                });
                return;
            }

            FetchYandex(limit, callback);
        }

        private static void FetchYandex(int limit, Action<BackendLeaderboardResult> callback)
        {
            if (!YandexBridge.IsReady)
            {
                callback?.Invoke(Failed("no_leaderboard"));
                return;
            }

            if (!YandexPlayer.IsAuthorized)
            {
                callback?.Invoke(Failed("not_authorized"));
                return;
            }

            GetEntries(limit, 3, result =>
            {
                if (result == null || !result.Ok)
                {
                    callback?.Invoke(Failed(result != null ? result.Error : "no_leaderboard"));
                    return;
                }

                var parsed = new BackendLeaderboardResult { Ok = true, Source = "yandex" };
                List<object> rows = result.DataList;
                if (rows == null && result.DataDictionary != null)
                {
                    rows = result.DataDictionary.GetList("entries");
                }

                if (rows != null)
                {
                    foreach (object item in rows)
                    {
                        Dictionary<string, object> row = item as Dictionary<string, object>;
                        if (row == null) continue;

                        Dictionary<string, object> player = row.GetDictionary("player");
                        string name = player != null
                            ? FirstNonEmpty(player.GetString("publicName"), player.GetString("name"), "Player")
                            : "Player";
                        string id = player != null ? player.GetString("uniqueID") : string.Empty;
                        bool isMe = !string.IsNullOrEmpty(id) && id == YandexPlayer.Id;

                        var entry = new BackendLeaderboardEntry
                        {
                            Rank = row.GetInt("rank"),
                            Name = name,
                            BestWave = row.GetInt("score"),
                            BestScore = row.GetInt("score"),
                            IsMe = isMe
                        };

                        parsed.Entries.Add(entry);
                        if (isMe) parsed.Me = entry;
                    }
                }

                callback?.Invoke(parsed);
            });
        }

        private static BackendLeaderboardResult ParseBackend(Dictionary<string, object> data)
        {
            var result = new BackendLeaderboardResult { Ok = true, Source = "server" };

            List<object> rows = data.GetList("entries");
            if (rows != null)
            {
                foreach (object item in rows)
                {
                    Dictionary<string, object> row = item as Dictionary<string, object>;
                    if (row == null) continue;

                    var entry = new BackendLeaderboardEntry
                    {
                        Rank = row.GetInt("rank"),
                        Name = FirstNonEmpty(row.GetString("name"), "Player"),
                        BestWave = row.GetInt("bestWave"),
                        BestScore = row.GetInt("bestScore"),
                        TotalKills = row.GetInt("totalKills"),
                        IsMe = row.GetBool("isMe")
                    };
                    result.Entries.Add(entry);
                    if (entry.IsMe) result.Me = entry;
                }
            }

            Dictionary<string, object> me = data.GetDictionary("me");
            if (me != null)
            {
                result.Me = new BackendLeaderboardEntry
                {
                    Rank = me.GetInt("rank"),
                    Name = FirstNonEmpty(me.GetString("name"), "Player"),
                    BestWave = me.GetInt("bestWave"),
                    BestScore = me.GetInt("bestScore"),
                    TotalKills = me.GetInt("totalKills"),
                    IsMe = true
                };
            }

            return result;
        }

        private static BackendLeaderboardResult Failed(string error)
        {
            return new BackendLeaderboardResult { Ok = false, Error = error ?? "no_leaderboard" };
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values)
            {
                if (!string.IsNullOrEmpty(value)) return value;
            }
            return string.Empty;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            // PlayerPrefs values intentionally survive domain reloads.
        }
    }
}
