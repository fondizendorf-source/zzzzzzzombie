using System;
using System.Collections.Generic;
using UnityEngine;

namespace YandexGames
{
    /// <summary>
    /// Small batch queue for gameplay analytics. Events are sent to the
    /// optional backend and silently dropped when it is not configured.
    /// </summary>
    public static class YandexAnalytics
    {
        private const int MaxQueued = 80;
        private const float FlushInterval = 20f;

        private static readonly List<Dictionary<string, object>> Queue =
            new List<Dictionary<string, object>>();

        private static float nextFlushAt;
        private static bool flushing;

        public static void Track(string name, Dictionary<string, object> properties = null)
        {
            if (string.IsNullOrEmpty(name)) return;

            if (YandexBackendClient.Instance == null ||
                !YandexBackendClient.Instance.IsEnabled)
            {
                return;
            }

            var item = new Dictionary<string, object>
            {
                ["name"] = name,
                ["ts"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            if (properties != null && properties.Count > 0)
            {
                item["payload"] = properties;
            }

            Queue.Add(item);
            if (Queue.Count > MaxQueued)
            {
                Queue.RemoveRange(0, Queue.Count - MaxQueued);
            }
        }

        public static void Tick()
        {
            if (flushing) return;
            if (Time.unscaledTime < nextFlushAt) return;
            nextFlushAt = Time.unscaledTime + FlushInterval;
            Flush();
        }

        public static void Flush()
        {
            if (flushing || Queue.Count == 0) return;
            YandexBackendClient backend = YandexBackendClient.Instance;
            if (backend == null || !backend.IsEnabled)
            {
                Queue.Clear();
                return;
            }

            flushing = true;
            int count = Mathf.Min(Queue.Count, 100);
            var batch = new List<object>(count);
            for (int i = 0; i < count; i++) batch.Add(Queue[i]);
            Queue.RemoveRange(0, count);

            backend.TrackEvents(batch, success =>
            {
                flushing = false;
                if (!success && batch.Count > 0)
                {
                    // Keep the newest events, but do not let a long offline
                    // session grow the queue without bound.
                    for (int i = batch.Count - 1; i >= 0; i--)
                    {
                        if (Queue.Count >= MaxQueued) break;
                        Queue.Insert(0, batch[i] as Dictionary<string, object>);
                    }
                }
            });
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Queue.Clear();
            nextFlushAt = 0f;
            flushing = false;
        }
    }
}
