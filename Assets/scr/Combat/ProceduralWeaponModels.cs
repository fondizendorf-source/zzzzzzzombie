using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Процедурные модели оружия и визуальных эффектов. Всё строится из примитивов,
/// поэтому для лука, колчана, стрел и баффов не нужны отдельные префабы.
/// </summary>
public static class ProceduralWeaponModels
{
    private static Material woodMaterial;
    private static Material darkWoodMaterial;
    private static Material metalMaterial;
    private static Material stringMaterial;
    private static Material arrowShaftMaterial;
    private static Material fletchingMaterial;
    private static Material trailMaterial;
    private static Material bronzeMaterial;
    private static Material ironMaterial;
    private static Material steelMaterial;
    private static Material goldMaterial;
    private static readonly Dictionary<Color, Material> emissiveMaterials = new Dictionary<Color, Material>();

    // ==========================================================
    // Лук и колчан
    // ==========================================================

    public static GameObject CreateBow(int tier = 1)
    {
        tier = Mathf.Clamp(tier, 1, 5);
        Material trim = GetMaterialForTier(tier);

        GameObject root = new GameObject("BowModel");

        AddPrimitive(root.transform, PrimitiveType.Cylinder, "Grip",
            new Vector3(0f, 0f, 0f), new Vector3(0.085f, 0.16f, 0.075f),
            Quaternion.identity, GetDarkWoodMaterial());

        // Плечи из двух сегментов: внутренний почти прямой, внешний
        // загибается вперёд, чтобы силуэт читался как изогнутый лук.
        AddPrimitive(root.transform, PrimitiveType.Cylinder, "UpperInnerLimb",
            new Vector3(0f, 0.26f, 0.025f), new Vector3(0.06f, 0.20f, 0.04f),
            Quaternion.Euler(6f, 0f, 0f), GetWoodMaterial());

        AddPrimitive(root.transform, PrimitiveType.Cylinder, "UpperOuterLimb",
            new Vector3(0f, 0.58f, 0.08f), new Vector3(0.05f, 0.17f, 0.035f),
            Quaternion.Euler(18f, 0f, 0f), GetWoodMaterial());

        AddPrimitive(root.transform, PrimitiveType.Sphere, "UpperTip",
            new Vector3(0f, 0.75f, 0.14f), Vector3.one * 0.06f,
            Quaternion.identity, trim);

        AddPrimitive(root.transform, PrimitiveType.Cylinder, "LowerInnerLimb",
            new Vector3(0f, -0.26f, 0.025f), new Vector3(0.06f, 0.20f, 0.04f),
            Quaternion.Euler(-6f, 0f, 0f), GetWoodMaterial());

        AddPrimitive(root.transform, PrimitiveType.Cylinder, "LowerOuterLimb",
            new Vector3(0f, -0.58f, 0.08f), new Vector3(0.05f, 0.17f, 0.035f),
            Quaternion.Euler(-18f, 0f, 0f), GetWoodMaterial());

        AddPrimitive(root.transform, PrimitiveType.Sphere, "LowerTip",
            new Vector3(0f, -0.75f, 0.14f), Vector3.one * 0.06f,
            Quaternion.identity, trim);

        AddPrimitive(root.transform, PrimitiveType.Cube, "ArrowRest",
            new Vector3(0.07f, 0.10f, 0.10f), new Vector3(0.10f, 0.02f, 0.10f),
            Quaternion.identity, trim);

        // Чем выше тир, тем богаче отделка: обмотки рукояти (со 2-го тира),
        // металлические кольца на плечах и навершия (с 3-го тира).
        if (tier >= 2)
        {
            AddPrimitive(root.transform, PrimitiveType.Cylinder, "GripWrapUpper",
                new Vector3(0f, 0.07f, 0f), new Vector3(0.095f, 0.025f, 0.085f),
                Quaternion.identity, trim);
            AddPrimitive(root.transform, PrimitiveType.Cylinder, "GripWrapLower",
                new Vector3(0f, -0.07f, 0f), new Vector3(0.095f, 0.025f, 0.085f),
                Quaternion.identity, trim);
            AddPrimitive(root.transform, PrimitiveType.Cylinder, "UpperLimbBand",
                new Vector3(0f, 0.445f, 0.048f), new Vector3(0.068f, 0.022f, 0.05f),
                Quaternion.Euler(12f, 0f, 0f), trim);
            AddPrimitive(root.transform, PrimitiveType.Cylinder, "LowerLimbBand",
                new Vector3(0f, -0.445f, 0.048f), new Vector3(0.068f, 0.022f, 0.05f),
                Quaternion.Euler(-12f, 0f, 0f), trim);
        }

        if (tier >= 3)
        {
            AddPrimitive(root.transform, PrimitiveType.Sphere, "GripPommelTop",
                new Vector3(0f, 0.18f, 0f), Vector3.one * 0.08f,
                Quaternion.identity, trim);
            AddPrimitive(root.transform, PrimitiveType.Sphere, "GripPommelBottom",
                new Vector3(0f, -0.18f, 0f), Vector3.one * 0.08f,
                Quaternion.identity, trim);
            AddPrimitive(root.transform, PrimitiveType.Sphere, "UpperTipCollar",
                new Vector3(0f, 0.67f, 0.12f), Vector3.one * 0.065f,
                Quaternion.identity, trim);
            AddPrimitive(root.transform, PrimitiveType.Sphere, "LowerTipCollar",
                new Vector3(0f, -0.67f, 0.12f), Vector3.one * 0.065f,
                Quaternion.identity, trim);
        }

        // Тетива: три точки, средняя оттянута назад к стрелку.
        GameObject stringObject = new GameObject("BowString");
        stringObject.transform.SetParent(root.transform, false);

        LineRenderer line = stringObject.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = 3;
        line.SetPosition(0, new Vector3(0f, 0.74f, 0.12f));
        line.SetPosition(1, new Vector3(0f, 0f, -0.025f));
        line.SetPosition(2, new Vector3(0f, -0.74f, 0.12f));
        line.startWidth = 0.010f + 0.002f * tier;
        line.endWidth = 0.010f + 0.002f * tier;
        line.numCapVertices = 2;
        line.sharedMaterial = GetStringMaterial();
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;

        GameObject muzzle = new GameObject("Muzzle");
        muzzle.transform.SetParent(root.transform, false);
        muzzle.transform.localPosition = new Vector3(0.07f, 0.10f, 0.18f);

        // Стрела на тетиве: корень стоит в точке прицела, древко смотрит вперёд.
        GameObject nocked = new GameObject("NockedArrow");
        nocked.transform.SetParent(root.transform, false);
        nocked.transform.localPosition = new Vector3(0f, 0f, -0.025f);

        AddPrimitive(nocked.transform, PrimitiveType.Cylinder, "NockedShaft",
            new Vector3(0f, 0f, 0.42f), new Vector3(0.012f, 0.41f, 0.012f),
            Quaternion.Euler(90f, 0f, 0f), GetArrowShaftMaterial());

        AddPrimitive(nocked.transform, PrimitiveType.Sphere, "NockedTip",
            new Vector3(0f, 0f, 0.86f), new Vector3(0.045f, 0.045f, 0.10f),
            Quaternion.identity, GetMetalMaterial());

        Material fletching = GetFletchingMaterial();
        for (int i = 0; i < 3; i++)
        {
            AddPrimitive(nocked.transform, PrimitiveType.Cube, "NockedFletching",
                new Vector3(0f, 0f, 0.14f), new Vector3(0.08f, 0.005f, 0.13f),
                Quaternion.Euler(0f, 0f, i * 120f), fletching);
        }

        nocked.SetActive(false);

        return root;
    }

