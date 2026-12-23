using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Процедурный звук: все клипы генерируются в рантайме, внешние аудиофайлы не нужны.
/// Звуки короткие, поэтому озвучивание боя не требует ресурсов и работает в билде.
/// </summary>
public static class GameAudio
{
    private const int SampleRate = 44100;
    private const string VolumeKey = "MasterVolume";

    private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
    private static AudioSource[] sources;
    private static int nextSource;
    private static bool volumeLoaded;

    private static readonly HashSet<string> SuspendReasons = new HashSet<string>();

    public static float MasterVolume { get; private set; } = 0.85f;

    /// <summary>Звук выключен рекламой, потерей фокуса или платформой.</summary>
    public static bool IsSuspended => SuspendReasons.Count > 0;

    public static void SetMasterVolume(float value)
    {
        MasterVolume = Mathf.Clamp01(value);
        ApplyAudioState();
        PlayerPrefs.SetFloat(VolumeKey, MasterVolume);
    }

    public static void LoadVolume()
    {
        if (volumeLoaded) return;
        volumeLoaded = true;
        MasterVolume = PlayerPrefs.GetFloat(VolumeKey, 0.85f);
        ApplyAudioState();
    }

    /// <summary>
    /// Приостанавливает весь звук. Причины складываются: реклама и потеря
    /// фокуса могут действовать одновременно, и звук вернётся только после
    /// снятия последней причины.
    /// </summary>
    public static void Suspend(string reason)
    {
        if (string.IsNullOrEmpty(reason)) reason = "unknown";
        SuspendReasons.Add(reason);
        ApplyAudioState();
    }

    public static void Resume(string reason)
    {
        if (string.IsNullOrEmpty(reason)) reason = "unknown";
        SuspendReasons.Remove(reason);
        ApplyAudioState();
    }

    private static void ApplyAudioState()
    {
        AudioListener.volume = MasterVolume;
        AudioListener.pause = IsSuspended;
    }

    // ==========================================================
    // Публичные звуки
    // ==========================================================

    public static void PlaySwing() => Play(Clip("swing", () => BuildSwing()), 0.38f, 0.08f);
    public static void PlayHit() => Play(Clip("hit", () => BuildHit()), 0.55f, 0.06f);
    public static void PlayZombieDeath() => Play(Clip("zombieDeath", () => BuildZombieDeath()), 0.5f, 0.07f);
    public static void PlayZombieGrowl() => Play(Clip("zombieGrowl", () => BuildZombieGrowl()), 0.3f, 0.1f);
    public static void PlayBuildingHit() => Play(Clip("buildingHit", () => BuildBuildingHit()), 0.45f, 0.06f);
    public static void PlayBuildingBreak() => Play(Clip("buildingBreak", () => BuildBuildingBreak()), 0.6f, 0.05f);
    public static void PlayWaveStart() => Play(Clip("waveStart", () => BuildWaveStart()), 0.55f, 0f);
    public static void PlayWaveEnd() => Play(Clip("waveEnd", () => BuildWaveEnd()), 0.5f, 0f);
    public static void PlayUpgrade() => Play(Clip("upgrade", () => BuildUpgrade()), 0.55f, 0f);
    public static void PlayPlayerHurt() => Play(Clip("playerHurt", () => BuildPlayerHurt()), 0.55f, 0.05f);
    public static void PlayPlayerDeath() => Play(Clip("playerDeath", () => BuildPlayerDeath()), 0.65f, 0f);
    public static void PlayTurretShot() => Play(Clip("turretShot", () => BuildTurretShot()), 0.4f, 0.08f);
    public static void PlayBuild() => Play(Clip("build", () => BuildBuild()), 0.5f, 0.04f);
    public static void PlayClick() => Play(Clip("click", () => BuildClick()), 0.35f, 0f);

    // ==========================================================
    // Воспроизведение
    // ==========================================================

