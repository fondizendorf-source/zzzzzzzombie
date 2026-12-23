using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Единая настройка боевой прогрессии: CC0-клипы ударов с событиями,
/// состояния AttackUAL/AttackSpin, характеристики пяти оружий,
/// префаб метательного ножа и ThrowingKnifeSystem на игроке.
/// </summary>
public static class CombatProgressionSetup
{
    private const string ScenePath = "Assets/Scenes/Main.unity";
    private const string ControllerPath = "Assets/scr/pla/Player_Combat_Controller.controller";
    private const string UalPath = "Assets/ThirdParty/UniversalAnimationLibrary/UAL1_Standard.fbx";
    private const string Ual2Path = "Assets/ThirdParty/Quaternius/UAL2/UAL2_Standard.fbx";
    private const string ClipDir = "Assets/Animations/Generated/Player";
    private const string OverrideDir = ClipDir + "/Overrides";
    private const string UalAttackPath = ClipDir + "/Player_Attack_UAL.anim";
    private const string UalSpinPath = ClipDir + "/Player_Attack_Spin.anim";
    private const string KnifePrefabPath = "Assets/Resources/ThrowingKnife.prefab";
    private const string KnifePickupPrefabPath = "Assets/Resources/KnifePickup.prefab";
    private const string KnifeMaterialPath = "Assets/Materials/ThrowingKnifeTrail.mat";
    private const string ZombiePrefabPath = "Assets/scr/zomb/Zombie.prefab";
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
        GameObject knifePickupPrefab = CreateKnifePickupPrefab(knifePrefab);

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogError("[CombatSetup] Не найден контроллер: " + ControllerPath);
            return;
        }

        // Три общих шага комбо. Базовые клипы — меч, остальные оружия
        // подменяют их через AnimatorOverrideController.
        AnimationClip[] swordCombo = CreateSwordComboClips();
        AnimationClip[] greatswordCombo = CreateGreatswordComboClips();
        AnimationClip[] spearCombo = CreateSpearComboClips();
        AnimationClip[] hammerCombo = CreateHammerComboClips();

        ConfigureController(controller, attackClip, spinClip);
        ConfigureComboController(controller, swordCombo);

        AnimatorOverrideController swordOverride =
            CreateWeaponOverride("Sword", controller, swordCombo);
        AnimatorOverrideController greatswordOverride =
            CreateWeaponOverride("Greatsword", controller, greatswordCombo);
        AnimatorOverrideController spearOverride =
            CreateWeaponOverride("Spear", controller, spearCombo);
        AnimatorOverrideController hammerOverride =
            CreateWeaponOverride("Hammer", controller, hammerCombo);

        AnimatorOverrideController[] overrides =
        {
            swordOverride, greatswordOverride, spearOverride, hammerOverride
        };

        ConfigureZombiePrefab();
        ConfigureScene(controller, knifePrefab, knifePickupPrefab, overrides);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[CombatSetup] Боевая прогрессия, комбо, роли оружия и архетипы настроены.");
    }

    // ---------------------------------------------------------------
    //  Клипы
    // ---------------------------------------------------------------

    // ---------------------------------------------------------------
    //  Комбо-клипы
    // ---------------------------------------------------------------

    private static AnimationClip[] CreateSwordComboClips()
    {
        return new[]
        {
            CreateUal2Clip("Sword_Regular_A", ClipDir + "/Combo_Sword_1.anim",
                0f, 1f, 0.36f, 0.30f, 0.72f),
            CreateUal2Clip("Sword_Regular_B", ClipDir + "/Combo_Sword_2.anim",
                0f, 1f, 0.40f, 0.30f, 0.72f),
            CreateUal2Clip("Sword_Regular_C", ClipDir + "/Combo_Sword_3.anim",
                0f, 0.60f, 0.52f, 0.30f, 0.78f)
        };
    }

    private static AnimationClip[] CreateGreatswordComboClips()
    {
        return new[]
        {
            CreateUal2Clip("Sword_Regular_Combo", ClipDir + "/Combo_Greatsword_1.anim",
                0f, 0.35f, 0.68f, 0.34f, 0.74f),
            CreateUal2Clip("Sword_Regular_Combo", ClipDir + "/Combo_Greatsword_2.anim",
                0.33f, 0.68f, 0.76f, 0.34f, 0.76f),
            CreateUal2Clip("Sword_Regular_Combo", ClipDir + "/Combo_Greatsword_3.anim",
                0.66f, 1f, 0.92f, 0.36f, 0.80f)
        };
    }

    private static AnimationClip[] CreateSpearComboClips()
    {
        return new[]
        {
            CreateUal2Clip("Melee_Hook", ClipDir + "/Combo_Spear_1.anim",
                0f, 1f, 0.40f, 0.32f, 0.70f),
            CreateUal2Clip("OverhandThrow", ClipDir + "/Combo_Spear_2.anim",
                0f, 0.62f, 0.50f, 0.34f, 0.72f),
            CreateUal2Clip("Sword_Dash", ClipDir + "/Combo_Spear_3.anim",
                0f, 0.55f, 0.58f, 0.32f, 0.76f)
        };
    }

    private static AnimationClip[] CreateHammerComboClips()
    {
        return new[]
        {
            CreateUal2Clip("Sword_Heavy_Combo", ClipDir + "/Combo_Hammer_1.anim",
                0f, 0.28f, 0.82f, 0.36f, 0.76f),
            CreateUal2Clip("Sword_Heavy_Combo", ClipDir + "/Combo_Hammer_2.anim",
                0.26f, 0.54f, 0.88f, 0.36f, 0.78f),
            CreateUal2Clip("Sword_Heavy_Combo", ClipDir + "/Combo_Hammer_3.anim",
                0.52f, 1f, 1.08f, 0.38f, 0.82f)
        };
    }

    /// <summary>
    /// Берёт отрезок клипа из UAL2, пересчитывает время под нужную длину
    /// и добавляет события начала/конца окна урона.
    /// </summary>
    private static AnimationClip CreateUal2Clip(string suffix, string targetPath,
        float startNormalized, float endNormalized, float targetLength,
        float eventStartNormalized, float eventEndNormalized)
    {
        return CreateRetimedClip(Ual2Path, suffix, targetPath, startNormalized, endNormalized,
            targetLength, eventStartNormalized, eventEndNormalized);
    }

    private static AnimationClip CreateRetimedClip(string sourcePath, string suffix, string targetPath,
        float startNormalized, float endNormalized, float targetLength,
        float eventStartNormalized, float eventEndNormalized)
    {
        AnimationClip source = FindClipFrom(sourcePath, suffix);
        if (source == null)
        {
            Debug.LogError("[CombatSetup] Не найден клип " + suffix + " в " + sourcePath);
            return null;
        }

        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(targetPath);
        if (clip == null)
        {
            clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, targetPath);
        }
        else
        {
            clip.ClearCurves();
        }

        clip.name = System.IO.Path.GetFileNameWithoutExtension(targetPath);
        clip.frameRate = 30f;
        clip.legacy = false;
        clip.wrapMode = WrapMode.Clamp;

        float sourceLength = Mathf.Max(0.01f, source.length);
        float start = Mathf.Clamp01(startNormalized) * sourceLength;
        float end = Mathf.Clamp01(endNormalized) * sourceLength;
        if (end <= start + 0.001f) end = sourceLength;

        float span = Mathf.Max(0.02f, end - start);
        float rate = Mathf.Max(0.05f, targetLength / span);

        EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(source);
        int copied = 0;

        foreach (EditorCurveBinding binding in bindings)
        {
            AnimationCurve curve = AnimationUtility.GetEditorCurve(source, binding);
            if (curve == null || curve.keys.Length == 0) continue;

            List<Keyframe> keys = new List<Keyframe>();
            foreach (Keyframe key in curve.keys)
            {
                if (key.time < start - 0.001f || key.time > end + 0.001f) continue;

                float time = Mathf.Clamp((key.time - start) / span * targetLength, 0f, targetLength);
                keys.Add(new Keyframe(time, key.value, key.inTangent / rate, key.outTangent / rate));
            }

            if (keys.Count == 0) continue;

            AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(keys.ToArray()));
            copied++;
        }

        ObjectReferenceKeyframe[] referenceBindings = null;
        EditorCurveBinding[] objectBindings = AnimationUtility.GetObjectReferenceCurveBindings(source);
        foreach (EditorCurveBinding binding in objectBindings)
        {
            referenceBindings = AnimationUtility.GetObjectReferenceCurve(source, binding);
            if (referenceBindings == null || referenceBindings.Length == 0) continue;

            List<ObjectReferenceKeyframe> frames = new List<ObjectReferenceKeyframe>();
            foreach (ObjectReferenceKeyframe frame in referenceBindings)
            {
                if (frame.time < start - 0.001f || frame.time > end + 0.001f) continue;
                float time = Mathf.Clamp((frame.time - start) / span * targetLength, 0f, targetLength);
                frames.Add(new ObjectReferenceKeyframe { time = time, value = frame.value });
            }

            if (frames.Count > 0)
            {
                AnimationUtility.SetObjectReferenceCurve(clip, binding, frames.ToArray());
            }
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.loopBlend = false;
        settings.startTime = 0f;
        settings.stopTime = targetLength;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        float eventStart = Mathf.Clamp(targetLength * eventStartNormalized, 0f,
            Mathf.Max(0f, targetLength - 0.03f));
        float eventEnd = Mathf.Clamp(targetLength * eventEndNormalized, eventStart + 0.01f,
            Mathf.Max(eventStart + 0.01f, targetLength - 0.01f));

        AnimationUtility.SetAnimationEvents(clip, new[]
        {
            new AnimationEvent { time = eventStart, functionName = "AnimationEvent_StartAttack" },
            new AnimationEvent { time = eventEnd, functionName = "AnimationEvent_EndAttack" }
        });

        EditorUtility.SetDirty(clip);
        Debug.Log($"[CombatSetup] Комбо-клип {targetPath}: {targetLength:0.00}s, " +
                  $"кривых {copied}, удар {eventStart:0.00}s / {eventEnd:0.00}s");

        return clip;
    }

    private static AnimationClip FindClipFrom(string assetPath, string suffix)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        foreach (Object asset in assets)
        {
            AnimationClip clip = asset as AnimationClip;
            if (clip == null) continue;
            if (clip.name.StartsWith("__preview__", System.StringComparison.Ordinal)) continue;
            if (clip.name.EndsWith("|" + suffix, System.StringComparison.OrdinalIgnoreCase)) return clip;
        }

        return null;
    }

    // ---------------------------------------------------------------
    //  Клипы
    // ---------------------------------------------------------------

    private static AnimationClip FindUalClip(string suffix)
    {
        return FindClipFrom(UalPath, suffix);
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

    private static void ConfigureComboController(AnimatorController controller, AnimationClip[] combo)
    {
        if (combo == null || combo.Length < 3) return;
        if (combo[0] == null || combo[1] == null || combo[2] == null) return;

        EnsureTrigger(controller, "Combo1");
        EnsureTrigger(controller, "Combo2");
        EnsureTrigger(controller, "Combo3");

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idle = FindState(machine, "Idle");
        if (idle == null) return;

        Vector3 basePosition = new Vector3(300f, 0f, 0f);

        AnimatorState combo1 = EnsureState(machine, "Combo1", combo[0],
            basePosition + new Vector3(540f, 160f, 0f), 1f);
        AnimatorState combo2 = EnsureState(machine, "Combo2", combo[1],
            basePosition + new Vector3(540f, 240f, 0f), 1f);
        AnimatorState combo3 = EnsureState(machine, "Combo3", combo[2],
            basePosition + new Vector3(540f, 320f, 0f), 1f);

        EnsureAnyStateTrigger(machine, combo1, "Combo1", 0.06f);
        EnsureAnyStateTrigger(machine, combo2, "Combo2", 0.06f);
        EnsureAnyStateTrigger(machine, combo3, "Combo3", 0.08f);

        EnsureExitToIdle(combo1, idle, 0.94f);
        EnsureExitToIdle(combo2, idle, 0.94f);
        EnsureExitToIdle(combo3, idle, 0.94f);

        EditorUtility.SetDirty(controller);
        Debug.Log("[CombatSetup] Состояния комбо Combo1/Combo2/Combo3 добавлены.");
    }

    private static AnimatorOverrideController CreateWeaponOverride(string name,
        AnimatorController controller, AnimationClip[] combo)
    {
        EnsureFolder(OverrideDir);

        string path = OverrideDir + "/Weapon_" + name + ".overrideController";
        if (AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path) != null)
        {
            AssetDatabase.DeleteAsset(path);
        }

        AnimatorOverrideController controllerOverride = new AnimatorOverrideController(controller);
        controllerOverride.name = "Weapon_" + name;

        List<KeyValuePair<AnimationClip, AnimationClip>> pairs =
            new List<KeyValuePair<AnimationClip, AnimationClip>>();
        controllerOverride.GetOverrides(pairs);

        for (int i = 0; i < pairs.Count; i++)
        {
            AnimationClip key = pairs[i].Key;
            AnimationClip value = pairs[i].Value;

            if (key == null) continue;
            if (key.name == "Combo_Sword_1") value = combo[0];
            else if (key.name == "Combo_Sword_2") value = combo[1];
            else if (key.name == "Combo_Sword_3") value = combo[2];

            pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(key, value);
        }

        controllerOverride.ApplyOverrides(pairs);
        AssetDatabase.CreateAsset(controllerOverride, path);
        EditorUtility.SetDirty(controllerOverride);

        Debug.Log("[CombatSetup] Override-контроллер: " + path);
        return controllerOverride;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;

        string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
        string name = System.IO.Path.GetFileName(path);

        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, name);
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

    private static GameObject CreateKnifePickupPrefab(GameObject knifePrefab)
    {
        if (knifePrefab == null) return null;

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(knifePrefab);
        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely,
            InteractionMode.AutomatedAction);
        instance.name = "KnifePickup";

        ThrowingKnife flying = instance.GetComponent<ThrowingKnife>();
        if (flying != null) Object.DestroyImmediate(flying);

        TrailRenderer[] trails = instance.GetComponentsInChildren<TrailRenderer>();
        foreach (TrailRenderer trail in trails)
        {
            if (trail != null) Object.DestroyImmediate(trail);
        }

        if (instance.GetComponent<KnifePickup>() == null)
        {
            instance.AddComponent<KnifePickup>();
        }

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, KnifePickupPrefabPath);
        Object.DestroyImmediate(instance);

        Debug.Log("[CombatSetup] Префаб лежащего ножа: " + KnifePickupPrefabPath);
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

    private static void ConfigureScene(AnimatorController controller, GameObject knifePrefab,
        GameObject knifePickupPrefab, AnimatorOverrideController[] overrides)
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

        ConfigureWeapons(player, animator, overrides);
        ConfigureKnives(player, knifePrefab, knifePickupPrefab);
        ConfigureWaveArchetypes();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log("[CombatSetup] Сцена сохранена: " + ScenePath);
    }

    private static void ConfigureWeapons(GameObject player, Animator animator,
        AnimatorOverrideController[] overrides)
    {
        WeaponSystem weaponSystem = player.GetComponent<WeaponSystem>();
        if (weaponSystem == null)
        {
            Debug.LogError("[CombatSetup] У игрока нет WeaponSystem.");
            return;
        }

        WeaponSystem.WeaponDefinition[] weapons = weaponSystem.Weapons;
        if (weapons == null || weapons.Length < 5)
        {
            Debug.LogError("[CombatSetup] Ожидалось 5 оружий, найдено " +
                           (weapons != null ? weapons.Length : 0));
            return;
        }

        // 1. Меч — «Дуэлянт»: быстрые удары и кровотечение, сильный финишер.
        WeaponSystem.WeaponDefinition sword = weapons[0];
        sword.displayName = "Меч";
        sword.roleName = "Дуэлянт";
        sword.roleDescription = "Быстрое комбо, кровотечение и усиленный третий удар. " +
                                "Минус: короткая дистанция, всего 3 цели.";
        sword.damage = 55f;
        sword.hitRadius = 2.6f;
        sword.attackCooldown = 0.55f;
        sword.attackArc = 160f;
        sword.attackStyle = PlayerAnimation.AttackStyle.OneHanded;
        sword.damageType = DamageType.Slashing;
        sword.maxTargets = 3;
        sword.spinAttack = false;
        sword.spinOnFinisher = false;
        sword.armorPierce = 0f;
        sword.shieldPierce = 0f;
        sword.comboResetWindow = 1.55f;
        sword.finisherDamageMultiplier = 1.45f;
        sword.combo = BuildCombo(
            Step("быстрый косой замах", 0.85f, 0.95f, 1.00f, 1.00f, 0.95f),
            Step("обратный замах", 1.00f, 1.00f, 1.00f, 1.00f, 0.90f),
            Step("кровоточащий финишер", 1.25f, 1.05f, 1.10f, 1.15f, 1.00f));

        // 2. Двуручный меч — «Сокрушитель»: широкие удары и пробой брони.
        WeaponSystem.WeaponDefinition greatsword = weapons[1];
        greatsword.displayName = "Двуручный меч";
        greatsword.roleName = "Сокрушитель";
        greatsword.roleDescription = "Широкая дуга и пробой брони, до 5 целей. " +
                                     "Минус: медленные замахи, промах дорого стоит.";
        greatsword.damage = 95f;
        greatsword.hitRadius = 3.0f;
        greatsword.attackCooldown = 1.0f;
        greatsword.attackArc = 200f;
        greatsword.attackStyle = PlayerAnimation.AttackStyle.TwoHanded;
        greatsword.damageType = DamageType.Slashing;
        greatsword.maxTargets = 5;
        greatsword.spinAttack = false;
        greatsword.spinOnFinisher = false;
        greatsword.armorPierce = 0.55f;
        greatsword.shieldPierce = 0f;
        greatsword.comboResetWindow = 2.1f;
        greatsword.finisherDamageMultiplier = 1.30f;
        greatsword.combo = BuildCombo(
            Step("широкий замах", 1.00f, 0.95f, 0.85f, 1.10f, 1.00f),
            Step("горизонтальная дуга", 1.10f, 1.00f, 0.95f, 1.15f, 1.00f),
            Step("сокрушающий удар", 1.35f, 1.10f, 1.10f, 1.30f, 1.05f));

        // 3. Копьё — «Скайрмишер»: дальний укол, игнорирует щит, одна цель.
        WeaponSystem.WeaponDefinition spear = weapons[2];
        spear.displayName = "Копьё";
        spear.roleName = "Скайрмишер";
        spear.roleDescription = "Длинный колющий удар, игнорирует щит и сильнее бьёт боссов. " +
                                "Минус: узкий сектор и только одна цель.";
        spear.damage = 150f;
        spear.hitRadius = 3.6f;
        spear.attackCooldown = 0.8f;
        spear.attackArc = 40f;
        spear.attackStyle = PlayerAnimation.AttackStyle.Polearm;
        spear.damageType = DamageType.Piercing;
        spear.maxTargets = 1;
        spear.spinAttack = false;
        spear.spinOnFinisher = false;
        spear.armorPierce = 0.15f;
        spear.shieldPierce = 1f;
        spear.comboResetWindow = 1.9f;
        spear.finisherDamageMultiplier = 1.35f;
        spear.combo = BuildCombo(
            Step("короткий укол", 0.95f, 0.95f, 0.90f, 0.90f, 1.00f),
            Step("укол с выпадом", 1.05f, 1.00f, 1.00f, 1.00f, 0.95f),
            Step("пронзающий финишер", 1.35f, 1.10f, 1.20f, 1.20f, 1.00f));

        // 4. Молот — «Танк»: третий удар вихрем, стан и все цели вокруг.
        WeaponSystem.WeaponDefinition hammer = weapons[3];
        hammer.displayName = "Боевой молот";
        hammer.roleName = "Танк";
        hammer.roleDescription = "Третий удар — вихрь на 360°, сильный стан и все цели вокруг. " +
                                 "Минус: самый медленный, комбо требует терпения.";
        hammer.damage = 170f;
        hammer.hitRadius = 3.6f;
        hammer.attackCooldown = 1.15f;
        hammer.attackArc = 360f;
        hammer.attackStyle = PlayerAnimation.AttackStyle.TwoHanded;
        hammer.damageType = DamageType.Blunt;
        hammer.maxTargets = 0;
        hammer.spinAttack = true;
        hammer.spinOnFinisher = true;
        hammer.spinDuration = 0.65f;
        hammer.armorPierce = 0.25f;
        hammer.shieldPierce = 0f;
        hammer.comboResetWindow = 2.3f;
        hammer.finisherDamageMultiplier = 1.45f;
        hammer.gripLocalScale = new Vector3(1.55f, 1.35f, 1.55f);
        hammer.combo = BuildCombo(
            Step("тяжёлый замах", 0.90f, 1.00f, 0.72f, 1.25f, 1.00f),
            Step("боковой удар", 1.05f, 1.00f, 0.78f, 1.40f, 1.00f),
            Step("круговой вихрь", 1.40f, 1.05f, 1.00f, 1.80f, 1.05f));

        // 5. Лук — «Стрелок»: дальний бой по центру экрана, стрелы с лёгкой гравитацией.
        WeaponSystem.WeaponDefinition bow = weapons[4];
        bow.displayName = "Лук";
        bow.roleName = "Стрелок";
        bow.roleDescription = "Стреляет стрелами по центру экрана: дальний бой без замаха. " +
                              "Минус: одна цель за выстрел и нужен глазомер.";
        bow.modelKind = WeaponSystem.WeaponModelKind.ProceduralBow;
        bow.modelPrefab = null;
        bow.damage = 85f;
        bow.hitRadius = 2.4f;
        bow.attackCooldown = 0.72f;
        bow.attackArc = 360f;
        bow.attackStyle = PlayerAnimation.AttackStyle.Polearm;
        bow.damageType = DamageType.Piercing;
        bow.maxTargets = 1;
        bow.spinAttack = false;
        bow.spinOnFinisher = false;
        bow.armorPierce = 0.25f;
        bow.shieldPierce = 0.5f;
        bow.comboResetWindow = 1.8f;
        bow.finisherDamageMultiplier = 1.35f;
        bow.ranged = true;
        bow.projectileSpeed = 48f;
        bow.projectileLifetime = 4f;
        bow.projectileGravity = 0.12f;
        bow.projectilesPerShot = 1;
        bow.projectileSpread = 0f;
        bow.projectileArmorPierce = 0.25f;
        bow.gripLocalPosition = new Vector3(0f, 0.05f, 0.12f);
        bow.gripLocalEuler = Vector3.zero;
        bow.gripRoll = 0f;
        bow.gripLocalScale = Vector3.one;
        bow.combo = BuildCombo(
            Step("быстрый выстрел", 1.00f, 1.00f, 1.00f, 0.90f, 1.00f),
            Step("точный выстрел", 1.05f, 1.00f, 1.00f, 0.95f, 0.90f),
            Step("пробивающий финишер", 1.30f, 1.00f, 1.00f, 1.05f, 1.00f));

        if (overrides != null)
        {
            if (overrides.Length > 0) sword.animatorOverride = overrides[0];
            if (overrides.Length > 1) greatsword.animatorOverride = overrides[1];
            if (overrides.Length > 2) spear.animatorOverride = overrides[2];
            if (overrides.Length > 3) hammer.animatorOverride = overrides[3];
            // Лук использует клипы копья: натяжение и выстрел читаются лучше всего.
            if (overrides.Length > 2) bow.animatorOverride = overrides[2];
        }

        EditorUtility.SetDirty(weaponSystem);

        StringBuilder log = new StringBuilder("[CombatSetup] Оружие и роли:\n");
        foreach (WeaponSystem.WeaponDefinition weapon in weapons)
        {
            log.AppendLine($"  {weapon.displayName} «{weapon.roleName}»: урон {weapon.damage}, " +
                           $"радиус {weapon.hitRadius}, дуга {weapon.attackArc}, " +
                           $"тип {DamageTypeInfo.Name(weapon.damageType)}, " +
                           $"целей {DamageTypeInfo.TargetsText(weapon.maxTargets)}, " +
                           $"комбо {weapon.combo.Length}, финишер x{weapon.finisherDamageMultiplier:0.00}, " +
                           $"броня {weapon.armorPierce:0.00}, щит {weapon.shieldPierce:0.00}, " +
                           $"вихрь {weapon.spinAttack}");
        }
        log.AppendLine("[CombatSetup] Animator для оружия: " + (animator != null ? animator.name : "нет"));
        Debug.Log(log.ToString());
    }

    private static WeaponComboStep[] BuildCombo(params WeaponComboStep[] steps)
    {
        for (int i = 0; i < steps.Length; i++)
        {
            steps[i].animationTrigger = "Combo" + (i + 1);
        }

        return steps;
    }

    private static WeaponComboStep Step(string description, float damage, float radius,
        float arc, float stagger, float cooldown)
    {
        return new WeaponComboStep
        {
            damageMultiplier = damage,
            radiusMultiplier = radius,
            arcMultiplier = arc,
            staggerMultiplier = stagger,
            cooldownMultiplier = cooldown,
            description = description
        };
    }

    private static void ConfigureKnives(GameObject player, GameObject knifePrefab,
        GameObject knifePickupPrefab)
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

        KnifeDropSystem drops = player.GetComponent<KnifeDropSystem>();
        if (drops == null) drops = player.AddComponent<KnifeDropSystem>();

        drops.pickupPrefab = knifePickupPrefab;
        drops.dropChance = 0.24f;
        drops.pityKills = 5;
        drops.maxPickups = 8;

        EditorUtility.SetDirty(knives);
        EditorUtility.SetDirty(drops);
        Debug.Log("[CombatSetup] Метательные ножи: 6/10, +1 за 3 убийства, +2 за волну, урон 90 колющий. " +
                  "С зомби падают ножи (шанс 24%, гарантированно за 5 убийств).");
    }

    // ---------------------------------------------------------------
    //  Архетипы зомби
    // ---------------------------------------------------------------

    private static void ConfigureZombiePrefab()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ZombiePrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[CombatSetup] Не найден префаб зомби: " + ZombiePrefabPath);
            return;
        }

        if (prefab.GetComponent<ZombieVariant>() == null)
        {
            prefab.AddComponent<ZombieVariant>();
        }

        PrefabUtility.SavePrefabAsset(prefab);
        EditorUtility.SetDirty(prefab);
        Debug.Log("[CombatSetup] На префаб зомби добавлен ZombieVariant.");
    }

    private static void ConfigureWaveArchetypes()
    {
        WaveManager waves = Object.FindFirstObjectByType<WaveManager>();
        if (waves == null)
        {
            Debug.LogWarning("[CombatSetup] В сцене нет WaveManager — архетипы не записаны.");
            return;
        }

        ZombieArchetypeConfig[] defaults = ZombieArchetypeInfo.CreateDefaultConfigs();

        SerializedObject serialized = new SerializedObject(waves);
        SerializedProperty useArchetypes = serialized.FindProperty("useArchetypes");
        SerializedProperty archetypes = serialized.FindProperty("archetypes");

        if (useArchetypes != null) useArchetypes.boolValue = true;

        if (archetypes != null)
        {
            archetypes.arraySize = defaults.Length;

            for (int i = 0; i < defaults.Length; i++)
            {
                ZombieArchetypeConfig config = defaults[i];
                SerializedProperty element = archetypes.GetArrayElementAtIndex(i);

                element.FindPropertyRelative("type").enumValueIndex = (int)config.type;
                element.FindPropertyRelative("displayName").stringValue = config.displayName;
                element.FindPropertyRelative("healthMultiplier").floatValue = config.healthMultiplier;
                element.FindPropertyRelative("damageMultiplier").floatValue = config.damageMultiplier;
                element.FindPropertyRelative("speedMultiplier").floatValue = config.speedMultiplier;
                element.FindPropertyRelative("scaleMultiplier").floatValue = config.scaleMultiplier;
                element.FindPropertyRelative("damageResistance").floatValue = config.damageResistance;
                element.FindPropertyRelative("goldMultiplier").floatValue = config.goldMultiplier;
                element.FindPropertyRelative("unlockWave").intValue = config.unlockWave;
                element.FindPropertyRelative("weight").floatValue = config.weight;
                element.FindPropertyRelative("tint").colorValue = config.tint;
            }
        }
        else
        {
            Debug.LogWarning("[CombatSetup] У WaveManager нет поля archetypes.");
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(waves);

        Debug.Log("[CombatSetup] Архетипы зомби: " + defaults.Length + " шт., " +
                  "разблокировка по волнам 1/2/4/6/9/7/11.");
    }
}
