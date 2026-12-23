using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Настройка боевой системы: широкие удары разными стилями, пять видов оружия,
/// камера за мышью. Запуск: Tools/Zombie Game/Setup Combat
/// или Unity -batchmode -quit -executeMethod CombatSetup.Run
/// </summary>
public static class CombatSetup
{
    private const string ScenePath = "Assets/_Recovery/0.unity";
    private const string PlayerControllerPath = "Assets/scr/pla/Player_Combat_Controller.controller";
    private const string PlayerAnimationDir = "Assets/Animations/Generated/Player";
    private const string MaleCombatRoot = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/";

    private const string WeaponPrefabDir = "Assets/gryadki/Weapons";
    private const string WeaponMaterialPath = "Assets/gryadki/Weapons/Weapon_Melee.mat";

    private const string SwordPrefab = "Assets/Kevin Iglesias/Human Animations/Unity Demo Scenes/Human Melee Animations/Prefabs/Weapons/Human_Sword.prefab";
    private const string GreatswordPrefab = "Assets/Kevin Iglesias/Human Animations/Unity Demo Scenes/Human Melee Animations/Prefabs/Weapons/Human_Greatsword.prefab";
    private const string PolearmPrefab = "Assets/Kevin Iglesias/Human Animations/Unity Demo Scenes/Human Melee Animations/Prefabs/Weapons/Human_Polearm.prefab";
    private const string WarhammerPrefab = "Assets/Kevin Iglesias/Human Animations/Unity Demo Scenes/Human Melee Animations/Prefabs/Weapons/Human_Warhammer.prefab";

    private struct AttackClips
    {
        public AnimationClip Left;
        public AnimationClip Right;
        public AnimationClip Heavy;
        public AnimationClip Polearm;
        public AnimationClip Idle;
        public AnimationClip Walk;
        public AnimationClip Run;
        public AnimationClip Death;
    }

    [MenuItem("Tools/Zombie Game/Setup Combat")]
    public static void Run()
    {
        try
        {
            Debug.Log("[CombatSetup] ===== НАСТРОЙКА БОЯ =====");

            EnsureFolder("Assets/gryadki/Weapons");
            EnsureFolder(PlayerAnimationDir);

            AttackClips clips = CopyAttackClips();
            AnimatorController controller = BuildController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Material weaponMaterial = CreateWeaponMaterial();
            GameObject sword = ConvertWeaponPrefab(SwordPrefab, WeaponPrefabDir + "/Weapon_Sword.prefab", weaponMaterial);
            GameObject greatsword = ConvertWeaponPrefab(GreatswordPrefab, WeaponPrefabDir + "/Weapon_Greatsword.prefab", weaponMaterial);
            GameObject polearm = ConvertWeaponPrefab(PolearmPrefab, WeaponPrefabDir + "/Weapon_Polearm.prefab", weaponMaterial);
            GameObject warhammer = ConvertWeaponPrefab(WarhammerPrefab, WeaponPrefabDir + "/Weapon_Warhammer.prefab", weaponMaterial);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            SetupZombieForce();
            SetupScene(controller, sword, greatsword, polearm, warhammer);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[CombatSetup] ===== ГОТОВО =====");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            Debug.LogError("[CombatSetup] ОШИБКА: " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else throw;
        }
    }

    // ==========================================================
    // КЛИПЫ
    // ==========================================================

