using UnityEngine;

/// <summary>
/// Состояние экранного управления. Заполняется uGUI-элементами MobileControls:
/// так касания работают и в WebGL, и при проверке мышью в браузере.
/// </summary>
public static class MobileInput
{
    private static Vector2 lookDelta;
    private static Vector2 placeTapPosition;
    private static Vector2 pointerPosition;
    private static bool placeTapQueued;
    private static bool hasPointer;
    private static bool knifePressed;

    /// <summary>Направление джойстика: x — вправо, y — вперёд. Длина 0..1.</summary>
    public static Vector2 Move { get; set; }

    /// <summary>Джойстик отклонён до упора — персонаж бежит.</summary>
    public static bool Run { get; set; }

    /// <summary>Кнопка удара удерживается.</summary>
    public static bool AttackHeld { get; set; }

    public static bool HasPointer => hasPointer;
    public static Vector2 PointerPosition => pointerPosition;

    public static void PressKnife()
    {
        knifePressed = true;
    }

    public static bool ConsumeKnife()
    {
        bool pressed = knifePressed;
        knifePressed = false;
        return pressed;
    }

    public static void AddLook(Vector2 delta)
    {
        lookDelta += delta;
    }

    /// <summary>Забирает накопленный сдвиг обзора за текущий кадр.</summary>
    public static Vector2 ConsumeLook()
    {
        Vector2 delta = lookDelta;
        lookDelta = Vector2.zero;
        return delta;
    }

    public static void SetPointer(Vector2 screenPosition)
    {
        pointerPosition = screenPosition;
        hasPointer = true;
    }

    /// <summary>Короткое касание: используется для установки постройки.</summary>
    public static void QueuePlaceTap(Vector2 screenPosition)
    {
        placeTapPosition = screenPosition;
        placeTapQueued = true;
        SetPointer(screenPosition);
    }

    public static bool ConsumePlaceTap(out Vector2 screenPosition)
    {
        screenPosition = placeTapPosition;
        bool queued = placeTapQueued;
        placeTapQueued = false;
        return queued;
    }

    public static void ClearPlaceTap()
    {
        placeTapQueued = false;
    }

    public static void Reset()
    {
        Move = Vector2.zero;
        Run = false;
        AttackHeld = false;
        knifePressed = false;
        lookDelta = Vector2.zero;
        placeTapQueued = false;
        placeTapPosition = Vector2.zero;
        pointerPosition = Vector2.zero;
        hasPointer = false;
    }
}