    public static GameObject CreateQuiver()
    {
        GameObject root = new GameObject("QuiverModel");

        AddPrimitive(root.transform, PrimitiveType.Cylinder, "QuiverBody",
            Vector3.zero, new Vector3(0.14f, 0.30f, 0.14f),
            Quaternion.Euler(18f, 0f, 0f), GetDarkWoodMaterial());

        AddPrimitive(root.transform, PrimitiveType.Cylinder, "QuiverRim",
            new Vector3(0f, 0.30f, 0.095f), new Vector3(0.16f, 0.025f, 0.16f),
            Quaternion.Euler(18f, 0f, 0f), GetMetalMaterial());

        AddPrimitive(root.transform, PrimitiveType.Cube, "QuiverStrap",
            new Vector3(0f, 0.08f, -0.13f), new Vector3(0.30f, 0.045f, 0.035f),
            Quaternion.Euler(18f, 0f, 0f), GetMetalMaterial());

        for (int i = 0; i < 3; i++)
        {
            float x = (i - 1) * 0.055f;
            float z = 0.09f + (i % 2) * 0.035f;

            AddPrimitive(root.transform, PrimitiveType.Cylinder, "QuiverArrowShaft",
                new Vector3(x, 0.43f, z), new Vector3(0.014f, 0.25f, 0.014f),
                Quaternion.Euler(18f, 0f, 0f), GetArrowShaftMaterial());

            AddPrimitive(root.transform, PrimitiveType.Cube, "QuiverArrowFletching",
                new Vector3(x, 0.67f, z + 0.08f), new Vector3(0.075f, 0.11f, 0.008f),
                Quaternion.Euler(18f, 0f, 0f), GetFletchingMaterial());
        }

        return root;
    }

