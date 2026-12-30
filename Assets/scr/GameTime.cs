using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Единая точка управления временем игры.
/// Модальные окна (пауза, выбор награды) ставят timeScale в 0,
/// а хит-стоп на удар коротко замедляет игру. Оба механизма не конфликтуют.
/// </summary>
public static class GameTime
{
    private static readonly HashSet<Object> PauseOwners = new HashSet<Object>();

    private static float hitStopEnd;
    private static float hitStopScale = 0.06f;
    private static bool lastPausedState;

    public static bool IsPaused => PauseOwners.Count > 0;

    /// <summary>Called whenever the modal pause state changes.</summary>
    public static event Action<bool> PauseChanged;

    /// <summary>Сколько владельцев паузы сейчас открыто (для отладки/тестов).</summary>
    public static int PauseCount => PauseOwners.Count;

    public static void Pause(Object owner)
    {
        if (owner == null) return;

        // Чистим уничтоженные объекты, иначе пауза может «залипнуть».
        PauseOwners.RemoveWhere(o => o == null);
        PauseOwners.Add(owner);
        Apply();
    }

    public static void Resume(Object owner)
    {
        if (owner == null)
        {
            PauseOwners.Clear();
        }
        else
        {
            PauseOwners.Remove(owner);
        }

        PauseOwners.RemoveWhere(o => o == null);
        Apply();
    }

    public static void ClearPauses()
    {
        bool wasPaused = lastPausedState || PauseOwners.Count > 0;
        PauseOwners.Clear();
        hitStopEnd = 0f;
        Time.timeScale = 1f;
        lastPausedState = false;

        if (wasPaused)
        {
            try { PauseChanged?.Invoke(false); }
            catch (Exception exception) { Debug.LogException(exception); }
        }
    }

    /// <summary>Короткое замедление на попадании. Не срабатывает на паузе.</summary>
    public static void HitStop(float duration, float scale = 0.06f)
    {
        if (IsPaused || duration <= 0f) return;

        hitStopScale = Mathf.Clamp(scale, 0.01f, 0.9f);
        hitStopEnd = Mathf.Max(hitStopEnd, Time.unscaledTime + duration);
        Apply();
    }

    /// <summary>Вызывается раннером каждый кадр, чтобы снять хит-стоп по unscaled-времени.</summary>
    public static void Tick()
    {
        if (IsPaused)
        {
            if (Time.timeScale != 0f) Time.timeScale = 0f;
            return;
        }

        float target = Time.unscaledTime < hitStopEnd ? hitStopScale : 1f;

        if (!Mathf.Approximately(Time.timeScale, target))
        {
            Time.timeScale = target;
        }
    }

    private static void Apply()
    {
        bool paused = IsPaused;

        if (paused)
        {
            Time.timeScale = 0f;
        }
        else
        {
            Time.timeScale = Time.unscaledTime < hitStopEnd ? hitStopScale : 1f;
        }

        if (paused == lastPausedState) return;
        lastPausedState = paused;

        try { PauseChanged?.Invoke(paused); }
        catch (Exception exception) { Debug.LogException(exception); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        PauseOwners.Clear();
        hitStopEnd = 0f;
        lastPausedState = false;
        Time.timeScale = 1f;
    }

    #if !LAN_PROTOTYPE
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    #endif
    private static void BootstrapRunner()
    {
        if (Object.FindFirstObjectByType<GameTimeRunner>() != null) return;

        GameObject holder = new GameObject("GameTimeRunner");
        Object.DontDestroyOnLoad(holder);
        holder.AddComponent<GameTimeRunner>();
    }
}

/// <summary>Служебный компонент, который снимает хит-стоп по unscaled-времени.</summary>
public class GameTimeRunner : MonoBehaviour
{
    private void Update()
    {
        GameTime.Tick();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) return;
        GameTime.Tick();
    }
}
