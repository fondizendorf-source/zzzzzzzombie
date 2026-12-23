using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Кнопка, реагирующая на нажатие и отпускание. Нужна для удара:
/// пока палец на кнопке, PlayerController бьёт с обычным кулдауном.
/// </summary>
public class MobileHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public Action onDown;
    public Action onUp;

    private bool pressed;

    public void OnPointerDown(PointerEventData eventData)
    {
        pressed = true;
        onDown?.Invoke();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Release();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        Release();
    }

    private void OnDisable()
    {
        Release();
    }

    private void Release()
    {
        if (!pressed) return;

        pressed = false;
        onUp?.Invoke();
    }
}