    // ==========================================================
    // Стрелы и второе оружие
    // ==========================================================

    public static GameObject CreateArrowVisual(bool fire, bool frost)
    {
        GameObject root = new GameObject("ArrowVisual");

        Color accent = fire
            ? new Color(1f, 0.42f, 0.06f)
            : (frost ? new Color(0.42f, 0.84f, 1f) : new Color(0.95f, 0.9f, 0.72f));

        Material accentMaterial = GetEmissiveMaterial(accent);

        AddPrimitive(root.transform, PrimitiveType.Cylinder, "Shaft",
            Vector3.zero, new Vector3(0.018f, 0.34f, 0.018f),
            Quaternion.Euler(90f, 0f, 0f), GetArrowShaftMaterial());

        AddPrimitive(root.transform, PrimitiveType.Sphere, "Tip",
            new Vector3(0f, 0f, 0.36f), new Vector3(0.05f, 0.05f, 0.10f),
            Quaternion.identity, GetMetalMaterial());

        for (int i = 0; i < 3; i++)
        {
            AddPrimitive(root.transform, PrimitiveType.Cube, "Fletching",
                new Vector3(0f, 0f, -0.28f), new Vector3(0.13f, 0.006f, 0.15f),
                Quaternion.Euler(0f, 0f, i * 120f), accentMaterial);
        }

        TrailRenderer trail = root.AddComponent<TrailRenderer>();
        trail.time = 0.26f;
        trail.minVertexDistance = 0.04f;
        trail.startWidth = 0.06f;
        trail.endWidth = 0f;
        trail.sharedMaterial = GetTrailMaterial();
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.numCapVertices = 2;

        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(Color.Lerp(accent, Color.white, 0.55f), 0f),
                new GradientColorKey(accent, 0.45f),
                new GradientColorKey(accent, 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.8f, 0.12f),
                new GradientAlphaKey(0.3f, 0.7f),
                new GradientAlphaKey(0f, 1f)
            });
        trail.colorGradient = gradient;

        return root;
    }

    public static GameObject CreateDualWieldBlade()
    {
        GameObject root = new GameObject("DualWieldBlade");
        Material glow = GetEmissiveMaterial(new Color(0.32f, 0.9f, 1f));

        AddPrimitive(root.transform, PrimitiveType.Cylinder, "Grip",
            new Vector3(0f, -0.04f, 0f), new Vector3(0.045f, 0.11f, 0.045f),
            Quaternion.identity, GetDarkWoodMaterial());

        AddPrimitive(root.transform, PrimitiveType.Cube, "Guard",
            new Vector3(0f, 0.09f, 0f), new Vector3(0.26f, 0.035f, 0.05f),
            Quaternion.identity, GetMetalMaterial());

        AddPrimitive(root.transform, PrimitiveType.Cube, "Blade",
            new Vector3(0f, 0.47f, 0f), new Vector3(0.07f, 0.76f, 0.025f),
            Quaternion.identity, glow);

        return root;
    }

    // ==========================================================
    // Аура баффа
    // ==========================================================


    // ==========================================================
    // \u043c\u0430\u0442\u0435\u0440\u0438\u0430\u043b\u044b \u043f\u043e \u0442\u0438\u0440\u0430\u043c
    // ==========================================================

    public static Material GetMaterialForTier(int tier)
    {
        switch (Mathf.Clamp(tier, 1, 5))
        {
            case 1: return GetWoodMaterial();
            case 2: return GetBronzeMaterial();
            case 3: return GetIronMaterial();
            case 4: return GetSteelMaterial();
            default: return GetGoldMaterial();
        }
    }

    public static Color GetTierMetalColor(int tier)
    {
        switch (Mathf.Clamp(tier, 1, 5))
        {
            case 1: return new Color(0.55f, 0.42f, 0.30f);
            case 2: return new Color(0.78f, 0.5f, 0.22f);
            case 3: return new Color(0.6f, 0.62f, 0.66f);
            case 4: return new Color(0.75f, 0.78f, 0.85f);
            default: return new Color(0.95f, 0.8f, 0.3f);
        }
    }

    private static Material GetBronzeMaterial()
    {
        if (bronzeMaterial == null) bronzeMaterial = CreateLitMaterial("ProceduralBronze", new Color(0.78f, 0.5f, 0.22f), 0.5f, 0.4f);
        return bronzeMaterial;
    }
    private static Material GetIronMaterial()
    {
        if (ironMaterial == null) ironMaterial = CreateLitMaterial("ProceduralIron", new Color(0.6f, 0.62f, 0.66f), 0.6f, 0.7f);
        return ironMaterial;
    }
    private static Material GetSteelMaterial()
    {
        if (steelMaterial == null) steelMaterial = CreateLitMaterial("ProceduralSteel", new Color(0.75f, 0.78f, 0.85f), 0.7f, 0.8f);
        return steelMaterial;
    }
    private static Material GetGoldMaterial()
    {
        if (goldMaterial == null) goldMaterial = CreateLitMaterial("ProceduralGold", new Color(0.95f, 0.8f, 0.3f), 0.5f, 0.9f);
        return goldMaterial;
    }

    public static GameObject CreateAura(Color color)
    {
        GameObject root = new GameObject("BuffAura");
        Material glow = GetEmissiveMaterial(color);

        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.PI * 0.25f;
            float radius = 0.82f;
            float height = 0.55f + (i % 2) * 0.35f;

            AddPrimitive(root.transform, PrimitiveType.Sphere, "AuraOrb",
                new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius),
                Vector3.one * 0.12f, Quaternion.identity, glow);
        }

        GameObject lightObject = new GameObject("AuraLight");
        lightObject.transform.SetParent(root.transform, false);
        lightObject.transform.localPosition = new Vector3(0f, 1f, 0f);

        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = 4f;
        light.intensity = 1.8f;
        light.shadows = LightShadows.None;

        root.AddComponent<BuffAuraVisual>();
        return root;
    }

    // ==========================================================
    // Материалы
    // ==========================================================

    private static Material GetWoodMaterial()
    {
        if (woodMaterial == null)
        {
            woodMaterial = CreateLitMaterial("ProceduralWood", new Color(0.42f, 0.25f, 0.12f), 0.25f);
        }
        return woodMaterial;
    }

    private static Material GetDarkWoodMaterial()
    {
        if (darkWoodMaterial == null)
        {
            darkWoodMaterial = CreateLitMaterial("ProceduralDarkWood", new Color(0.18f, 0.11f, 0.06f), 0.2f);
        }
        return darkWoodMaterial;
    }

    private static Material GetMetalMaterial()
    {
        if (metalMaterial == null)
        {
            metalMaterial = CreateLitMaterial("ProceduralMetal", new Color(0.58f, 0.6f, 0.64f), 0.65f, 0.75f);
        }
        return metalMaterial;
    }

    private static Material GetArrowShaftMaterial()
    {
        if (arrowShaftMaterial == null)
        {
            arrowShaftMaterial = CreateLitMaterial("ProceduralArrowShaft", new Color(0.55f, 0.38f, 0.2f), 0.3f);
        }
        return arrowShaftMaterial;
    }

    private static Material GetFletchingMaterial()
    {
        if (fletchingMaterial == null)
        {
            fletchingMaterial = CreateLitMaterial("ProceduralFletching",
                new Color(0.62f, 0.12f, 0.09f), 0.2f);
        }
        return fletchingMaterial;
    }

    private static Material GetStringMaterial()
    {
        if (stringMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            stringMaterial = new Material(shader);
            stringMaterial.name = "ProceduralBowString";

            Color color = new Color(0.92f, 0.88f, 0.76f);
            if (stringMaterial.HasProperty("_BaseColor")) stringMaterial.SetColor("_BaseColor", color);
            else stringMaterial.color = color;
        }
        return stringMaterial;
    }

    private static Material GetTrailMaterial()
    {
        if (trailMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

            trailMaterial = new Material(shader);
            trailMaterial.name = "ProceduralArrowTrail";
        }
        return trailMaterial;
    }

    public static Material GetEmissiveMaterial(Color color)
    {
        if (emissiveMaterials.TryGetValue(color, out Material cached) && cached != null)
        {
            return cached;
        }

        Material material = CreateLitMaterial("ProceduralEmissive", color, 0.4f);
        if (material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 2.2f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        emissiveMaterials[color] = material;
        return material;
    }

    private static Material CreateLitMaterial(string name, Color color, float smoothness = 0.3f,
        float metallic = 0f)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

        Material material = new Material(shader);
        material.name = name;

        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else material.color = color;

        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);

        return material;
    }

    // ==========================================================
    // Примитивы
    // ==========================================================


    public static GameObject CreateStick(int tier)
    {
        float s = 1f + 0.07f * (tier - 1);
        GameObject root = new GameObject("StickModel");
        AddPrimitive(root.transform, PrimitiveType.Cylinder, "Shaft",
            new Vector3(0f, 0.35f * s, 0f), new Vector3(0.06f * s, 0.45f * s, 0.06f * s),
            Quaternion.identity, GetWoodMaterial());
        AddPrimitive(root.transform, PrimitiveType.Sphere, "Tip",
            new Vector3(0f, 0.82f * s, 0f), Vector3.one * (0.07f * s),
            Quaternion.identity, GetMaterialForTier(tier));
        return root;
    }

    public static GameObject CreateClub(int tier)
    {
        float s = 1f + 0.07f * (tier - 1);
        Material head = GetMaterialForTier(tier);
        GameObject root = new GameObject("ClubModel");
        AddPrimitive(root.transform, PrimitiveType.Cylinder, "Handle",
            new Vector3(0f, 0.20f * s, 0f), new Vector3(0.07f * s, 0.28f * s, 0.07f * s),
            Quaternion.identity, GetDarkWoodMaterial());
        AddPrimitive(root.transform, PrimitiveType.Cylinder, "Head",
            new Vector3(0f, 0.62f * s, 0f), new Vector3(0.16f * s, 0.30f * s, 0.16f * s),
            Quaternion.identity, head);
        AddPrimitive(root.transform, PrimitiveType.Sphere, "Cap",
            new Vector3(0f, 0.95f * s, 0f), new Vector3(0.18f * s, 0.18f * s, 0.18f * s),
            Quaternion.identity, head);
        return root;
    }

    public static GameObject CreateSharpStick(int tier)
    {
        float s = 1f + 0.07f * (tier - 1);
        GameObject root = new GameObject("SharpStickModel");
        AddPrimitive(root.transform, PrimitiveType.Cylinder, "Shaft",
            new Vector3(0f, 0.45f * s, 0f), new Vector3(0.05f * s, 0.55f * s, 0.05f * s),
            Quaternion.identity, GetWoodMaterial());
        AddPrimitive(root.transform, PrimitiveType.Cube, "Point",
            new Vector3(0f, 1.05f * s, 0f), new Vector3(0.03f * s, 0.25f * s, 0.03f * s),
            Quaternion.Euler(0f, 0f, 45f), GetMaterialForTier(tier));
        return root;
    }

    public static GameObject CreateSimpleKnife(int tier)
    {
        float s = 1f + 0.07f * (tier - 1);
        Material blade = GetMaterialForTier(tier);
        GameObject root = new GameObject("KnifeModel");
        AddPrimitive(root.transform, PrimitiveType.Cylinder, "Handle",
            new Vector3(0f, 0.08f * s, 0f), new Vector3(0.05f * s, 0.12f * s, 0.05f * s),
            Quaternion.identity, GetDarkWoodMaterial());
        AddPrimitive(root.transform, PrimitiveType.Cube, "Guard",
            new Vector3(0f, 0.20f * s, 0f), new Vector3(0.12f * s, 0.02f * s, 0.06f * s),
            Quaternion.identity, blade);
        AddPrimitive(root.transform, PrimitiveType.Cube, "Blade",
            new Vector3(0f, 0.42f * s, 0f), new Vector3(0.05f * s, 0.35f * s, 0.015f * s),
            Quaternion.identity, blade);
        return root;
    }
    private static GameObject AddPrimitive(Transform parent, PrimitiveType type, string name,
        Vector3 localPosition, Vector3 localScale, Quaternion localRotation, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = localRotation;
        go.transform.localScale = localScale;

        Collider collider = go.GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
            Object.Destroy(collider);
        }

        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        return go;
    }
}
