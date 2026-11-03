using UnityEngine;

/// <summary>Короткоживущая частица попадания: летит, тормозит, уменьшается и растворяется.</summary>
public class HitParticleFx : MonoBehaviour
{
    private SpriteRenderer renderer;
    private Vector3 velocity;
    private float gravity;
    private float drag;
    private float lifetime;
    private float elapsed;
    private Color baseColor;

    public void Init(Vector3 initialVelocity, float gravityForce, float dragForce, float duration)
    {
        velocity = initialVelocity;
        gravity = gravityForce;
        drag = Mathf.Clamp01(dragForce);
        lifetime = Mathf.Max(0.05f, duration);
        elapsed = 0f;

        renderer = GetComponent<SpriteRenderer>();
        if (renderer != null) baseColor = renderer.color;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        elapsed += dt;

        velocity += Vector3.down * (gravity * dt);
        velocity *= Mathf.Clamp01(1f - drag * dt * 8f);
        transform.position += velocity * dt;

        float normalized = Mathf.Clamp01(elapsed / lifetime);
        transform.localScale *= Mathf.Clamp01(1f - dt * (1.5f + normalized * 3f));

        if (renderer != null)
        {
            Color color = baseColor;
            color.a = (1f - normalized) * 0.95f;
            renderer.color = color;
        }

        if (elapsed >= lifetime) Destroy(gameObject);
    }
}
