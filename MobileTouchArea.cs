using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Прозрачная область обзора. Перетаскивание вращает камеру, короткое
/// касание используется для установки постройки.
/// </summary>
public class MobileTouchArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    private const float TapDistance = 18f;
    private const float LookSensitivity = 0.18f;

    private int activePointer = -1;
    private float dragDistance;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (activePointer != -1) return;

        activePointer = eventData.pointerId;
        dragDistance = 0f;
        MobileInput.SetPointer(eventData.position);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointer) return;

        dragDistance += eventData.delta.magnitude;
        MobileInput.SetPointer(eventData.position);

        bool placing = BuildManager.Instance != null && BuildManager.Instance.IsPlacing;
        if (!placing)
        {
            MobileInput.AddLook(eventData.delta * LookSensitivity);
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointer) return;

        activePointer = -1;
        MobileInput.SetPointer(eventData.position);

        if (dragDistance < TapDistance)
        {
            MobileInput.QueuePlaceTap(eventData.position);
        }
    }

    private void OnDisable()
    {
        activePointer = -1;
    }
}
