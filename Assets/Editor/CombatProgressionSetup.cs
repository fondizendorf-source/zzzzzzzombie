using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Единая настройка боевой прогрессии: CC0-клипы ударов с событиями,
/// состояния AttackUAL/AttackSpin, характеристики четырёх оружий,
/// префаб метательного ножа и ThrowingKnifeSystem на игроке.
/// </summary>
public static class CombatProgressionSetup
{
    private const string ScenePath = "Assets/Scenes/Main.unity";
    private const string ControllerPath = "Assets/scr/pla/Player_Combat_Controller.controller";
    private const string UalPath = "Assets/ThirdParty/UniversalAnimationLibrary/UAL1_Standard.fbx";
    private const string ClipDir = "Assets/Animations/Generated/Player";
    private const string UalAttackPath = ClipDir + "/Player_Attack_UAL.anim";
    private const string UalSpinPath = ClipDir + "/Player_Attack_Spin.anim";
    private const string KnifePrefabPath = "Assets/Resources/ThrowingKnife.prefab";
    private const string KnifeMaterialPath = "Assets/Materials/ThrowingKnifeTrail.mat";
    private const string DaggerPath =
        "Assets/Kevin Iglesias/Human Animations/Unity Demo Scenes/Human Melee Animations/Prefabs/Weapons/Human_Dagger.prefab";

    [MenuItem("Tools/Zombie Game/Setup Combat Progression")]
    public static void Setup()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        AnimationClip attackClip = CreateClipFromUal("Sword_Attack", UalAttackPath, 0.34f, 0.72f);
        AnimationClip spinClip = CreateClipFromUal("Sword_Attack_RM", UalSpinPath, 0.34f, 0.72f);

