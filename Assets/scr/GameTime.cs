using System.Collections.Generic;
using UnityEngine;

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

    public static bool IsPaused => PauseOwners.Count > 0;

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
        PauseOwners.Clear();
        hitStopEnd = 0f;
        Time.timeScale = 1f;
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
        if (IsPaused)
        {
            Time.timeScale = 0f;
            return;
        }

        Time.timeScale = Time.unscaledTime < hitStopEnd ? hitStopScale : 1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        PauseOwners.Clear();
        hitStopEnd = 0f;
        Time.timeScale = 1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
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
