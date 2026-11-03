using UnityEngine;

/// <summary>
/// След оружия: тонкая лента, которая остаётся за кончиком клинка во время удара.
/// Цвет и толщина зависят от типа урона. Создаётся процедурно.
/// </summary>
public class WeaponTrailEffect : MonoBehaviour
{
    private static Material sharedMaterial;

    private TrailRenderer trail;
    private float baseWidth;

    public static WeaponTrailEffect Attach(MeleeWeapon weapon, DamageType type)
    {
        if (weapon == null) return null;

        Transform old = weapon.transform.Find("WeaponTrail");
        if (old != null) Destroy(old.gameObject);

        Transform model = weapon.transform.parent;
        if (model == null || model == weapon.transform.root) return null;

        Vector3 localTip = FindTip(model, weapon.transform);
        GameObject go = new GameObject("WeaponTrail");
        go.transform.SetParent(weapon.transform, false);
        go.transform.localPosition = localTip;
        go.transform.localRotation = Quaternion.identity;

        WeaponTrailEffect effect = go.AddComponent<WeaponTrailEffect>();
        effect.Build(type);
        return effect;
    }

    private static Vector3 FindTip(Transform model, Transform grip)
    {
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        Vector3 bestLocal = new Vector3(0f, 1f, 0f);
        float bestDistance = -1f;
        Vector3 gripWorld = grip.position;

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue;

            Bounds bounds = renderer.bounds;
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = center + new Vector3(
                    (i & 1) == 0 ? -extents.x : extents.x,
                    (i & 2) == 0 ? -extents.y : extents.y,
                    (i & 4) == 0 ? -extents.z : extents.z);

                float distance = (corner - gripWorld).sqrMagnitude;
                if (distance > bestDistance)
                {
                    bestDistance = distance;
                    bestLocal = model.InverseTransformPoint(corner);
                }
            }
        }

        return model.InverseTransformPoint(model.TransformPoint(bestLocal));
    }

    private void Build(DamageType type)
    {
        trail = gameObject.AddComponent<TrailRenderer>();
        trail.emitting = false;
        trail.autodestruct = false;
        trail.time = type == DamageType.Blunt ? 0.24f : 0.18f;
        trail.minVertexDistance = 0.025f;
        trail.textureMode = LineTextureMode.Stretch;
        trail.alignment = LineAlignment.View;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.numCapVertices = 2;
        trail.numCornerVertices = 2;

        Color color = DamageTypeInfo.Color(type);
        baseWidth = type == DamageType.Blunt ? 0.24f : (type == DamageType.Piercing ? 0.07f : 0.14f);
        trail.startWidth = baseWidth;
        trail.endWidth = 0f;

        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(Color.Lerp(color, Color.white, 0.45f), 0f),
                new GradientColorKey(color, 0.45f),
                new GradientColorKey(color, 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.85f, 0.12f),
                new GradientAlphaKey(0.35f, 0.7f),
                new GradientAlphaKey(0f, 1f)
            });
        trail.colorGradient = gradient;

        if (sharedMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            sharedMaterial = new Material(shader);
            sharedMaterial.name = "WeaponTrailMaterial";
        }

        trail.sharedMaterial = sharedMaterial;
    }

    public void SetActive(bool active)
    {
        if (trail == null) return;

        trail.emitting = active;
        if (active) trail.Clear();
    }

    public void SetWidthMultiplier(float multiplier)
    {
        if (trail == null) return;
        trail.startWidth = baseWidth * Mathf.Max(0.1f, multiplier);
    }
}