        GameObject knifePrefab = CreateKnifePrefab();

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogError("[CombatSetup] Не найден контроллер: " + ControllerPath);
            return;
        }

        ConfigureController(controller, attackClip, spinClip);
        ConfigureScene(controller, knifePrefab);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[CombatSetup] Боевая прогрессия настроена.");
    }

    // ---------------------------------------------------------------
    //  Клипы
    // ---------------------------------------------------------------

    private static AnimationClip FindUalClip(string suffix)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(UalPath);
        foreach (Object asset in assets)
        {
            AnimationClip clip = asset as AnimationClip;
            if (clip == null) continue;
            if (clip.name.StartsWith("__preview__", System.StringComparison.Ordinal)) continue;
            if (clip.name.EndsWith("|" + suffix, System.StringComparison.OrdinalIgnoreCase)) return clip;
        }

        return null;
    }

    private static AnimationClip CreateClipFromUal(string suffix, string targetPath,
        float startNormalized, float endNormalized)
    {
        AnimationClip source = FindUalClip(suffix);
        if (source == null)
        {
            Debug.LogError("[CombatSetup] В UAL не найден клип: " + suffix);
            return null;
        }

        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(targetPath);
        bool created = false;

        if (clip == null)
        {
            clip = Object.Instantiate(source);
            clip.name = System.IO.Path.GetFileNameWithoutExtension(targetPath);
            AssetDatabase.CreateAsset(clip, targetPath);
            created = true;
        }
        else
        {
            EditorUtility.CopySerialized(source, clip);
            clip.name = System.IO.Path.GetFileNameWithoutExtension(targetPath);
        }

        clip.legacy = false;

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.loopBlend = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        float length = clip.length;
        AnimationEvent[] events =
        {
            new AnimationEvent
            {
                time = Mathf.Clamp(length * startNormalized, 0f, Mathf.Max(0f, length - 0.02f)),
                functionName = "AnimationEvent_StartAttack"
            },
            new AnimationEvent
            {
                time = Mathf.Clamp(length * endNormalized, 0.01f, Mathf.Max(0.01f, length - 0.01f)),
                functionName = "AnimationEvent_EndAttack"
            }
        };

        AnimationUtility.SetAnimationEvents(clip, events);
        EditorUtility.SetDirty(clip);
        Debug.Log($"[CombatSetup] Клип {(created ? "создан" : "обновлён")}: {targetPath}, длина {length:0.00}s, " +
                  $"события {events[0].time:0.00}s / {events[1].time:0.00}s");

        return clip;
    }

    // ---------------------------------------------------------------
    //  Контроллер анимаций
    // ---------------------------------------------------------------

    private static void ConfigureController(AnimatorController controller,
        AnimationClip attackClip, AnimationClip spinClip)
    {
        if (attackClip == null || spinClip == null) return;

        EnsureTrigger(controller, "AttackUAL");
        EnsureTrigger(controller, "AttackSpin");

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idle = FindState(machine, "Idle");

        if (idle == null)
        {
            Debug.LogError("[CombatSetup] В контроллере нет состояния Idle.");
            return;
        }

        Vector3 basePosition = new Vector3(300f, 0f, 0f);

        AnimatorState attackUal = EnsureState(machine, "AttackUAL", attackClip,
            basePosition + new Vector3(260f, 80f, 0f), 2.6f);
        AnimatorState attackSpin = EnsureState(machine, "AttackSpin", spinClip,
            basePosition + new Vector3(260f, -20f, 0f), 1.9f);

        EnsureAnyStateTrigger(machine, attackUal, "AttackUAL", 0.08f);
        EnsureAnyStateTrigger(machine, attackSpin, "AttackSpin", 0.1f);

        EnsureExitToIdle(attackUal, idle, 0.92f);
        EnsureExitToIdle(attackSpin, idle, 0.92f);

        EditorUtility.SetDirty(controller);
        Debug.Log($"[CombatSetup] Состояния: AttackUAL speed={attackUal.speed:0.0}, " +
                  $"AttackSpin speed={attackSpin.speed:0.0}");
    }

    private static void EnsureTrigger(AnimatorController controller, string name)
    {
        foreach (AnimatorControllerParameter parameter in controller.parameters)
        {
            if (parameter.name == name && parameter.type == AnimatorControllerParameterType.Trigger) return;
        }

        controller.AddParameter(name, AnimatorControllerParameterType.Trigger);
        Debug.Log("[CombatSetup] Добавлен параметр " + name);
    }

    private static AnimatorState EnsureState(AnimatorStateMachine machine, string name,
        AnimationClip motion, Vector3 position, float speed)
    {
        AnimatorState state = FindState(machine, name);

        if (state == null)
        {
            state = machine.AddState(name, position);
            Debug.Log("[CombatSetup] Добавлено состояние " + name);
        }

        state.motion = motion;
        state.speed = speed;
        state.writeDefaultValues = true;
        return state;
    }

    private static void EnsureAnyStateTrigger(AnimatorStateMachine machine, AnimatorState state,
        string parameter, float duration)
    {
        AnimatorStateTransition transition = null;

        foreach (AnimatorStateTransition candidate in machine.anyStateTransitions)
        {
            if (candidate.destinationState == state)
            {
                transition = candidate;
                break;
            }
        }

        if (transition == null)
        {
            transition = machine.AddAnyStateTransition(state);
        }

        AnimatorCondition[] oldConditions = transition.conditions;
        foreach (AnimatorCondition condition in oldConditions)
        {
            transition.RemoveCondition(condition);
        }

        transition.AddCondition(AnimatorConditionMode.If, 0f, parameter);
        transition.hasExitTime = false;
        transition.exitTime = 0.9f;
        transition.duration = duration;
        transition.hasFixedDuration = true;
        transition.canTransitionToSelf = true;
        transition.interruptionSource = TransitionInterruptionSource.None;
    }

    private static void EnsureExitToIdle(AnimatorState state, AnimatorState idle, float exitTime)
    {
        AnimatorStateTransition transition = null;

        foreach (AnimatorStateTransition candidate in state.transitions)
        {
            if (candidate.destinationState == idle && candidate.isExit == false)
            {
                transition = candidate;
                break;
            }
        }

        if (transition == null)
        {
            transition = state.AddTransition(idle);
        }

        transition.hasExitTime = true;
        transition.exitTime = exitTime;
        transition.duration = 0.1f;
        transition.hasFixedDuration = true;
        transition.canTransitionToSelf = false;
    }

    private static AnimatorState FindState(AnimatorStateMachine machine, string name)
    {
        if (machine == null) return null;

        foreach (ChildAnimatorState child in machine.states)
        {
            if (child.state != null && child.state.name == name) return child.state;
        }

        foreach (ChildAnimatorStateMachine child in machine.stateMachines)
        {
            AnimatorState found = FindState(child.stateMachine, name);
            if (found != null) return found;
        }

        return null;
    }

    // ---------------------------------------------------------------
    //  Префаб метательного ножа
    // ---------------------------------------------------------------

    private static GameObject CreateKnifePrefab()
    {
        GameObject dagger = AssetDatabase.LoadAssetAtPath<GameObject>(DaggerPath);
        if (dagger == null)
        {
            Debug.LogError("[CombatSetup] Не найден кинжал: " + DaggerPath);
            return null;
        }

        GameObject root = new GameObject("ThrowingKnife");

        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(dagger, root.transform);
        PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        visual.name = "Visual";
        SetLayerRecursively(visual, 0);

        Bounds sourceBounds = CalculateBounds(visual);
        float longest = Mathf.Max(sourceBounds.size.x, Mathf.Max(sourceBounds.size.y, sourceBounds.size.z));
        float scale = Mathf.Clamp(0.52f / Mathf.Max(0.001f, longest), 0.2f, 2f);

        // Клинок в модели направлен по +Y — поворачиваем его в +Z, чтобы
        // нож летел остриём вперёд.
        visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        visual.transform.localScale = Vector3.one * scale;

        Bounds rotatedBounds = CalculateBounds(visual);
        Vector3 center = root.transform.InverseTransformPoint(rotatedBounds.center);
        visual.transform.localPosition = -center;

        ThrowingKnife knife = root.AddComponent<ThrowingKnife>();
        knife.tumbleSpeed = 900f;

        AddTrail(root);

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, KnifePrefabPath);
        Object.DestroyImmediate(root);

        Debug.Log($"[CombatSetup] Нож: {KnifePrefabPath}, исходный размер {sourceBounds.size}, " +
                  $"масштаб {scale:0.00}, центр {center}");

        return saved;
    }

    private static void AddTrail(GameObject root)
    {
        TrailRenderer trail = root.AddComponent<TrailRenderer>();
        trail.time = 0.18f;
        trail.minVertexDistance = 0.035f;
        trail.startWidth = 0.065f;
        trail.endWidth = 0f;
        trail.numCapVertices = 2;
        trail.numCornerVertices = 2;
        trail.textureMode = LineTextureMode.Stretch;
        trail.alignment = LineAlignment.View;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;

        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.75f, 0.95f, 1f), 0f),
                new GradientColorKey(new Color(0.35f, 0.75f, 1f), 0.5f),
                new GradientColorKey(new Color(0.2f, 0.5f, 1f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.55f, 0.2f),
                new GradientAlphaKey(0f, 1f)
            });
        trail.colorGradient = gradient;
        trail.sharedMaterial = EnsureTrailMaterial();
    }

    private static Material EnsureTrailMaterial()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(KnifeMaterialPath);
        if (material != null) return material;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

        material = new Material(shader);
        material.name = "ThrowingKnifeTrail";
        AssetDatabase.CreateAsset(material, KnifeMaterialPath);
        return material;
    }

    private static Bounds CalculateBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(root.transform.position, Vector3.one * 0.5f);
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds;
    }

    private static void SetLayerRecursively(GameObject target, int layer)
    {
        target.layer = layer;
        foreach (Transform child in target.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }

    // ---------------------------------------------------------------
    //  Сцена
    // ---------------------------------------------------------------

    private static void ConfigureScene(AnimatorController controller, GameObject knifePrefab)
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GameObject player = GameObject.FindWithTag("Player");
        if (player == null) player = GameObject.Find("player");

        if (player == null)
        {
            Debug.LogError("[CombatSetup] В сцене не найден игрок.");
            return;
        }

        Animator animator = player.GetComponentInChildren<Animator>(true);
        if (animator != null)
        {
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            Debug.Log("[CombatSetup] Animator: " + animator.name + ", root motion выключен.");
        }
        else
        {
            Debug.LogError("[CombatSetup] У игрока нет Animator.");
        }

        PlayerAnimation playerAnimation = player.GetComponent<PlayerAnimation>();
        if (playerAnimation != null && animator != null)
        {
            SerializedObject serialized = new SerializedObject(playerAnimation);
            SerializedProperty animatorProperty = serialized.FindProperty("animator");
            if (animatorProperty != null && animatorProperty.objectReferenceValue == null)
            {
                animatorProperty.objectReferenceValue = animator;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        ConfigureWeapons(player, animator);
        ConfigureKnives(player, knifePrefab);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log("[CombatSetup] Сцена сохранена: " + ScenePath);
    }

    private static void ConfigureWeapons(GameObject player, Animator animator)
    {
        WeaponSystem weaponSystem = player.GetComponent<WeaponSystem>();
        if (weaponSystem == null)
        {
            Debug.LogError("[CombatSetup] У игрока нет WeaponSystem.");
            return;
        }

        WeaponSystem.WeaponDefinition[] weapons = weaponSystem.Weapons;
        if (weapons == null || weapons.Length < 4)
        {
            Debug.LogError("[CombatSetup] Ожидалось 4 оружия, найдено " +
                           (weapons != null ? weapons.Length : 0));
            return;
        }

        // Меч: средний урон, средняя область, режущий.
        WeaponSystem.WeaponDefinition sword = weapons[0];
        sword.displayName = "Меч";
        sword.damage = 55f;
        sword.hitRadius = 2.6f;
        sword.attackCooldown = 0.55f;
        sword.attackArc = 160f;
        sword.attackStyle = PlayerAnimation.AttackStyle.OneHanded;
        sword.damageType = DamageType.Slashing;
        sword.maxTargets = 3;
        sword.spinAttack = false;

        // Двуручный меч: тяжёлый режущий удар по нескольким целям.
        WeaponSystem.WeaponDefinition greatsword = weapons[1];
        greatsword.displayName = "Двуручный меч";
        greatsword.damage = 95f;
        greatsword.hitRadius = 3.0f;
        greatsword.attackCooldown = 1.0f;
        greatsword.attackArc = 200f;
        greatsword.attackStyle = PlayerAnimation.AttackStyle.TwoHanded;
        greatsword.damageType = DamageType.Slashing;
        greatsword.maxTargets = 5;
        greatsword.spinAttack = false;

        // Копьё: высокий колющий урон ровно по одной цели.
        WeaponSystem.WeaponDefinition spear = weapons[2];
        spear.displayName = "Копьё";
        spear.damage = 150f;
        spear.hitRadius = 3.6f;
        spear.attackCooldown = 0.8f;
        spear.attackArc = 40f;
        spear.attackStyle = PlayerAnimation.AttackStyle.Polearm;
        spear.damageType = DamageType.Piercing;
        spear.maxTargets = 1;
        spear.spinAttack = false;

        // Молот: огромная область, тупой урон, без лимита целей и пируэт.
        WeaponSystem.WeaponDefinition hammer = weapons[3];
        hammer.displayName = "Боевой молот";
        hammer.damage = 170f;
        hammer.hitRadius = 3.6f;
        hammer.attackCooldown = 1.15f;
        hammer.attackArc = 360f;
        hammer.attackStyle = PlayerAnimation.AttackStyle.TwoHanded;
        hammer.damageType = DamageType.Blunt;
        hammer.maxTargets = 0;
        hammer.spinAttack = true;
        hammer.spinDuration = 0.65f;
        hammer.gripLocalScale = new Vector3(1.55f, 1.35f, 1.55f);

        EditorUtility.SetDirty(weaponSystem);

        StringBuilder log = new StringBuilder("[CombatSetup] Оружие:\n");
        foreach (WeaponSystem.WeaponDefinition weapon in weapons)
        {
            log.AppendLine($"  {weapon.displayName}: урон {weapon.damage}, радиус {weapon.hitRadius}, " +
                           $"дуга {weapon.attackArc}, тип {DamageTypeInfo.Name(weapon.damageType)}, " +
                           $"целей {DamageTypeInfo.TargetsText(weapon.maxTargets)}, вихрь {weapon.spinAttack}");
        }
        log.AppendLine("[CombatSetup] Animator для оружия: " + (animator != null ? animator.name : "нет"));
        Debug.Log(log.ToString());
    }

    private static void ConfigureKnives(GameObject player, GameObject knifePrefab)
    {
        ThrowingKnifeSystem knives = player.GetComponent<ThrowingKnifeSystem>();
        if (knives == null)
        {
            knives = player.AddComponent<ThrowingKnifeSystem>();
        }

        knives.knifePrefab = knifePrefab;
        knives.startingKnives = 6;
        knives.maxKnives = 10;
        knives.killsPerKnife = 3;
        knives.knivesPerWave = 2;
        knives.damage = 90f;
        knives.throwSpeed = 30f;
        knives.throwCooldown = 0.35f;
        knives.maxLifetime = 5f;
        knives.shakeAmount = 0.05f;

        EditorUtility.SetDirty(knives);
        Debug.Log("[CombatSetup] Метательные ножи: 6/10, +1 за 3 убийства, +2 за волну, урон 90 колющий.");
    }
}
