using UnityEngine;

/// <summary>Анимация всплывающей цифры урона: подъём, билборд к камере и затухание.</summary>
public class DamageNumberFx : MonoBehaviour
{
    private TextMesh text;
    private Color baseColor;
    private float lifetime = 0.9f;
    private float riseSpeed = 1.15f;
    private float elapsed;
    private Vector3 baseScale;

    public void Init(float duration, float rise)
    {
        lifetime = Mathf.Max(0.2f, duration);
        riseSpeed = rise;
        baseScale = transform.localScale;

        text = GetComponent<TextMesh>();
        if (text != null) baseColor = text.color;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        elapsed += dt;

        float normalized = Mathf.Clamp01(elapsed / lifetime);
        transform.position += Vector3.up * (riseSpeed * dt * (1f - normalized * 0.55f));

        if (text != null)
        {
            // Небольшой «поп» в начале и плавное уменьшение в конце.
            float punch = normalized < 0.18f
                ? Mathf.Lerp(1.35f, 1f, normalized / 0.18f)
                : Mathf.Lerp(1f, 0.55f, (normalized - 0.18f) / 0.82f);

            transform.localScale = baseScale * punch;

            Color color = baseColor;
            color.a = 1f - Mathf.Clamp01((normalized - 0.45f) / 0.55f);
            text.color = color;
        }

        Camera camera = Camera.main;
        if (camera != null)
        {
            transform.rotation = camera.transform.rotation;
        }

        if (normalized >= 1f) Destroy(gameObject);
    }

    private void OnDestroy()
    {
        CombatFeedback.NotifyNumberDestroyed();
    }
}
