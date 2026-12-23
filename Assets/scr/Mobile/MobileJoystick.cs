using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Экранный джойстик движения. Работает через события uGUI, поэтому
/// одинаково реагирует на касание и на мышь.
/// </summary>
public class MobileJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public RectTransform knob;
    public float radius = 105f;

    private int activePointer = -1;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (activePointer != -1) return;

        activePointer = eventData.pointerId;
        UpdateInput(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointer) return;

        UpdateInput(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointer) return;

        ResetInput();
    }

    private void OnDisable()
    {
        ResetInput();
    }

    private void UpdateInput(PointerEventData eventData)
    {
        RectTransform rect = (RectTransform)transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rect, eventData.position, eventData.pressEventCamera, out Vector2 local))
        {
            return;
        }

        Vector2 direction = local / Mathf.Max(1f, radius);
        if (direction.magnitude > 1f) direction = direction.normalized;

        if (knob != null) knob.anchoredPosition = direction * radius;

        // Небольшая мёртвая зона, чтобы палец не дёргал персонажа.
        MobileInput.Move = direction.magnitude < 0.12f ? Vector2.zero : direction;
        MobileInput.Run = direction.magnitude > 0.92f;
    }

    private void ResetInput()
    {
        activePointer = -1;
        MobileInput.Move = Vector2.zero;
        MobileInput.Run = false;

        if (knob != null) knob.anchoredPosition = Vector2.zero;
    }
}