    private static void Play(AudioClip clip, float volume, float pitchJitter)
    {
        if (clip == null || IsSuspended) return;
        EnsureHost();

        AudioSource source = sources[nextSource];
        nextSource = (nextSource + 1) % sources.Length;

        source.Stop();
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume);
        source.pitch = 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
        source.Play();
    }

    private static void EnsureHost()
    {
        LoadVolume();

        if (sources != null && sources.Length > 0 && sources[0] != null) return;

        GameObject host = new GameObject("GameAudioHost");
        UnityEngine.Object.DontDestroyOnLoad(host);

        sources = new AudioSource[8];
        for (int i = 0; i < sources.Length; i++)
        {
            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.volume = 0.8f;
            sources[i] = source;
        }
    }

    private static AudioClip Clip(string key, Func<float[]> builder)
    {
        if (Clips.TryGetValue(key, out AudioClip existing) && existing != null) return existing;

        float[] data = builder();
        AudioClip clip = AudioClip.Create("proc_" + key, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        Clips[key] = clip;
        return clip;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Clips.Clear();
        sources = null;
        nextSource = 0;
        volumeLoaded = false;
        SuspendReasons.Clear();
        AudioListener.pause = false;
    }

    // ==========================================================
    // Синтез
    // ==========================================================

    private static float[] Buffer(float seconds)
    {
        return new float[Mathf.Max(16, Mathf.RoundToInt(seconds * SampleRate))];
    }

    private static float Env(float t, float duration, float attack, float decayPower)
    {
        float attackPart = attack <= 0.0001f ? 1f : Mathf.Clamp01(t / attack);
        float normalized = Mathf.Clamp01(t / Mathf.Max(0.001f, duration));
        return attackPart * Mathf.Pow(1f - normalized, decayPower);
    }

    private static float Noise(System.Random random)
    {
        return (float)(random.NextDouble() * 2.0 - 1.0);
    }

    private static float Saw(float phase)
    {
        return 2f * (phase - Mathf.Floor(phase + 0.5f));
    }

    private static float[] BuildSwing()
    {
        const float duration = 0.24f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(11);
        float low = 0f;
        float phase = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float n = Noise(random);
            low = low * 0.82f + n * 0.18f;

            float frequency = Mathf.Lerp(780f, 260f, normalized);
            phase += frequency / SampleRate;
            float tone = Mathf.Sin(phase * Mathf.PI * 2f) * 0.18f;

            float envelope = Mathf.Sin(Mathf.Clamp01(normalized) * Mathf.PI);
            data[i] = (low * 0.85f + tone) * envelope * 0.55f;
        }

        return data;
    }

    private static float[] BuildHit()
    {
        const float duration = 0.2f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(23);
        float phase = 0f;
        float low = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float frequency = Mathf.Lerp(120f, 44f, normalized * normalized);
            phase += frequency / SampleRate;
            float body = Mathf.Sin(phase * Mathf.PI * 2f);

            float n = Noise(random) * Mathf.Pow(1f - Mathf.Clamp01(t / 0.055f), 3f);
            low = low * 0.55f + n * 0.45f;

            data[i] = (body * 0.75f + low * 0.7f) * Mathf.Pow(1f - normalized, 2.6f) * 0.7f;
        }

        return data;
    }

    private static float[] BuildZombieDeath()
    {
        const float duration = 0.72f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(31);
        float phase = 0f;
        float low = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float frequency = Mathf.Lerp(150f, 52f, normalized);
            frequency *= 1f + Mathf.Sin(t * 42f) * 0.05f;
            phase += frequency / SampleRate;

            float growl = Saw(phase) * 0.6f + Mathf.Sin(phase * Mathf.PI * 2f) * 0.4f;
            float n = Noise(random);
            low = low * 0.88f + n * 0.12f;

            float envelope = Mathf.Clamp01(t / 0.03f) * Mathf.Pow(1f - normalized, 1.8f);
            data[i] = (growl * 0.55f + low * 0.5f) * envelope * 0.6f;
        }

        return data;
    }

    private static float[] BuildZombieGrowl()
    {
        const float duration = 0.42f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(37);
        float phase = 0f;
        float low = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float frequency = Mathf.Lerp(95f, 70f, normalized) * (1f + Mathf.Sin(t * 33f) * 0.06f);
            phase += frequency / SampleRate;
            float n = Noise(random);
            low = low * 0.85f + n * 0.15f;

            float envelope = Mathf.Clamp01(t / 0.06f) * Mathf.Pow(1f - normalized, 2f);
            data[i] = (Saw(phase) * 0.45f + low * 0.45f) * envelope * 0.5f;
        }

        return data;
    }

    private static float[] BuildBuildingHit()
    {
        const float duration = 0.18f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(53);
        float phase = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float frequency = Mathf.Lerp(240f, 150f, normalized);
            phase += frequency / SampleRate;
            float knock = Mathf.Sin(phase * Mathf.PI * 2f);

            float n = Noise(random) * Mathf.Pow(1f - Mathf.Clamp01(t / 0.02f), 4f);

            data[i] = (knock * 0.6f + n * 0.6f) * Mathf.Pow(1f - normalized, 5f) * 0.7f;
        }

        return data;
    }

    private static float[] BuildBuildingBreak()
    {
        const float duration = 0.85f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(61);
        float low = 0f;
        float thumpPhase = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float n = Noise(random);
            low = low * 0.7f + n * 0.3f;

            float thumpFrequency = Mathf.Lerp(85f, 38f, normalized);
            thumpPhase += thumpFrequency / SampleRate;
            float thump = Mathf.Sin(thumpPhase * Mathf.PI * 2f);

            float envelope = Mathf.Pow(1f - normalized, 2.4f);
            data[i] = (low * 0.75f + thump * 0.45f) * envelope * 0.75f;
        }

        return data;
    }

    private static float[] BuildWaveStart()
    {
        const float duration = 1.5f;
        float[] data = Buffer(duration);

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float vibrato = 1f + Mathf.Sin(t * 31f) * 0.012f;
            float root = Mathf.Sin(t * 196f * vibrato * Mathf.PI * 2f);
            float fifth = Mathf.Sin(t * 294f * vibrato * Mathf.PI * 2f) * 0.7f;
            float octave = Mathf.Sin(t * 392f * Mathf.PI * 2f) * 0.45f;
            float air = Mathf.Sin(t * 98f * Mathf.PI * 2f) * 0.25f;

            float envelope = Mathf.Clamp01(t / 0.16f) * Mathf.Pow(1f - normalized, 1.1f);
            data[i] = (root + fifth + octave + air) * 0.28f * envelope;
        }

        return data;
    }

    private static float[] BuildWaveEnd()
    {
        const float duration = 0.95f;
        float[] data = Buffer(duration);
        float[] notes = { 523.25f, 659.25f, 783.99f };

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;
            float sample = 0f;

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.1f;
                if (t < start) continue;

                float local = t - start;
                float envelope = Mathf.Clamp01(local / 0.01f) * Mathf.Exp(-local * 4.2f);
                sample += Mathf.Sin(t * notes[n] * Mathf.PI * 2f) * envelope * 0.3f;
            }

            data[i] = sample * Mathf.Pow(1f - normalized * 0.4f, 1.2f);
        }

        return data;
    }

    private static float[] BuildUpgrade()
    {
        const float duration = 0.75f;
        float[] data = Buffer(duration);
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;
            float sample = 0f;

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.085f;
                if (t < start) continue;

                float local = t - start;
                float envelope = Mathf.Clamp01(local / 0.008f) * Mathf.Exp(-local * 5.5f);
                sample += (Mathf.Sin(t * notes[n] * Mathf.PI * 2f) +
                           Mathf.Sin(t * notes[n] * 2f * Mathf.PI * 2f) * 0.25f) * envelope;
            }

            data[i] = sample * 0.18f * Mathf.Pow(1f - normalized * 0.3f, 1.3f);
        }

        return data;
    }

    private static float[] BuildPlayerHurt()
    {
        const float duration = 0.3f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(71);
        float phase = 0f;
        float low = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float frequency = Mathf.Lerp(148f, 92f, normalized);
            phase += frequency / SampleRate;
            float n = Noise(random);
            low = low * 0.75f + n * 0.25f;

            float envelope = Mathf.Clamp01(t / 0.02f) * Mathf.Pow(1f - normalized, 2.2f);
            data[i] = (Saw(phase) * 0.5f + low * 0.7f) * envelope * 0.6f;
        }

        return data;
    }

    private static float[] BuildPlayerDeath()
    {
        const float duration = 1.15f;
        float[] data = Buffer(duration);
        float phase = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float frequency = Mathf.Lerp(120f, 36f, normalized);
            frequency *= 1f + Mathf.Sin(t * 17f) * 0.04f;
            phase += frequency / SampleRate;

            float tone = Saw(phase) * 0.55f + Mathf.Sin(phase * Mathf.PI * 2f) * 0.45f;
            float envelope = Mathf.Clamp01(t / 0.05f) * Mathf.Pow(1f - normalized, 1.5f);
            data[i] = tone * envelope * 0.55f;
        }

        return data;
    }

    private static float[] BuildTurretShot()
    {
        const float duration = 0.16f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(83);
        float phase = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;

            float frequency = Mathf.Lerp(320f, 120f, normalized);
            phase += frequency / SampleRate;

            float twang = Mathf.Sin(phase * Mathf.PI * 2f);
            float click = Noise(random) * Mathf.Pow(1f - Mathf.Clamp01(t / 0.012f), 5f);

            data[i] = (twang * 0.45f + click * 0.7f) * Mathf.Pow(1f - normalized, 3f) * 0.6f;
        }

        return data;
    }

    private static float[] BuildBuild()
    {
        const float duration = 0.32f;
        float[] data = Buffer(duration);
        System.Random random = new System.Random(97);

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float sample = 0f;

            for (int hit = 0; hit < 2; hit++)
            {
                float start = hit * 0.13f;
                if (t < start) continue;
                float local = t - start;

                float frequency = 210f;
                float knock = Mathf.Sin(local * frequency * Mathf.PI * 2f) * Mathf.Exp(-local * 28f);
                float n = Noise(random) * Mathf.Exp(-local * 60f);
                sample += knock * 0.5f + n * 0.35f;
            }

            float envelope = Mathf.Clamp01(t / 0.005f) * Mathf.Pow(1f - t / duration, 1.4f);
            data[i] = sample * envelope * 0.55f;
        }

        return data;
    }

    private static float[] BuildClick()
    {
        const float duration = 0.06f;
        float[] data = Buffer(duration);

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float normalized = t / duration;
            data[i] = Mathf.Sin(t * 980f * Mathf.PI * 2f) * Mathf.Pow(1f - normalized, 4f) * 0.35f;
        }

        return data;
    }
}
