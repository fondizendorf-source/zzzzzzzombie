using UnityEngine;

/// <summary>
/// Визуальные и специальные отличия архетипа: цвет, щит, броня, кислотный
/// мешок или бомба. Всё строится из процедурных low-poly примитивов, поэтому
/// новые враги не требуют отдельных моделей и работают с текущим зомби.
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class ZombieVariant : MonoBehaviour
{
    [SerializeField] private ZombieArchetype type = ZombieArchetype.Walker;
    [SerializeField] private Renderer[] tintRenderers;

    private static Material metalMaterial;
    private static Material darkMetalMaterial;
    private static Material acidMaterial;
    private static Material bombMaterial;
    private static Material warningMaterial;

    public ZombieArchetype Type => type;

    private void Awake()
    {
        if (tintRenderers == null || tintRenderers.Length == 0)
        {
            tintRenderers = GetComponentsInChildren<Renderer>(true);
        }
    }

    /// <summary>Применяет архетип после EnemyHealth.Configure.</summary>
    public void Apply(ZombieArchetypeConfig config)
    {
        if (config == null) return;

        type = config.type;
        gameObject.name = "Zombie_" + ZombieArchetypeInfo.Name(type);

        if (tintRenderers == null || tintRenderers.Length == 0)
        {
            tintRenderers = GetComponentsInChildren<Renderer>(true);
        }

        Tint(config.tint);

        EnemyHealth health = GetComponent<EnemyHealth>();
        if (health != null)
        {
            health.SetDamageResistance(config.damageResistance);
            health.SetGoldMultiplier(config.goldMultiplier);
        }

        switch (type)
        {
            case ZombieArchetype.Shieldbearer:
                BuildShield(config);
                break;
            case ZombieArchetype.Armored:
                BuildArmor(config, false);
                break;
            case ZombieArchetype.Brute:
                BuildArmor(config, true);
                break;
            case ZombieArchetype.Spitter:
                BuildAcidSac(config);
                break;
            case ZombieArchetype.Bomber:
                BuildBombTank(config);
                break;
        }
    }

    private void Tint(Color color)
    {
        if (color.a <= 0.01f) return;

        foreach (Renderer renderer in tintRenderers)
        {
            if (renderer == null) continue;

            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
        }
    }

    private void BuildShield(ZombieArchetypeConfig config)
    {
        // Щит крепится к левому предплечью и висит перед корпусом.
        GameObject shield = CreateAttachedPart("ZombieShield", PrimitiveType.Cylinder,
            "forearm.L", new Vector3(-0.64f, 0.55f, 0.3f), new Vector3(0.9f, 0.065f, 0.9f),
            Quaternion.Euler(90f, 10f, 0f), GetMetalMaterial());

        ZombieShield guard = gameObject.AddComponent<ZombieShield>();
        guard.Init(shield, Mathf.Lerp(90f, 170f, Mathf.Clamp01(config.healthMultiplier / 2.5f)));

        // Обод щита, чтобы он читался как щит, а не как диск.
        // Делаем его ребёнком щита: при разрушении щита обод исчезает вместе с ним.
        GameObject rim = CreateAttachedPart("ZombieShieldRim", PrimitiveType.Cube,
            "forearm.L", new Vector3(-0.64f, 0.55f, 0.38f), new Vector3(0.18f, 0.92f, 0.07f),
            Quaternion.identity, GetDarkMetalMaterial());

        if (rim != null && shield != null)
        {
            rim.transform.SetParent(shield.transform, true);
        }
    }

    private void BuildArmor(ZombieArchetypeConfig config, bool heavy)
    {
        float bulk = heavy ? 1.25f : 1f;

        CreateAttachedPart("ZombieArmorChest", PrimitiveType.Cube,
            "spine.003", new Vector3(0f, 0.52f, 0.2f), new Vector3(0.64f, 0.58f, 0.3f) * bulk,
            Quaternion.identity, GetMetalMaterial());

        CreateAttachedPart("ZombieArmorShoulderL", PrimitiveType.Cube,
            "shoulder.L", new Vector3(-0.43f * bulk, 0.68f, 0.02f),
            new Vector3(0.28f, 0.2f, 0.42f) * bulk,
            Quaternion.Euler(0f, 0f, -14f), GetDarkMetalMaterial());

        CreateAttachedPart("ZombieArmorShoulderR", PrimitiveType.Cube,
            "shoulder.R", new Vector3(0.43f * bulk, 0.68f, 0.02f),
            new Vector3(0.28f, 0.2f, 0.42f) * bulk,
            Quaternion.Euler(0f, 0f, 14f), GetDarkMetalMaterial());

        if (!heavy) return;

        CreateAttachedPart("ZombieArmorHelmet", PrimitiveType.Cube,
            "spine.006", new Vector3(0f, 0.92f, 0.03f), new Vector3(0.42f, 0.24f, 0.42f),
            Quaternion.identity, GetDarkMetalMaterial());

        CreateAttachedPart("ZombieArmorFistL", PrimitiveType.Cube,
            "hand.L", new Vector3(-0.74f, 0.54f, 0.02f), new Vector3(0.2f, 0.2f, 0.2f),
            Quaternion.identity, GetMetalMaterial());

        CreateAttachedPart("ZombieArmorFistR", PrimitiveType.Cube,
            "hand.R", new Vector3(0.74f, 0.54f, 0.02f), new Vector3(0.2f, 0.2f, 0.2f),
            Quaternion.identity, GetMetalMaterial());
    }

    private void BuildAcidSac(ZombieArchetypeConfig config)
    {
        GameObject sac = CreateAttachedPart("ZombieAcidSac", PrimitiveType.Sphere,
            "spine.003", new Vector3(0f, 0.5f, -0.28f), new Vector3(0.46f, 0.52f, 0.42f),
            Quaternion.identity, GetAcidMaterial());

        Renderer renderer = sac.GetComponent<Renderer>();
        if (renderer != null) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        ZombieSpitter spitter = gameObject.AddComponent<ZombieSpitter>();
        spitter.damage = Mathf.Max(5f, 7f * config.damageMultiplier);
        spitter.acidColor = new Color(0.45f, 1f, 0.25f);
    }

    private void BuildBombTank(ZombieArchetypeConfig config)
    {
        GameObject tank = CreateAttachedPart("ZombieBombTank", PrimitiveType.Cylinder,
            "spine.003", new Vector3(0f, 0.52f, -0.3f), new Vector3(0.36f, 0.36f, 0.36f),
            Quaternion.identity, GetBombMaterial());

        GameObject lightObject = new GameObject("ZombieBombLight");
        AttachToBone(lightObject.transform, "spine.003", new Vector3(0f, 1.0f, -0.28f));
        SetWorldScale(lightObject.transform, Vector3.one);

        Light warning = lightObject.AddComponent<Light>();
        warning.type = LightType.Point;
        warning.color = new Color(1f, 0.18f, 0.1f);
        warning.range = 2.4f;
        warning.intensity = 1.6f;
        warning.shadows = LightShadows.None;

        CreateAttachedPart("ZombieBombLamp", PrimitiveType.Sphere,
            "spine.003", new Vector3(0f, 0.92f, -0.28f), new Vector3(0.12f, 0.12f, 0.12f),
            Quaternion.identity, GetWarningMaterial());

        ZombieBomber bomber = gameObject.AddComponent<ZombieBomber>();
        bomber.Init(tank, warning);
        bomber.damage = Mathf.Max(12f, 16f * config.damageMultiplier);
    }

    /// <summary>
    /// Создаёт аксессуар и вешает его на кость. Позиция задаётся в
    /// пространстве корня зомби (как было раньше), поэтому модель и
    /// аксессуары автоматически совпадают при любом масштабе архетипа.
    /// </summary>
    private GameObject CreateAttachedPart(string name, PrimitiveType primitive, string boneName,
        Vector3 rootLocalPosition, Vector3 localScale, Quaternion rootLocalRotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = name;

        Collider collider = part.GetComponent<Collider>();
        if (collider != null) Destroy(collider);

        Renderer renderer = part.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        // Аксессуары не должны попадать в слой врагов: иначе они мешают
        // навмешу и проверкам попадания.
        part.layer = 0;

        AttachToBone(part.transform, boneName, rootLocalPosition, rootLocalRotation);

        // Кости импортированной модели имеют lossyScale = 100 (сантиметры),
        // поэтому локальный масштаб аксессуара делим на масштаб кости, чтобы
        // в мире он остался задуманного размера.
        SetWorldScale(part.transform, localScale);
        return part;
    }

    private static void SetWorldScale(Transform target, Vector3 worldScale)
    {
        Vector3 parentScale = target.parent != null ? target.parent.lossyScale : Vector3.one;

        target.localScale = new Vector3(
            worldScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            worldScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
            worldScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));

        // Если кость отражает масштаб по оси, компенсируем и знак.
        if (parentScale.x < 0f || parentScale.y < 0f || parentScale.z < 0f)
        {
            target.localScale = new Vector3(
                target.localScale.x * Mathf.Sign(parentScale.x),
                target.localScale.y * Mathf.Sign(parentScale.y),
                target.localScale.z * Mathf.Sign(parentScale.z));
        }
    }

    private void AttachToBone(Transform part, string boneName, Vector3 rootLocalPosition,
        Quaternion rootLocalRotation = default)
    {
        if (rootLocalRotation == default) rootLocalRotation = Quaternion.identity;

        Transform bone = FindBone(boneName);
        if (bone == null) bone = transform;

        part.SetParent(bone, false);
        part.position = transform.TransformPoint(rootLocalPosition);
        part.rotation = transform.rotation * rootLocalRotation;
    }

    private Transform FindBone(string boneName)
    {
        Transform[] transforms = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            if (transforms[i].name == boneName) return transforms[i];
        }

        return null;
    }

    private static Material GetMetalMaterial()
    {
        if (metalMaterial != null) return metalMaterial;
        metalMaterial = CreateMaterial("ZombieMetal", new Color(0.42f, 0.45f, 0.5f), 0.18f);
        return metalMaterial;
    }

    private static Material GetDarkMetalMaterial()
    {
        if (darkMetalMaterial != null) return darkMetalMaterial;
        darkMetalMaterial = CreateMaterial("ZombieDarkMetal", new Color(0.18f, 0.19f, 0.22f), 0.08f);
        return darkMetalMaterial;
    }

    private static Material GetAcidMaterial()
    {
        if (acidMaterial != null) return acidMaterial;
        acidMaterial = CreateMaterial("ZombieAcid", new Color(0.32f, 0.85f, 0.18f), 0.04f, 0.9f);
        return acidMaterial;
    }

    private static Material GetBombMaterial()
    {
        if (bombMaterial != null) return bombMaterial;
        bombMaterial = CreateMaterial("ZombieBomb", new Color(0.55f, 0.12f, 0.06f), 0.15f, 0.25f);
        return bombMaterial;
    }

    private static Material GetWarningMaterial()
    {
        if (warningMaterial != null) return warningMaterial;
        warningMaterial = CreateMaterial("ZombieWarning", new Color(1f, 0.15f, 0.05f), 0.1f, 2.5f);
        return warningMaterial;
    }

    private static Material CreateMaterial(string name, Color color, float metallic, float emission = 0f)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.name = name;

        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else material.color = color;

        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.35f);

        if (emission > 0f && material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
        }

        return material;
    }
}