    private static AttackClips CopyAttackClips()
    {
        string dir = PlayerAnimationDir;

        return new AttackClips
        {
            Left = CopyClip(MaleCombatRoot + "1H/HumanM@Attack1H01_L.fbx", dir + "/Player_Attack_Left.anim", "Player_Attack_Left", true),
            Right = CopyClip(MaleCombatRoot + "1H/HumanM@Attack1H01_R.fbx", dir + "/Player_Attack_Right.anim", "Player_Attack_Right", true),
            Heavy = CopyClip(MaleCombatRoot + "2H/HumanM@Attack2H01.fbx", dir + "/Player_Attack_Heavy.anim", "Player_Attack_Heavy", true),
            Polearm = CopyClip(MaleCombatRoot + "Polearm/HumanM@AttackPolearm01.fbx", dir + "/Player_Attack_Polearm.anim", "Player_Attack_Polearm", true),
            Idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + "/Player_Idle.anim"),
            Walk = AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + "/Player_Walk.anim"),
            Run = AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + "/Player_Run.anim"),
            Death = AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + "/Player_Death.anim")
        };
    }

    private static AnimationClip CopyClip(string sourcePath, string destinationPath, string newName, bool addAttackEvents)
    {
        AnimationClip source = FindLongestClip(sourcePath);
        if (source == null) throw new Exception("Не найден AnimationClip в " + sourcePath);

        if (AssetDatabase.LoadAssetAtPath<AnimationClip>(destinationPath) != null)
        {
            AssetDatabase.DeleteAsset(destinationPath);
            AssetDatabase.Refresh();
        }

        AnimationClip copy = UnityEngine.Object.Instantiate(source);
        copy.name = newName;
        AssetDatabase.CreateAsset(copy, destinationPath);

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(copy);
        settings.loopTime = false;
        settings.loopBlend = false;
        AnimationUtility.SetAnimationClipSettings(copy, settings);

        copy.wrapMode = WrapMode.ClampForever;

        if (addAttackEvents)
        {
            // Удар наносится в середине замаха, окно урона живёт до конца проводки.
            float startTime = Mathf.Clamp(copy.length * 0.34f, 0.02f, Mathf.Max(0.02f, copy.length - 0.1f));
            float endTime = Mathf.Clamp(copy.length * 0.72f, startTime + 0.02f, Mathf.Max(startTime + 0.02f, copy.length - 0.04f));

            AnimationUtility.SetAnimationEvents(copy, new[]
            {
                new AnimationEvent { functionName = "AnimationEvent_StartAttack", time = startTime },
                new AnimationEvent { functionName = "AnimationEvent_EndAttack", time = endTime }
            });
        }
        else
        {
            AnimationUtility.SetAnimationEvents(copy, new AnimationEvent[0]);
        }

        EditorUtility.SetDirty(copy);
        Debug.Log($"[CombatSetup] Клип {newName}: {copy.length:0.00} сек");
        return copy;
    }

    private static AnimationClip FindLongestClip(string fbxPath)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        AnimationClip best = null;

        foreach (UnityEngine.Object asset in assets)
        {
            AnimationClip clip = asset as AnimationClip;
            if (clip == null) continue;
            if (clip.name.StartsWith("__preview__", StringComparison.Ordinal)) continue;
            if (best == null || clip.length > best.length) best = clip;
        }

        return best;
    }

    // ==========================================================
    // КОНТРОЛЛЕР
    // ==========================================================

    private static AnimatorController BuildController(AttackClips clips)
    {
        if (clips.Idle == null || clips.Walk == null || clips.Run == null || clips.Death == null)
        {
            throw new Exception("Не найдены базовые клипы игрока. Сначала запустите Setup All.");
        }

        DeleteAssetIfExists(PlayerControllerPath);
        AssetDatabase.Refresh();

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(PlayerControllerPath);

        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("IsRunning", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("AttackLeft", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("AttackHeavy", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("AttackPolearm", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Death", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;

        AnimatorState idle = machine.AddState("Idle", new Vector3(300f, 0f, 0f));
        idle.motion = clips.Idle;

        AnimatorState walk = machine.AddState("Walk", new Vector3(560f, 0f, 0f));
        walk.motion = clips.Walk;

        AnimatorState run = machine.AddState("Run", new Vector3(820f, 0f, 0f));
        run.motion = clips.Run;

        AnimatorState attackRight = machine.AddState("AttackRight", new Vector3(560f, 140f, 0f));
        attackRight.motion = clips.Right;

        AnimatorState attackLeft = machine.AddState("AttackLeft", new Vector3(560f, 260f, 0f));
        attackLeft.motion = clips.Left;

        AnimatorState attackHeavy = machine.AddState("AttackHeavy", new Vector3(820f, 140f, 0f));
        attackHeavy.motion = clips.Heavy;

        AnimatorState attackPolearm = machine.AddState("AttackPolearm", new Vector3(820f, 260f, 0f));
        attackPolearm.motion = clips.Polearm;

        AnimatorState death = machine.AddState("Death", new Vector3(300f, 400f, 0f));
        death.motion = clips.Death;

        machine.defaultState = idle;

        // --- передвижение ---
        AnimatorStateTransition idleToWalk = idle.AddTransition(walk);
        idleToWalk.hasExitTime = false;
        idleToWalk.duration = 0.15f;
        idleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.12f, "Speed");
        idleToWalk.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRunning");

        AnimatorStateTransition idleToRun = idle.AddTransition(run);
        idleToRun.hasExitTime = false;
        idleToRun.duration = 0.12f;
        idleToRun.AddCondition(AnimatorConditionMode.Greater, 0.12f, "Speed");
        idleToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsRunning");

        AnimatorStateTransition walkToRun = walk.AddTransition(run);
        walkToRun.hasExitTime = false;
        walkToRun.duration = 0.1f;
        walkToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsRunning");

        AnimatorStateTransition runToWalk = run.AddTransition(walk);
        runToWalk.hasExitTime = false;
        runToWalk.duration = 0.1f;
        runToWalk.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRunning");

        AnimatorStateTransition walkToIdle = walk.AddTransition(idle);
        walkToIdle.hasExitTime = false;
        walkToIdle.duration = 0.15f;
        walkToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

        AnimatorStateTransition runToIdle = run.AddTransition(idle);
        runToIdle.hasExitTime = false;
        runToIdle.duration = 0.1f;
        runToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

        // --- удары ---
        AddAttackTransitions(machine, idle, attackRight, "Attack", 0.08f);
        AddAttackTransitions(machine, walk, attackRight, "Attack", 0.08f);
        AddAttackTransitions(machine, run, attackRight, "Attack", 0.08f);

        AddAttackTransitions(machine, idle, attackLeft, "AttackLeft", 0.08f);
        AddAttackTransitions(machine, walk, attackLeft, "AttackLeft", 0.08f);
        AddAttackTransitions(machine, run, attackLeft, "AttackLeft", 0.08f);

        AddAttackTransitions(machine, idle, attackHeavy, "AttackHeavy", 0.1f);
        AddAttackTransitions(machine, walk, attackHeavy, "AttackHeavy", 0.1f);
        AddAttackTransitions(machine, run, attackHeavy, "AttackHeavy", 0.1f);

        AddAttackTransitions(machine, idle, attackPolearm, "AttackPolearm", 0.1f);
        AddAttackTransitions(machine, walk, attackPolearm, "AttackPolearm", 0.1f);
        AddAttackTransitions(machine, run, attackPolearm, "AttackPolearm", 0.1f);

        AddBackToIdle(attackRight, idle);
        AddBackToIdle(attackLeft, idle);
        AddBackToIdle(attackHeavy, idle);
        AddBackToIdle(attackPolearm, idle);

        // --- смерть ---
        AnimatorStateTransition anyToDeath = machine.AddAnyStateTransition(death);
        anyToDeath.hasExitTime = false;
        anyToDeath.duration = 0.1f;
        anyToDeath.canTransitionToSelf = false;
        anyToDeath.AddCondition(AnimatorConditionMode.If, 0f, "Death");

        EditorUtility.SetDirty(controller);
        Debug.Log("[CombatSetup] Контроллер игрока пересобран: 4 разных удара.");
        return controller;
    }

    private static void AddAttackTransitions(AnimatorStateMachine machine, AnimatorState from, AnimatorState to, string trigger, float duration)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.duration = duration;
        transition.AddCondition(AnimatorConditionMode.If, 0f, trigger);
    }

    private static void AddBackToIdle(AnimatorState attack, AnimatorState idle)
    {
        AnimatorStateTransition back = attack.AddTransition(idle);
        back.hasExitTime = true;
        back.exitTime = 0.92f;
        back.duration = 0.1f;
    }

    // ==========================================================
    // ОРУЖИЕ
    // ==========================================================

    private static Material CreateWeaponMaterial()
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(WeaponMaterialPath);
        if (existing != null) return existing;

        Material source = null;
        string[] guids = AssetDatabase.FindAssets("HumanMeleeAnimations_Weapons t:Material");
        if (guids.Length > 0)
        {
            source = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) throw new Exception("Не найден шейдер URP Lit");

        Material material = new Material(urpLit);
        material.name = "Weapon_Melee";
        material.SetFloat("_Metallic", 0.85f);
        material.SetFloat("_Smoothness", 0.62f);

        if (source != null)
        {
            Texture mainTexture = null;
            if (source.HasProperty("_MainTex")) mainTexture = source.GetTexture("_MainTex");
            if (mainTexture == null && source.HasProperty("_BaseMap")) mainTexture = source.GetTexture("_BaseMap");
            if (mainTexture != null) material.SetTexture("_BaseMap", mainTexture);

            Color color = source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
            material.SetColor("_BaseColor", color);
        }

        AssetDatabase.CreateAsset(material, WeaponMaterialPath);
        Debug.Log("[CombatSetup] Материал оружия переведён на URP Lit.");
        return material;
    }

    private static GameObject ConvertWeaponPrefab(string sourcePath, string destinationPath, Material material)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(sourcePath);

        try
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                renderer.sharedMaterials = materials;
            }

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, destinationPath);
            Debug.Log("[CombatSetup] Оружие подготовлено: " + destinationPath);
            return saved;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ==========================================================
    // ЗОМБИ
    // ==========================================================

    private static void SetupZombieForce()
    {
        const string path = "Assets/scr/zomb/Zombie.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(path);

        try
        {
            EnemyHealth health = root.GetComponent<EnemyHealth>();
            if (health != null)
            {
                SerializedObject serialized = new SerializedObject(health);
                SerializedProperty force = serialized.FindProperty("explosionForce");
                if (force != null) force.floatValue = 42f;
                SerializedProperty stun = serialized.FindProperty("stunDuration");
                if (stun != null) stun.floatValue = 0.35f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log("[CombatSetup] Зомби: сила разлёта 42.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ==========================================================
    // СЦЕНА
    // ==========================================================

    private static void SetupScene(AnimatorController controller, GameObject sword, GameObject greatsword, GameObject polearm, GameObject warhammer)
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        PlayerController playerController = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
        if (playerController == null) throw new Exception("В сцене не найден PlayerController");

        GameObject player = playerController.gameObject;
        Animator animator = player.GetComponentInChildren<Animator>(true);
        if (animator == null) throw new Exception("У игрока не найден Animator");

        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        if (animator.gameObject.GetComponent<AnimationEventReceiver>() == null)
        {
            animator.gameObject.AddComponent<AnimationEventReceiver>();
        }

        PlayerAnimation playerAnimation = player.GetComponent<PlayerAnimation>();
        if (playerAnimation == null) playerAnimation = player.AddComponent<PlayerAnimation>();

        SerializedObject serializedAnimation = new SerializedObject(playerAnimation);
        serializedAnimation.FindProperty("animator").objectReferenceValue = animator;
        serializedAnimation.ApplyModifiedPropertiesWithoutUndo();

        // --- система оружия ---
        WeaponSystem weaponSystem = player.GetComponent<WeaponSystem>();
        if (weaponSystem == null) weaponSystem = player.AddComponent<WeaponSystem>();

        MeleeWeapon meleeWeapon = player.GetComponentInChildren<MeleeWeapon>(true);
        if (meleeWeapon == null) throw new Exception("У игрока не найдена зона урона MeleeWeapon");

        playerController.meleeWeapon = meleeWeapon;
        meleeWeapon.damage = 50f;
        meleeWeapon.hitRadius = 2.4f;
        meleeWeapon.attackArc = 160f;

        Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);

        SerializedObject serializedWeapon = new SerializedObject(weaponSystem);
        serializedWeapon.FindProperty("weaponSocket").objectReferenceValue = hand;
        serializedWeapon.FindProperty("meleeWeapon").objectReferenceValue = meleeWeapon;
        serializedWeapon.FindProperty("oldSwordName").stringValue = "Sword2";
        serializedWeapon.FindProperty("startingIndex").intValue = 0;

        SerializedProperty weapons = serializedWeapon.FindProperty("weapons");
        if (weapons == null) throw new Exception("У WeaponSystem нет поля weapons");

        weapons.arraySize = 5;

        SetWeapon(weapons.GetArrayElementAtIndex(0), "Меч", sword,
            50f, 2.4f, 0.55f, 160f, (int)PlayerAnimation.AttackStyle.OneHanded,
            new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0f, 90f), new Vector3(1f, 0.9f, 1f));

        SetWeapon(weapons.GetArrayElementAtIndex(1), "Двуручный меч", greatsword,
            95f, 2.9f, 1f, 200f, (int)PlayerAnimation.AttackStyle.TwoHanded,
            new Vector3(0f, 0.12f, 0f), new Vector3(0f, 0f, 90f), new Vector3(1f, 0.75f, 1f));

        SetWeapon(weapons.GetArrayElementAtIndex(2), "Копьё", polearm,
            70f, 3.4f, 0.8f, 130f, (int)PlayerAnimation.AttackStyle.Polearm,
            new Vector3(0f, 0.1f, 0f), new Vector3(0f, 0f, 90f), new Vector3(1f, 0.8f, 1f));

        SetWeapon(weapons.GetArrayElementAtIndex(3), "Боевой молот", warhammer,
            125f, 2.7f, 1.15f, 220f, (int)PlayerAnimation.AttackStyle.TwoHanded,
            new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0f, 90f), new Vector3(1f, 0.85f, 1f));

        SetBow(weapons.GetArrayElementAtIndex(4));

        serializedWeapon.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(weaponSystem);

        // --- камера от третьего лица ---
        CameraFollow cameraFollow = UnityEngine.Object.FindFirstObjectByType<CameraFollow>();
        if (cameraFollow != null)
        {
            SerializedObject serializedCamera = new SerializedObject(cameraFollow);
            serializedCamera.FindProperty("target").objectReferenceValue = player.transform;
            serializedCamera.FindProperty("distance").floatValue = 4.2f;
            serializedCamera.FindProperty("minDistance").floatValue = 1.8f;
            serializedCamera.FindProperty("maxDistance").floatValue = 7.5f;
            serializedCamera.FindProperty("pivotHeight").floatValue = 1.55f;
            serializedCamera.FindProperty("shoulderOffset").floatValue = 0.45f;
            serializedCamera.FindProperty("zoomStep").floatValue = 0.55f;
            serializedCamera.FindProperty("mouseSensitivity").floatValue = 2.8f;
            serializedCamera.FindProperty("startPitch").floatValue = 14f;
            serializedCamera.FindProperty("minPitch").floatValue = -12f;
            serializedCamera.FindProperty("maxPitch").floatValue = 62f;
            serializedCamera.FindProperty("pauseLookWhilePlacing").boolValue = true;
            serializedCamera.FindProperty("collisionRadius").floatValue = 0.28f;
            serializedCamera.FindProperty("minCollisionDistance").floatValue = 0.35f;
            serializedCamera.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cameraFollow);
            Debug.Log("[CombatSetup] Камера настроена от третьего лица.");
        }
        else
        {
            Debug.LogWarning("[CombatSetup] В сцене не найден CameraFollow");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        EditorUtility.SetDirty(playerController);
        EditorUtility.SetDirty(playerAnimation);

        Debug.Log("[CombatSetup] Сцена сохранена: " + ScenePath);
    }

    private static void SetWeapon(SerializedProperty element, string displayName, GameObject prefab,
        float damage, float radius, float cooldown, float arc, int style,
        Vector3 gripPosition, Vector3 gripEuler, Vector3 gripScale)
    {
        element.FindPropertyRelative("displayName").stringValue = displayName;
        element.FindPropertyRelative("modelPrefab").objectReferenceValue = prefab;
        element.FindPropertyRelative("modelKind").enumValueIndex =
            (int)WeaponSystem.WeaponModelKind.Prefab;
        element.FindPropertyRelative("ranged").boolValue = false;
        element.FindPropertyRelative("damage").floatValue = damage;
        element.FindPropertyRelative("hitRadius").floatValue = radius;
        element.FindPropertyRelative("attackCooldown").floatValue = cooldown;
        element.FindPropertyRelative("attackArc").floatValue = arc;
        element.FindPropertyRelative("attackStyle").enumValueIndex = style;
        element.FindPropertyRelative("gripLocalPosition").vector3Value = gripPosition;
        element.FindPropertyRelative("gripLocalEuler").vector3Value = gripEuler;
        element.FindPropertyRelative("gripRoll").floatValue = 90f;
        element.FindPropertyRelative("gripLocalScale").vector3Value = gripScale;
    }

    private static void SetBow(SerializedProperty element)
    {
        element.FindPropertyRelative("displayName").stringValue = "Лук";
        element.FindPropertyRelative("modelPrefab").objectReferenceValue = null;
        element.FindPropertyRelative("modelKind").enumValueIndex =
            (int)WeaponSystem.WeaponModelKind.ProceduralBow;
        element.FindPropertyRelative("damage").floatValue = 85f;
        element.FindPropertyRelative("hitRadius").floatValue = 2.4f;
        element.FindPropertyRelative("attackCooldown").floatValue = 0.72f;
        element.FindPropertyRelative("attackArc").floatValue = 360f;
        element.FindPropertyRelative("attackStyle").enumValueIndex =
            (int)PlayerAnimation.AttackStyle.Bow;
        element.FindPropertyRelative("damageType").enumValueIndex = (int)DamageType.Piercing;
        element.FindPropertyRelative("maxTargets").intValue = 1;
        element.FindPropertyRelative("spinAttack").boolValue = false;
        element.FindPropertyRelative("spinOnFinisher").boolValue = false;
        element.FindPropertyRelative("armorPierce").floatValue = 0.25f;
        element.FindPropertyRelative("shieldPierce").floatValue = 0.5f;
        element.FindPropertyRelative("comboResetWindow").floatValue = 1.8f;
        element.FindPropertyRelative("finisherDamageMultiplier").floatValue = 1.35f;
        element.FindPropertyRelative("ranged").boolValue = true;
        element.FindPropertyRelative("projectileSpeed").floatValue = 48f;
        element.FindPropertyRelative("projectileLifetime").floatValue = 4f;
        element.FindPropertyRelative("projectileGravity").floatValue = 0.12f;
        element.FindPropertyRelative("projectilesPerShot").intValue = 1;
        element.FindPropertyRelative("projectileSpread").floatValue = 0f;
        element.FindPropertyRelative("projectileArmorPierce").floatValue = 0.25f;
        element.FindPropertyRelative("gripLocalPosition").vector3Value = new Vector3(0f, 0.05f, 0.12f);
        element.FindPropertyRelative("gripLocalEuler").vector3Value = Vector3.zero;
        element.FindPropertyRelative("gripRoll").floatValue = 0f;
        element.FindPropertyRelative("gripLocalScale").vector3Value = Vector3.one;

        // Полный набор шагов, чтобы лук работал и после повторного запуска
        // CombatSetup без обязательного запуска CombatProgressionSetup.
        SerializedProperty combo = element.FindPropertyRelative("combo");
        combo.arraySize = 3;
        SetComboStep(combo.GetArrayElementAtIndex(0), "Combo1", "быстрый выстрел",
            1.00f, 1.00f, 1.00f, 0.90f, 1.00f);
        SetComboStep(combo.GetArrayElementAtIndex(1), "Combo2", "точный выстрел",
            1.05f, 1.00f, 1.00f, 0.95f, 0.90f);
        SetComboStep(combo.GetArrayElementAtIndex(2), "Combo3", "пробивающий финишер",
            1.30f, 1.00f, 1.00f, 1.05f, 1.00f);
    }

    private static void SetComboStep(SerializedProperty step, string trigger, string description,
        float damage, float radius, float arc, float stagger, float cooldown)
    {
        step.FindPropertyRelative("animationTrigger").stringValue = trigger;
        step.FindPropertyRelative("description").stringValue = description;
        step.FindPropertyRelative("damageMultiplier").floatValue = damage;
        step.FindPropertyRelative("radiusMultiplier").floatValue = radius;
        step.FindPropertyRelative("arcMultiplier").floatValue = arc;
        step.FindPropertyRelative("staggerMultiplier").floatValue = stagger;
        step.FindPropertyRelative("cooldownMultiplier").floatValue = cooldown;
    }

    // ==========================================================
    // УТИЛИТЫ
    // ==========================================================

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;

        string parent = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(parent)) return;

        parent = parent.Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);

        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static void DeleteAssetIfExists(string path)
    {
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
        {
            AssetDatabase.DeleteAsset(path);
        }
    }
}
