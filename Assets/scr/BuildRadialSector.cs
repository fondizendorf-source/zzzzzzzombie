using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Сектор кругового меню построек. Рисует часть кольца и принимает клики
/// только внутри своего углового сектора, а не по всему прямоугольнику.
/// CanvasRenderer обязателен: в uGUI 2.5 его больше не добавляет сам Graphic.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class BuildRadialSector : MaskableGraphic,
    IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler
{
    public float innerRadius = 96f;
    public float outerRadius = 372f;
    public float startAngle = 0f;
    public float endAngle = 60f;
    [SerializeField] private int arcSegments = 18;

    private Color baseColor = Color.white;
    private bool hovered;
    private bool pressed;

    public void SetBaseColor(Color value)
    {
        if (baseColor == value) return;

        baseColor = value;
        ApplyVisual();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        float a0 = Mathf.Min(startAngle, endAngle);
        float a1 = Mathf.Max(startAngle, endAngle);
        int segments = Mathf.Max(2, arcSegments);

        for (int i = 0; i <= segments; i++)
        {
            float angle = Mathf.LerpUnclamped(a0, a1, i / (float)segments) * Mathf.Deg2Rad;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

            vh.AddVert(direction * innerRadius, color, Vector2.zero);
            vh.AddVert(direction * outerRadius, color, Vector2.zero);
        }

        for (int i = 0; i < segments; i++)
        {
            int innerA = i * 2;
            int outerA = innerA + 1;
            int innerB = innerA + 2;
            int outerB = innerA + 3;

            vh.AddTriangle(innerA, outerA, innerB);
            vh.AddTriangle(innerB, outerA, outerB);
        }
    }

    /// <summary>
    /// Клик засчитывается только внутри кольца и углового сектора.
    /// Без этого перекрывающиеся прямоугольники секторов ловили бы все клики.
    /// </summary>
    public override bool Raycast(Vector2 screenPoint, Camera eventCamera)
    {
        if (!base.Raycast(screenPoint, eventCamera)) return false;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rectTransform, screenPoint, eventCamera, out Vector2 local)) return false;

        float radius = local.magnitude;
        if (radius < innerRadius || radius > outerRadius) return false;

        float angle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
        return ContainsAngle(angle);
    }

    private bool ContainsAngle(float angle)
    {
        float from = Mathf.Repeat(Mathf.Min(startAngle, endAngle), 360f);
        float to = Mathf.Repeat(Mathf.Max(startAngle, endAngle), 360f);
        angle = Mathf.Repeat(angle, 360f);

        if (from <= to) return angle >= from && angle <= to;
        return angle >= from || angle <= to;
    }

    private void ApplyVisual()
    {
        Color target = baseColor;

        if (pressed) target = Color.Lerp(target, Color.black, 0.16f);
        else if (hovered) target = Color.Lerp(target, Color.white, 0.18f);

        color = target;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovered = true;
        ApplyVisual();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovered = false;
        pressed = false;
        ApplyVisual();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        pressed = true;
        ApplyVisual();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        pressed = false;
        ApplyVisual();
    }

    protected override void OnDisable()
    {
        hovered = false;
        pressed = false;
        base.OnDisable();
    }
}
