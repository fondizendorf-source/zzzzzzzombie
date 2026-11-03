using UnityEngine;

/// <summary>
/// Визуальный отклик боя: всплывающие цифры урона и брызги/искры при попадании.
/// Всё создаётся процедурно, без внешних ассетов, и работает в URP.
/// </summary>
public static class CombatFeedback
{
    private static Font damageFont;
    private static Sprite particleSprite;
    private static Material particleMaterial;
    private static int activeNumbers;

    public static void Hit(Vector3 point, Vector3 direction, DamageType type, float amount, bool isDot)
    {
        if (amount < 0.05f) return;

        ShowNumber(point, type, amount, isDot);
        SpawnParticles(point, direction, type, isDot);
    }

    private static void ShowNumber(Vector3 point, DamageType type, float amount, bool isDot)
    {
        if (activeNumbers >= 56) return;

        EnsureFont();
        if (damageFont == null) return;

        GameObject go = new GameObject("DamageNumber");
        go.transform.position = point + Random.insideUnitSphere * 0.18f + Vector3.up * 0.08f;

        TextMesh text = go.AddComponent<TextMesh>();
        text.font = damageFont;
        text.fontSize = 64;
        text.characterSize = isDot ? 0.032f : 0.052f;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.color = isDot ? new Color(0.95f, 0.55f, 0.48f) : DamageTypeInfo.Color(type);
        text.text = Mathf.Max(1, Mathf.RoundToInt(amount)).ToString();

        MeshRenderer renderer = go.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = damageFont.material;
            renderer.sortingOrder = 30;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        DamageNumberFx fx = go.AddComponent<DamageNumberFx>();
        fx.Init(isDot ? 0.75f : 0.9f, isDot ? 0.55f : 1.15f);
        activeNumbers++;
    }

    private static void SpawnParticles(Vector3 point, Vector3 direction, DamageType type, bool isDot)
    {
        EnsureParticles();
        if (particleSprite == null || particleMaterial == null) return;

        Color color = DamageTypeInfo.Color(type);
        int count = isDot ? 2 : (type == DamageType.Blunt ? 7 : 5);
        Vector3 baseDirection = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.up;

        // Короткая белая вспышка в точке удара.
        if (!isDot)
        {
            SpawnParticle(point, Vector3.zero, Color.Lerp(color, Color.white, 0.65f),
                Random.Range(0.10f, 0.14f), 0.10f, 2.4f, 0.05f);
        }

        for (int i = 0; i < count; i++)
        {
            Vector3 velocity = (baseDirection * Random.Range(0.5f, 1.5f) +
                                Random.insideUnitSphere * (type == DamageType.Blunt ? 1.6f : 1.1f) +
                                Vector3.up * Random.Range(0.35f, 1.2f)).normalized *
                               Random.Range(1.8f, 4.6f);

            float size = type == DamageType.Blunt
                ? Random.Range(0.09f, 0.19f)
                : Random.Range(0.05f, 0.11f);

            float lifetime = Random.Range(0.22f, 0.40f);
            SpawnParticle(point, velocity, color * Random.Range(0.8f, 1.15f), lifetime, size,
                type == DamageType.Blunt ? 1.4f : 5.5f, 0.04f);
        }
    }

    private static void SpawnParticle(Vector3 position, Vector3 velocity, Color color, float lifetime,
        float size, float gravity, float drag)
    {
        GameObject go = new GameObject("HitParticle");
        go.transform.position = position;
        go.transform.localScale = Vector3.one * size;

        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = particleSprite;
        renderer.sharedMaterial = particleMaterial;
        renderer.color = new Color(color.r, color.g, color.b, 0.95f);
        renderer.sortingOrder = 25;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        HitParticleFx fx = go.AddComponent<HitParticleFx>();
        fx.Init(velocity, gravity, drag, lifetime);
    }

    private static void EnsureFont()
    {
        if (damageFont != null) return;

        try { damageFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (damageFont == null)
        {
            try { damageFont = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        }
        if (damageFont == null)
        {
            Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
            if (fonts != null && fonts.Length > 0) damageFont = fonts[0];
        }
    }

    private static void EnsureParticles()
    {
        if (particleSprite != null && particleMaterial != null) return;

        const int size = 32;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "CombatParticle";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(1f - distance);
                alpha = alpha * alpha * (3f - 2f * alpha);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);

        particleSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
        particleSprite.name = "CombatParticleSprite";

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        particleMaterial = new Material(shader);
        particleMaterial.name = "CombatParticleMaterial";
    }

    public static void NotifyNumberDestroyed()
    {
        activeNumbers = Mathf.Max(0, activeNumbers - 1);
    }
}
