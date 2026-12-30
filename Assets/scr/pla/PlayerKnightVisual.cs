using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Low-poly рыцарь для игрока: тёмный поддоспешник, стальные пластины,
/// шлем с гребнем, наплечники, поножи, плащ и щит на спине. Детали
/// собираются из примитивов и крепятся к костям, поэтому все текущие
/// анимации, комбо и оружие продолжают работать без изменений.
/// </summary>
public class PlayerKnightVisual : MonoBehaviour
{
    #if !LAN_PROTOTYPE
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    #endif
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachToPlayer();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        AttachToPlayer();
    }

    private static void AttachToPlayer()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;
        if (player.GetComponent<PlayerKnightVisual>() != null) return;

        player.AddComponent<PlayerKnightVisual>();
    }

    private static Material steelMaterial;
    private static Material darkSteelMaterial;
    private static Material goldMaterial;
    private static Material clothMaterial;
    private static Material leatherMaterial;

    private readonly List<GameObject> armorParts = new List<GameObject>();

    private Animator animator;
    private Transform head;
    private Transform neck;
    private Transform chest;
    private Transform hips;
    private Transform leftUpperArm;
    private Transform rightUpperArm;
    private Transform leftForearm;
    private Transform rightForearm;
    private Transform leftHand;
    private Transform rightHand;
    private Transform leftThigh;
    private Transform rightThigh;
    private Transform leftShin;
    private Transform rightShin;
    private Transform leftFoot;
    private Transform rightFoot;

    /// <summary>Сколько пластин собрано — используется автотестом.</summary>
    public int ArmorPieceCount => armorParts.Count;

    private System.Collections.IEnumerator Start()
    {
        // Ждём кадр, чтобы Animator успел встать в стартовую позу.
        yield return null;

        animator = GetComponentInChildren<Animator>();
        if (animator == null) yield break;

        ResolveBones();
        if (head == null || chest == null || hips == null) yield break;

        TintUnderSuit();
        BuildHelmet();
        BuildTorso();
        BuildArms();
        BuildLegs();
        BuildCapeAndShield();
    }

    private void ResolveBones()
    {
        head = GetBone(HumanBodyBones.Head, "B-head");
        neck = GetBone(HumanBodyBones.Neck, "B-neck");
        chest = GetBone(HumanBodyBones.Chest, "B-chest");
        hips = GetBone(HumanBodyBones.Hips, "B-hips");
        leftUpperArm = GetBone(HumanBodyBones.LeftUpperArm, "B-upperArm.L");
        rightUpperArm = GetBone(HumanBodyBones.RightUpperArm, "B-upperArm.R");
        leftForearm = GetBone(HumanBodyBones.LeftLowerArm, "B-forearm.L");
        rightForearm = GetBone(HumanBodyBones.RightLowerArm, "B-forearm.R");
        leftHand = GetBone(HumanBodyBones.LeftHand, "B-hand.L");
        rightHand = GetBone(HumanBodyBones.RightHand, "B-hand.R");
        leftThigh = GetBone(HumanBodyBones.LeftUpperLeg, "B-thigh.L");
        rightThigh = GetBone(HumanBodyBones.RightUpperLeg, "B-thigh.R");
        leftShin = GetBone(HumanBodyBones.LeftLowerLeg, "B-shin.L");
        rightShin = GetBone(HumanBodyBones.RightLowerLeg, "B-shin.R");
        leftFoot = GetBone(HumanBodyBones.LeftFoot, "B-foot.L");
        rightFoot = GetBone(HumanBodyBones.RightFoot, "B-foot.R");
    }

    private Transform GetBone(HumanBodyBones bone, string fallbackName)
    {
        if (animator != null && animator.isHuman)
        {
            Transform found = animator.GetBoneTransform(bone);
            if (found != null) return found;
        }

        Transform[] transforms = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            if (transforms[i].name == fallbackName) return transforms[i];
        }

        return null;
    }

    // ==========================================================
    // Внешний вид
    // ==========================================================

    private void TintUnderSuit()
    {
        Color underSuit = new Color(0.07f, 0.08f, 0.11f);

        foreach (SkinnedMeshRenderer renderer in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer == null) continue;

            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", underSuit);
            block.SetColor("_Color", underSuit);
            block.SetFloat("_Metallic", 0.15f);
            block.SetFloat("_Smoothness", 0.3f);
            renderer.SetPropertyBlock(block);
        }
    }

    private void BuildHelmet()
    {
        // Купол шлема и тёмная смотровая щель.
        Attach("KnightHelmet", PrimitiveType.Cube, head,
            new Vector3(0f, 0.12f, 0.01f), Quaternion.identity,
            new Vector3(0.34f, 0.36f, 0.36f), GetSteelMaterial());

        Attach("KnightVisor", PrimitiveType.Cube, head,
            new Vector3(0f, 0.08f, 0.195f), Quaternion.identity,
            new Vector3(0.24f, 0.055f, 0.035f), GetDarkSteelMaterial());

        Attach("KnightCheekL", PrimitiveType.Cube, head,
            new Vector3(-0.18f, 0.07f, 0.02f), Quaternion.identity,
            new Vector3(0.035f, 0.22f, 0.28f), GetDarkSteelMaterial());

        Attach("KnightCheekR", PrimitiveType.Cube, head,
            new Vector3(0.18f, 0.07f, 0.02f), Quaternion.identity,
            new Vector3(0.035f, 0.22f, 0.28f), GetDarkSteelMaterial());

        // Золотой гребень вдоль купола.
        Attach("KnightCrest", PrimitiveType.Cube, head,
            new Vector3(0f, 0.35f, -0.02f), Quaternion.identity,
            new Vector3(0.055f, 0.15f, 0.3f), GetGoldMaterial());

        Attach("KnightGorget", PrimitiveType.Cube, neck,
            new Vector3(0f, 0.03f, 0f), Quaternion.identity,
            new Vector3(0.3f, 0.1f, 0.3f), GetDarkSteelMaterial());
    }

    private void BuildTorso()
    {
        // Кираса, нагрудная пластина и синий табард с золотым гербом.
        Attach("KnightCuirass", PrimitiveType.Cube, chest,
            new Vector3(0f, 0.06f, 0f), Quaternion.identity,
            new Vector3(0.48f, 0.5f, 0.31f), GetDarkSteelMaterial());

        Attach("KnightBreastplate", PrimitiveType.Cube, chest,
            new Vector3(0f, 0.1f, 0.16f), Quaternion.identity,
            new Vector3(0.35f, 0.34f, 0.07f), GetSteelMaterial());

        Attach("KnightTabard", PrimitiveType.Cube, chest,
            new Vector3(0f, -0.17f, 0.185f), Quaternion.identity,
            new Vector3(0.25f, 0.52f, 0.045f), GetClothMaterial());

        Attach("KnightEmblem", PrimitiveType.Cube, chest,
            new Vector3(0f, -0.09f, 0.215f), Quaternion.identity,
            new Vector3(0.1f, 0.16f, 0.025f), GetGoldMaterial());

        Attach("KnightBelt", PrimitiveType.Cube, hips,
            new Vector3(0f, 0.02f, 0f), Quaternion.identity,
            new Vector3(0.46f, 0.09f, 0.33f), GetLeatherMaterial());

        Attach("KnightBuckle", PrimitiveType.Cube, hips,
            new Vector3(0f, 0.02f, 0.175f), Quaternion.identity,
            new Vector3(0.13f, 0.1f, 0.035f), GetGoldMaterial());

        // Юбка из четырёх пластин.
        Attach("KnightTassetFront", PrimitiveType.Cube, hips,
            new Vector3(0f, -0.14f, 0.17f), Quaternion.Euler(-6f, 0f, 0f),
            new Vector3(0.34f, 0.24f, 0.05f), GetDarkSteelMaterial());

        Attach("KnightTassetBack", PrimitiveType.Cube, hips,
            new Vector3(0f, -0.14f, -0.17f), Quaternion.Euler(6f, 0f, 0f),
            new Vector3(0.34f, 0.26f, 0.05f), GetDarkSteelMaterial());

        Attach("KnightTassetL", PrimitiveType.Cube, hips,
            new Vector3(-0.19f, -0.13f, 0f), Quaternion.Euler(0f, 0f, -6f),
            new Vector3(0.05f, 0.22f, 0.3f), GetDarkSteelMaterial());

        Attach("KnightTassetR", PrimitiveType.Cube, hips,
            new Vector3(0.19f, -0.13f, 0f), Quaternion.Euler(0f, 0f, 6f),
            new Vector3(0.05f, 0.22f, 0.3f), GetDarkSteelMaterial());
    }

    private void BuildArms()
    {
        BuildPauldron("KnightPauldronL", leftUpperArm, -1f);
        BuildPauldron("KnightPauldronR", rightUpperArm, 1f);

        AttachLimb("KnightBracerL", leftForearm, leftHand, 0.15f,
            new Vector3(0.17f, 0.3f, 0.18f), GetSteelMaterial());

        AttachLimb("KnightBracerR", rightForearm, rightHand, 0.15f,
            new Vector3(0.17f, 0.3f, 0.18f), GetSteelMaterial());
    }

    private void BuildPauldron(string name, Transform arm, float side)
    {
        if (arm == null) return;

        Vector3 offset = new Vector3(side * 0.1f, 0.03f, 0f);
        Quaternion tilt = Quaternion.Euler(0f, 0f, side * -14f);

        Attach(name, PrimitiveType.Cube, arm, offset, tilt,
            new Vector3(0.28f, 0.18f, 0.34f), GetSteelMaterial());

        Attach(name + "Trim", PrimitiveType.Cube, arm,
            offset + new Vector3(side * 0.01f, 0.11f, 0f), tilt,
            new Vector3(0.3f, 0.035f, 0.36f), GetGoldMaterial());
    }

    private void BuildLegs()
    {
        AttachLimb("KnightCuissesL", leftThigh, leftShin, 0.18f,
            new Vector3(0.2f, 0.36f, 0.21f), GetDarkSteelMaterial());

        AttachLimb("KnightCuissesR", rightThigh, rightShin, 0.18f,
            new Vector3(0.2f, 0.36f, 0.21f), GetDarkSteelMaterial());

        Attach("KnightPoleynL", PrimitiveType.Cube, leftShin,
            new Vector3(-0.01f, 0f, 0.1f), Quaternion.identity,
            new Vector3(0.2f, 0.16f, 0.12f), GetSteelMaterial());

        Attach("KnightPoleynR", PrimitiveType.Cube, rightShin,
            new Vector3(0.01f, 0f, 0.1f), Quaternion.identity,
            new Vector3(0.2f, 0.16f, 0.12f), GetSteelMaterial());

        AttachLimb("KnightGreavesL", leftShin, leftFoot, 0.2f,
            new Vector3(0.2f, 0.4f, 0.22f), GetSteelMaterial());

        AttachLimb("KnightGreavesR", rightShin, rightFoot, 0.2f,
            new Vector3(0.2f, 0.4f, 0.22f), GetSteelMaterial());

        Attach("KnightSabatonL", PrimitiveType.Cube, leftFoot,
            new Vector3(0f, 0.05f, 0.1f), Quaternion.identity,
            new Vector3(0.22f, 0.13f, 0.34f), GetSteelMaterial());

        Attach("KnightSabatonR", PrimitiveType.Cube, rightFoot,
            new Vector3(0f, 0.05f, 0.1f), Quaternion.identity,
            new Vector3(0.22f, 0.13f, 0.34f), GetSteelMaterial());
    }

    private void BuildCapeAndShield()
    {
        // Плащ из трёх сегментов, чтобы он читался как low-poly ткань.
        Attach("KnightCapeTop", PrimitiveType.Cube, chest,
            new Vector3(0f, 0.18f, -0.17f), Quaternion.identity,
            new Vector3(0.46f, 0.3f, 0.035f), GetClothMaterial());

        Attach("KnightCapeMid", PrimitiveType.Cube, chest,
            new Vector3(0f, -0.1f, -0.19f), Quaternion.identity,
            new Vector3(0.52f, 0.32f, 0.035f), GetClothMaterial());

        Attach("KnightCapeLow", PrimitiveType.Cube, chest,
            new Vector3(0f, -0.38f, -0.21f), Quaternion.identity,
            new Vector3(0.58f, 0.34f, 0.035f), GetClothMaterial());

        Attach("KnightCapeClasp", PrimitiveType.Cube, chest,
            new Vector3(0f, 0.32f, 0.17f), Quaternion.identity,
            new Vector3(0.14f, 0.08f, 0.04f), GetGoldMaterial());

        // Круглый щит на спине с золотым крестом.
        Quaternion shieldRotation = Quaternion.Euler(90f, 0f, 0f);

        Attach("KnightBackShield", PrimitiveType.Cylinder, chest,
            new Vector3(0f, 0.06f, -0.27f), shieldRotation,
            new Vector3(0.5f, 0.04f, 0.56f), GetSteelMaterial());

        Attach("KnightShieldCrossV", PrimitiveType.Cube, chest,
            new Vector3(0f, 0.06f, -0.318f), Quaternion.identity,
            new Vector3(0.07f, 0.38f, 0.025f), GetGoldMaterial());

        Attach("KnightShieldCrossH", PrimitiveType.Cube, chest,
            new Vector3(0f, 0.06f, -0.318f), Quaternion.identity,
            new Vector3(0.3f, 0.07f, 0.025f), GetGoldMaterial());
    }

    // ==========================================================
    // Примитивы и материалы
    // ==========================================================

    private void AttachLimb(string name, Transform bone, Transform limbEnd, float along,
        Vector3 scale, Material material)
    {
        if (bone == null || limbEnd == null) return;

        Vector3 direction = (limbEnd.position - bone.position).normalized;
        if (direction.sqrMagnitude < 0.001f) direction = Vector3.down;

        Vector3 localDirection = transform.InverseTransformDirection(direction);
        Quaternion localRotation = Quaternion.Inverse(transform.rotation) *
                                   Quaternion.FromToRotation(Vector3.up, direction);

        Attach(name, PrimitiveType.Cube, bone, localDirection * along, localRotation, scale, material);
    }

    private GameObject Attach(string name, PrimitiveType primitive, Transform bone,
        Vector3 localOffset, Quaternion localRotation, Vector3 worldScale, Material material)
    {
        if (bone == null) return null;

        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = name;

        Collider collider = part.GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
            Destroy(collider);
        }

        Renderer renderer = part.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        part.layer = gameObject.layer;

        part.transform.SetParent(bone, false);
        part.transform.position = bone.position + transform.rotation * localOffset;
        part.transform.rotation = transform.rotation * localRotation;
        SetWorldScale(part.transform, worldScale);

        armorParts.Add(part);
        return part;
    }

    private static void SetWorldScale(Transform target, Vector3 worldScale)
    {
        Vector3 parentScale = target.parent != null ? target.parent.lossyScale : Vector3.one;

        target.localScale = new Vector3(
            worldScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            worldScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
            worldScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));

        if (parentScale.x < 0f || parentScale.y < 0f || parentScale.z < 0f)
        {
            target.localScale = new Vector3(
                target.localScale.x * Mathf.Sign(parentScale.x),
                target.localScale.y * Mathf.Sign(parentScale.y),
                target.localScale.z * Mathf.Sign(parentScale.z));
        }
    }

    private static Material GetSteelMaterial()
    {
        if (steelMaterial != null) return steelMaterial;
        steelMaterial = CreateMaterial("KnightSteel", new Color(0.62f, 0.66f, 0.74f), 0.8f, 0.55f);
        return steelMaterial;
    }

    private static Material GetDarkSteelMaterial()
    {
        if (darkSteelMaterial != null) return darkSteelMaterial;
        darkSteelMaterial = CreateMaterial("KnightDarkSteel", new Color(0.2f, 0.23f, 0.3f), 0.75f, 0.45f);
        return darkSteelMaterial;
    }

    private static Material GetGoldMaterial()
    {
        if (goldMaterial != null) return goldMaterial;
        goldMaterial = CreateMaterial("KnightGold", new Color(0.92f, 0.68f, 0.22f), 0.85f, 0.6f);
        return goldMaterial;
    }

    private static Material GetClothMaterial()
    {
        if (clothMaterial != null) return clothMaterial;
        clothMaterial = CreateMaterial("KnightCloth", new Color(0.08f, 0.17f, 0.46f), 0f, 0.2f);
        return clothMaterial;
    }

    private static Material GetLeatherMaterial()
    {
        if (leatherMaterial != null) return leatherMaterial;
        leatherMaterial = CreateMaterial("KnightLeather", new Color(0.18f, 0.11f, 0.07f), 0f, 0.2f);
        return leatherMaterial;
    }

    private static Material CreateMaterial(string name, Color color, float metallic, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.name = name;

        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else material.color = color;

        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);

        return material;
    }
}
