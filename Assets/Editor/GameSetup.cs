using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Автоматическая настройка игры: анимации зомби и игрока, модели всех построек,
/// арбалетная башня, система волн и ссылки в сцене.
/// Запуск: Unity -batchmode -quit -projectPath ... -executeMethod GameSetup.SetupAll
/// Или через меню Tools/Zombie Game/Setup All.
/// </summary>
public static class GameSetup
{
    private const string ScenePath = "Assets/Scenes/Main.unity";
    private const string ZombiePrefabPath = "Assets/scr/zomb/Zombie.prefab";
    private const string ZombieControllerPath = "Assets/scr/zomb/Zombie_Controller.controller";
    private const string PlayerControllerPath = "Assets/scr/pla/Player_Combat_Controller.controller";
    private const string ZombieModelPath = "Assets/3D Characters Zombie City Streets Lowpoly Pack - Lite/Models/Characters_Zombie_SuitMan_1.fbx";
    private const string PlayerModelPath = "Assets/Kevin Iglesias/Human Animations/Models/HumanM_Model.fbx";
    private const string MaleAnimationRoot = "Assets/Kevin Iglesias/Human Animations/Animations/Male/";

    private const string GeneratedRoot = "Assets/Animations/Generated";
    private const string ZombieAnimationDir = GeneratedRoot + "/Zombie";
    private const string PlayerAnimationDir = GeneratedRoot + "/Player";
    private const string MaterialDir = "Assets/gryadki/Materials";

    private const string WoodenTowerPrefabPath = "Assets/gryadki/WoodenTower.prefab";
    private const string StoneBarricadePrefabPath = "Assets/gryadki/StoneBarricade.prefab";
    private const string BallistaPrefabPath = "Assets/gryadki/Ballista.prefab";
    private const string SpikeTrapPrefabPath = "Assets/gryadki/SpikeTrap.prefab";
    private const string SawmillPrefabPath = "Assets/gryadki/Forest.prefab";
    private const string QuarryPrefabPath = "Assets/gryadki/stone.prefab";
    private const string BoltPrefabPath = "Assets/gryadki/Bolt.prefab";
    private const string CrossbowTurretPrefabPath = "Assets/gryadki/CrossbowTurret.prefab";
    private const string BalanceConfigPath = "Assets/Resources/GameBalanceConfig.asset";
    private const string ForestZoneName = "ForestZone";
    private const string RockyZoneName = "RockyZone";
    private const float ZoneRadius = 9f;

    private static MaterialPalette palette;

    private class AnimationSet
    {
        public AnimationClip Idle;
        public AnimationClip Walk;
        public AnimationClip Run;
        public AnimationClip Attack;
        public AnimationClip Hit;
        public AnimationClip Death;
    }

    private class MaterialPalette
    {
        public Material Wood;
        public Material DarkWood;
        public Material Roof;
        public Material Stone;
        public Material DarkStone;
        public Material LightStone;
        public Material Metal;
        public Material Field;
        public Material Leaf;
        public Material Glass;
    }

    private struct TurretParts
    {
        public Transform Head;
        public Transform Muzzle;
    }

    // ==========================================================
    // ТОЧКА ВХОДА
    // ==========================================================

    [MenuItem("Tools/Zombie Game/Setup All")]
    public static void SetupAll()
    {
        try
        {
            Debug.Log("[GameSetup] ===== СТАРТ НАСТРОЙКИ =====");

            EnsureFolders();
            palette = CreatePalette();

            AnimationSet zombieClips = BuildZombieClips();
            AnimationSet playerClips = BuildPlayerClips();

            AnimatorController zombieController = BuildZombieController(zombieClips);
            AnimatorController playerController = BuildPlayerController(playerClips);

            SetupZombiePrefab(zombieController);

            EnsureBalanceConfigAsset();
            SetupBuildingPrefabs();

            SetupScene(playerController);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[GameSetup] ===== ГОТОВО: все системы настроены =====");

            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            Debug.LogError("[GameSetup] ОШИБКА: " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else throw;
        }
    }

    /// <summary>
    /// Точечная настройка интеграции экономики и строительства в основной сцене:
    /// баланс-конфиг, 6 префабов построек, ссылки BuildManager и природные зоны.
    /// Не пересобирает анимации зомби/игрока. Batch:
    /// -executeMethod GameSetup.SetupEconomyIntegration
    /// </summary>
    [MenuItem("Tools/Zombie Game/Setup Economy Integration")]
    public static void SetupEconomyIntegration()
    {
        try
        {
            Debug.Log("[GameSetup] ===== СТАРТ: экономика и строительство =====");

            EnsureFolders();
            palette = CreatePalette();
            EnsureBalanceConfigAsset();
            SetupBuildingPrefabs();

            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            SetupBuildManagerInScene();
            SetupEconomyInScene();
            SetupBuildZonesInScene();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[GameSetup] ===== ГОТОВО: экономика и строительство настроены =====");

            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            Debug.LogError("[GameSetup] ОШИБКА: " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else throw;
        }
    }

    private static void EnsurePalette()
    {
        EnsureFolders();
        if (palette == null) palette = CreatePalette();
    }

    /// <summary>Создаёт или обновляет единый ассет баланса в Resources.</summary>
    public static GameBalanceConfig EnsureBalanceConfigAsset()
    {
        EnsureFolder("Assets/Resources");

        GameBalanceConfig asset =
            AssetDatabase.LoadAssetAtPath<GameBalanceConfig>(BalanceConfigPath);

        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<GameBalanceConfig>();
            asset.name = "GameBalanceConfig";
            asset.EnsureDefaults();
            AssetDatabase.CreateAsset(asset, BalanceConfigPath);
            Debug.Log("[GameSetup] Создан ассет баланса: " + BalanceConfigPath);
        }
        else
        {
            asset.EnsureDefaults();
            EditorUtility.SetDirty(asset);
        }

        AssetDatabase.SaveAssets();
        GameBalanceConfig.ResetCache();
        return asset;
    }

    /// <summary>Пересобирает болт и шесть префабов построек по конфигу баланса.</summary>
    private static void SetupBuildingPrefabs()
    {
        EnsurePalette();
        GameBalanceConfig.ResetCache();
        GameBalanceConfig config = GameBalanceConfig.Load();

        GameObject boltPrefab = CreateBoltPrefab();
        CreateWoodenTowerPrefab(boltPrefab, config);
        CreateStoneBarricadePrefab(config);
        CreateBallistaPrefab(boltPrefab, config);
        CreateSpikeTrapPrefab(config);
        RebuildSawmillPrefab(config);
        RebuildQuarryPrefab(config);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    // ==========================================================
    // ПАПКИ И МАТЕРИАЛЫ
    // ==========================================================

    private static void EnsureFolders()
    {
        EnsureFolder("Assets/Animations");
        EnsureFolder(GeneratedRoot);
        EnsureFolder(ZombieAnimationDir);
        EnsureFolder(PlayerAnimationDir);
        EnsureFolder("Assets/gryadki");
        EnsureFolder(MaterialDir);
        EnsureFolder("Assets/Editor");
        EnsureFolder("Assets/Resources");
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;

        string parent = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(parent)) return;

        parent = parent.Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);

        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static MaterialPalette CreatePalette()
    {
        MaterialPalette result = new MaterialPalette();

        result.Wood = GetOrCreateMaterial("Building_Wood", new Color(0.42f, 0.27f, 0.14f), 0f, 0.18f);
        result.DarkWood = GetOrCreateMaterial("Building_DarkWood", new Color(0.24f, 0.15f, 0.08f), 0f, 0.15f);
        result.Roof = GetOrCreateMaterial("Building_Roof", new Color(0.33f, 0.12f, 0.09f), 0f, 0.2f);
        result.Stone = GetOrCreateMaterial("Building_Stone", new Color(0.42f, 0.43f, 0.45f), 0f, 0.25f);
        result.DarkStone = GetOrCreateMaterial("Building_DarkStone", new Color(0.27f, 0.28f, 0.30f), 0f, 0.22f);
        result.LightStone = GetOrCreateMaterial("Building_LightStone", new Color(0.58f, 0.58f, 0.60f), 0f, 0.3f);
        result.Metal = GetOrCreateMaterial("Building_Metal", new Color(0.25f, 0.27f, 0.30f), 0.85f, 0.65f);
        result.Field = GetOrCreateMaterial("Building_Field", new Color(0.22f, 0.48f, 0.17f), 0f, 0.1f);
        result.Leaf = GetOrCreateMaterial("Building_Leaf", new Color(0.15f, 0.38f, 0.14f), 0f, 0.1f);
        result.Glass = GetOrCreateMaterial("Building_Glass", new Color(0.55f, 0.78f, 0.9f), 0.2f, 0.8f);

        return result;
    }

    private static Material GetOrCreateMaterial(string name, Color color, float metallic, float smoothness)
    {
        string path = MaterialDir + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

            material = new Material(shader);
            material.name = name;
            AssetDatabase.CreateAsset(material, path);
        }

        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);

        return material;
    }

    // ==========================================================
    // АНИМАЦИИ
    // ==========================================================

    private static AnimationSet BuildZombieClips()
    {
        string dir = ZombieAnimationDir;

        return new AnimationSet
        {
            Idle = CopyClip(MaleAnimationRoot + "Combat/HumanM@CombatIdle01.fbx", dir + "/Zombie_Idle.anim", "Zombie_Idle", true, false),
            Walk = CopyClip(MaleAnimationRoot + "Movement/Walk/HumanM@Walk01_Forward.fbx", dir + "/Zombie_Walk.anim", "Zombie_Walk", true, false),
            Run = CopyClip(MaleAnimationRoot + "Movement/Run/HumanM@Run01_Forward.fbx", dir + "/Zombie_Run.anim", "Zombie_Run", true, false),
            Attack = CopyClip(MaleAnimationRoot + "Combat/1H/HumanM@Attack1H01_R.fbx", dir + "/Zombie_Attack.anim", "Zombie_Attack", false, false),
            Hit = CopyClip(MaleAnimationRoot + "Combat/HumanM@CombatDamage01.fbx", dir + "/Zombie_Hit.anim", "Zombie_Hit", false, false),
            Death = CopyClip(MaleAnimationRoot + "Combat/HumanM@Death01.fbx", dir + "/Zombie_Death.anim", "Zombie_Death", false, false)
        };
    }

    private static AnimationSet BuildPlayerClips()
    {
        string dir = PlayerAnimationDir;

        return new AnimationSet
        {
            Idle = CopyClip(MaleAnimationRoot + "Combat/1H/HumanM@CombatIdle1H01.fbx", dir + "/Player_Idle.anim", "Player_Idle", true, false),
            Walk = CopyClip(MaleAnimationRoot + "Movement/Walk/HumanM@Walk01_Forward.fbx", dir + "/Player_Walk.anim", "Player_Walk", true, false),
            Run = CopyClip(MaleAnimationRoot + "Movement/Run/HumanM@Run01_Forward.fbx", dir + "/Player_Run.anim", "Player_Run", true, false),
            Attack = CopyClip(MaleAnimationRoot + "Combat/1H/HumanM@Attack1H01_R.fbx", dir + "/Player_Attack.anim", "Player_Attack", false, true),
            Hit = CopyClip(MaleAnimationRoot + "Combat/HumanM@CombatDamage01.fbx", dir + "/Player_Hit.anim", "Player_Hit", false, false),
            Death = CopyClip(MaleAnimationRoot + "Combat/HumanM@Death01.fbx", dir + "/Player_Death.anim", "Player_Death", false, false)
        };
    }

    private static AnimationClip CopyClip(string sourcePath, string destinationPath, string newName, bool loop, bool addAttackEvents)
    {
        AnimationClip source = FindLongestClip(sourcePath);

        if (source == null)
        {
            throw new Exception("Не найден AnimationClip в " + sourcePath);
        }

        if (AssetDatabase.LoadAssetAtPath<AnimationClip>(destinationPath) != null)
        {
            AssetDatabase.DeleteAsset(destinationPath);
            AssetDatabase.Refresh();
        }

        AnimationClip copy = UnityEngine.Object.Instantiate(source);
        copy.name = newName;

        AssetDatabase.CreateAsset(copy, destinationPath);

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(copy);
        settings.loopTime = loop;
        settings.loopBlend = loop;
        AnimationUtility.SetAnimationClipSettings(copy, settings);

        copy.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        if (addAttackEvents)
        {
            float startTime = Mathf.Clamp(copy.length * 0.32f, 0.02f, Mathf.Max(0.02f, copy.length - 0.08f));
            float endTime = Mathf.Clamp(copy.length * 0.62f, startTime + 0.02f, Mathf.Max(startTime + 0.02f, copy.length - 0.05f));

            AnimationEvent startEvent = new AnimationEvent
            {
                functionName = "AnimationEvent_StartAttack",
                time = startTime
            };

            AnimationEvent endEvent = new AnimationEvent
            {
                functionName = "AnimationEvent_EndAttack",
                time = endTime
            };

            AnimationUtility.SetAnimationEvents(copy, new[] { startEvent, endEvent });
        }
        else
        {
            AnimationUtility.SetAnimationEvents(copy, new AnimationEvent[0]);
        }

        EditorUtility.SetDirty(copy);

        Debug.Log($"[GameSetup] Анимация {newName}: {copy.length:0.00} сек, loop={loop}, события={addAttackEvents}");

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
    // КОНТРОЛЛЕРЫ АНИМАЦИИ
    // ==========================================================

    private static AnimatorController BuildZombieController(AnimationSet clips)
    {
        DeleteAssetIfExists(ZombieControllerPath);
        AssetDatabase.Refresh();

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ZombieControllerPath);

        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Death", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;

        AnimatorState idle = machine.AddState("Idle", new Vector3(300f, 0f, 0f));
        idle.motion = clips.Idle;

        AnimatorState walk = machine.AddState("Walk", new Vector3(550f, 0f, 0f));
        walk.motion = clips.Walk;

        AnimatorState run = machine.AddState("Run", new Vector3(800f, 0f, 0f));
        run.motion = clips.Run;

        AnimatorState attack = machine.AddState("Attack", new Vector3(550f, 120f, 0f));
        attack.motion = clips.Attack;

        AnimatorState hit = machine.AddState("Hit", new Vector3(300f, 240f, 0f));
        hit.motion = clips.Hit;

        AnimatorState death = machine.AddState("Death", new Vector3(800f, 240f, 0f));
        death.motion = clips.Death;

        machine.defaultState = idle;

        // Покой -> ходьба -> бег
        AnimatorStateTransition idleToWalk = idle.AddTransition(walk);
        idleToWalk.hasExitTime = false;
        idleToWalk.duration = 0.15f;
        idleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.12f, "Speed");

        AnimatorStateTransition walkToIdle = walk.AddTransition(idle);
        walkToIdle.hasExitTime = false;
        walkToIdle.duration = 0.15f;
        walkToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

        AnimatorStateTransition walkToRun = walk.AddTransition(run);
        walkToRun.hasExitTime = false;
        walkToRun.duration = 0.1f;
        walkToRun.AddCondition(AnimatorConditionMode.Greater, 0.65f, "Speed");

        AnimatorStateTransition runToWalk = run.AddTransition(walk);
        runToWalk.hasExitTime = false;
        runToWalk.duration = 0.1f;
        runToWalk.AddCondition(AnimatorConditionMode.Less, 0.55f, "Speed");

        AnimatorStateTransition runToIdle = run.AddTransition(idle);
        runToIdle.hasExitTime = false;
        runToIdle.duration = 0.1f;
        runToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

        // Атака из любого состояния передвижения
        AddTriggerAttack(idle, attack);
        AddTriggerAttack(walk, attack);
        AddTriggerAttack(run, attack);

        AnimatorStateTransition attackToIdle = attack.AddTransition(idle);
        attackToIdle.hasExitTime = true;
        attackToIdle.exitTime = 0.9f;
        attackToIdle.duration = 0.1f;

        // Получение урона и смерть — из любого состояния
        AnimatorStateTransition anyToHit = machine.AddAnyStateTransition(hit);
        anyToHit.hasExitTime = false;
        anyToHit.duration = 0.05f;
        anyToHit.canTransitionToSelf = false;
        anyToHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");

        AnimatorStateTransition hitToIdle = hit.AddTransition(idle);
        hitToIdle.hasExitTime = true;
        hitToIdle.exitTime = 0.9f;
        hitToIdle.duration = 0.1f;

        AnimatorStateTransition anyToDeath = machine.AddAnyStateTransition(death);
        anyToDeath.hasExitTime = false;
        anyToDeath.duration = 0.08f;
        anyToDeath.canTransitionToSelf = false;
        anyToDeath.AddCondition(AnimatorConditionMode.If, 0f, "Death");

        EditorUtility.SetDirty(controller);

        return controller;
    }

    private static AnimatorController BuildPlayerController(AnimationSet clips)
    {
        DeleteAssetIfExists(PlayerControllerPath);
        AssetDatabase.Refresh();

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(PlayerControllerPath);

        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("IsRunning", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Death", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;

        AnimatorState idle = machine.AddState("Idle", new Vector3(300f, 0f, 0f));
        idle.motion = clips.Idle;

        AnimatorState walk = machine.AddState("Walk", new Vector3(550f, 0f, 0f));
        walk.motion = clips.Walk;

        AnimatorState run = machine.AddState("Run", new Vector3(800f, 0f, 0f));
        run.motion = clips.Run;

        AnimatorState attack = machine.AddState("Attack", new Vector3(550f, 120f, 0f));
        attack.motion = clips.Attack;

        AnimatorState death = machine.AddState("Death", new Vector3(800f, 240f, 0f));
        death.motion = clips.Death;

        machine.defaultState = idle;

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

        AddTriggerAttack(idle, attack);
        AddTriggerAttack(walk, attack);
        AddTriggerAttack(run, attack);

        AnimatorStateTransition attackToIdle = attack.AddTransition(idle);
        attackToIdle.hasExitTime = true;
        attackToIdle.exitTime = 0.9f;
        attackToIdle.duration = 0.1f;

        AnimatorStateTransition anyToDeath = machine.AddAnyStateTransition(death);
        anyToDeath.hasExitTime = false;
        anyToDeath.duration = 0.1f;
        anyToDeath.canTransitionToSelf = false;
        anyToDeath.AddCondition(AnimatorConditionMode.If, 0f, "Death");

        EditorUtility.SetDirty(controller);

        return controller;
    }

    private static void AddTriggerAttack(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.duration = 0.1f;
        transition.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
    }

    // ==========================================================
    // ЗОМБИ
    // ==========================================================

    private static void SetupZombiePrefab(AnimatorController controller)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ZombiePrefabPath);

        try
        {
            root.layer = LayerMask.NameToLayer("Enemy");

            Animator animator = root.GetComponent<Animator>();
            if (animator == null) animator = root.AddComponent<Animator>();

            if (animator.avatar == null) animator.avatar = LoadAvatar(ZombieModelPath);

            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            NavMeshAgent agent = root.GetComponent<NavMeshAgent>();
            if (agent == null) agent = root.AddComponent<NavMeshAgent>();

            agent.speed = 3.2f;
            agent.angularSpeed = 720f;
            agent.acceleration = 22f;
            agent.stoppingDistance = 1.1f;
            agent.updateRotation = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            if (root.GetComponent<Collider>() == null)
            {
                CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();
                capsule.center = new Vector3(0f, 0.95f, 0f);
                capsule.height = 1.9f;
                capsule.radius = 0.42f;
            }

            ZombieAI ai = root.GetComponent<ZombieAI>();
            if (ai == null) ai = root.AddComponent<ZombieAI>();
            ai.damage = 5f;
            ai.attackRate = 1.5f;
            ai.attackDistance = 1.6f;

            EnemyHealth health = root.GetComponent<EnemyHealth>();
            if (health == null) health = root.AddComponent<EnemyHealth>();

            SetFloat(health, "maxHealth", 100f);
            SetFloat(health, "stunDuration", 0.55f);
            SetFloat(health, "deathAnimationDelay", 1.1f);

            ConvertMaterialsToUrp(root, "Zombie");

            PrefabUtility.SaveAsPrefabAsset(root, ZombiePrefabPath);
            Debug.Log("[GameSetup] Префаб зомби настроен: аниматор, ИИ, стан, здоровье.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static Avatar LoadAvatar(string fbxPath)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);

        foreach (UnityEngine.Object asset in assets)
        {
            Avatar avatar = asset as Avatar;
            if (avatar != null) return avatar;
        }

        return null;
    }

    // ==========================================================
    // МОДЕЛИ ПОСТРОЕК
    // ==========================================================

    private static void RebuildSawmillPrefab(GameBalanceConfig config)
    {
        RebuildProducerBuilding(
            SawmillPrefabPath,
            "Sawmill",
            BuildManager.BuildingType.Sawmill,
            new Vector3(4.6f, 3.2f, 4.6f),
            new Vector3(0f, 1.6f, 0.2f),
            BuildSawmillModel,
            "SawBlade",
            "SawHub",
            ResourceProducer.ResourceType.Wood,
            config);
    }

    private static void RebuildQuarryPrefab(GameBalanceConfig config)
    {
        RebuildProducerBuilding(
            QuarryPrefabPath,
            "Quarry",
            BuildManager.BuildingType.Quarry,
            new Vector3(4.8f, 3.0f, 4.8f),
            new Vector3(0f, 1.5f, 0f),
            BuildQuarryModel,
            "CraneWheel",
            "RockBig",
            ResourceProducer.ResourceType.Stone,
            config);
    }

    private static void RebuildProducerBuilding(
        string path,
        string objectName,
        BuildManager.BuildingType type,
        Vector3 colliderSize,
        Vector3 colliderCenter,
        Action<Transform, MaterialPalette> builder,
        string spinPartName,
        string pulsePartName,
        ResourceProducer.ResourceType resourceType,
        GameBalanceConfig config)
    {
        GameObject root = OpenOrCreateBuildingRoot(path, objectName, out bool loaded);
        try
        {
            ResetBuildingRoot(root, objectName);
            AddBoxCollider(root, colliderSize, colliderCenter);
            AddBuildingHealthComponent(root, type, config);

            GameObject model = CreateModelRoot(root);
            builder(model.transform, palette);

            ResourceProducer producer = root.GetComponent<ResourceProducer>();
            if (producer == null) producer = root.AddComponent<ResourceProducer>();

            SerializedObject serializedProducer = new SerializedObject(producer);
            SetPropertyInt(serializedProducer, "resourceToProduce", (int)resourceType);
            SetPropertyObject(serializedProducer, "spinPart",
                FindDeepChild(model.transform, spinPartName));
            SetPropertyObject(serializedProducer, "pulsePart",
                FindDeepChild(model.transform, pulsePartName));
            serializedProducer.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log("[GameSetup] Постройка настроена: " + objectName +
                      " (" + type + ", производство " + resourceType + ")");
        }
        finally
        {
            ClosePrefabRoot(root, loaded);
        }
    }

    private static void CreateWoodenTowerPrefab(GameObject boltPrefab, GameBalanceConfig config)
    {
        const string objectName = "WoodenTower";
        GameObject root = OpenOrCreateBuildingRoot(WoodenTowerPrefabPath, objectName, out bool loaded);
        try
        {
            ResetBuildingRoot(root, objectName);
            AddBoxCollider(root, new Vector3(1.8f, 3.9f, 1.8f), new Vector3(0f, 1.95f, 0f));
            AddBuildingHealthComponent(root, BuildManager.BuildingType.WoodenTower, config);

            GameObject model = CreateModelRoot(root);
            TurretParts parts = BuildWoodenTowerModel(model.transform, palette);
            AddTurretComponent(root, BuildManager.BuildingType.WoodenTower, parts, boltPrefab, config);

            PrefabUtility.SaveAsPrefabAsset(root, WoodenTowerPrefabPath);
            Debug.Log("[GameSetup] Создана деревянная башня.");
        }
        finally
        {
            ClosePrefabRoot(root, loaded);
        }
    }

    private static void CreateStoneBarricadePrefab(GameBalanceConfig config)
    {
        const string objectName = "StoneBarricade";
        GameObject root = OpenOrCreateBuildingRoot(StoneBarricadePrefabPath, objectName, out bool loaded);
        try
        {
            ResetBuildingRoot(root, objectName);
            AddBoxCollider(root, new Vector3(3.3f, 2.1f, 0.9f), new Vector3(0f, 1.05f, 0f));
            AddBuildingHealthComponent(root, BuildManager.BuildingType.StoneBarricade, config);

            GameObject model = CreateModelRoot(root);
            BuildStoneBarricadeModel(model.transform, palette);

            PrefabUtility.SaveAsPrefabAsset(root, StoneBarricadePrefabPath);
            Debug.Log("[GameSetup] Создана каменная баррикада.");
        }
        finally
        {
            ClosePrefabRoot(root, loaded);
        }
    }

    private static void CreateBallistaPrefab(GameObject boltPrefab, GameBalanceConfig config)
    {
        const string objectName = "Ballista";
        GameObject root = OpenOrCreateBuildingRoot(BallistaPrefabPath, objectName, out bool loaded);
        try
        {
            ResetBuildingRoot(root, objectName);
            AddBoxCollider(root, new Vector3(2.6f, 2.6f, 2.8f), new Vector3(0f, 1.3f, 0f));
            AddBuildingHealthComponent(root, BuildManager.BuildingType.Ballista, config);

            GameObject model = CreateModelRoot(root);
            TurretParts parts = BuildBallistaModel(model.transform, palette);
            AddTurretComponent(root, BuildManager.BuildingType.Ballista, parts, boltPrefab, config);

            PrefabUtility.SaveAsPrefabAsset(root, BallistaPrefabPath);
            Debug.Log("[GameSetup] Создана баллиста.");
        }
        finally
        {
            ClosePrefabRoot(root, loaded);
        }
    }

    private static void CreateSpikeTrapPrefab(GameBalanceConfig config)
    {
        const string objectName = "SpikeTrap";
        GameObject root = OpenOrCreateBuildingRoot(SpikeTrapPrefabPath, objectName, out bool loaded);
        try
        {
            ResetBuildingRoot(root, objectName);
            AddBoxCollider(root, new Vector3(2.6f, 0.24f, 2.6f), new Vector3(0f, 0.12f, 0f));
            BuildingHealth health =
                AddBuildingHealthComponent(root, BuildManager.BuildingType.SpikeTrap, config);
            SetBool(health, "blockNavMesh", false);

            GameObject model = CreateModelRoot(root);
            Transform spikesRoot = BuildSpikeTrapModel(model.transform, palette);

            SpikeTrap trap = root.GetComponent<SpikeTrap>();
            if (trap == null) trap = root.AddComponent<SpikeTrap>();

            SerializedObject serializedTrap = new SerializedObject(trap);
            SetPropertyObject(serializedTrap, "spikesRoot", spikesRoot);
            SetPropertyFloat(serializedTrap, "raisedHeight", 0.55f);
            SetPropertyFloat(serializedTrap, "raiseSpeed", 9f);
            serializedTrap.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, SpikeTrapPrefabPath);
            Debug.Log("[GameSetup] Созданы шипы.");
        }
        finally
        {
            ClosePrefabRoot(root, loaded);
        }
    }

    private static void AddTurretComponent(
        GameObject root,
        BuildManager.BuildingType type,
        TurretParts parts,
        GameObject boltPrefab,
        GameBalanceConfig config)
    {
        CrossbowTurret turret = root.GetComponent<CrossbowTurret>();
        if (turret == null) turret = root.AddComponent<CrossbowTurret>();

        GameBalanceConfig.BuildingBalance entry = config.GetBuilding(type);
        SerializedObject serializedTurret = new SerializedObject(turret);
        SetPropertyObject(serializedTurret, "head", parts.Head);
        SetPropertyObject(serializedTurret, "muzzle", parts.Muzzle);
        SetPropertyObject(serializedTurret, "boltPrefab", boltPrefab);
        SetPropertyFloat(serializedTurret, "range", entry.range);
        SetPropertyFloat(serializedTurret, "fireInterval", entry.fireInterval);
        SetPropertyFloat(serializedTurret, "damage", entry.damage);
        SetPropertyFloat(serializedTurret, "boltSpeed", entry.boltSpeed);
        SetPropertyFloat(serializedTurret, "rotationSpeed", entry.rotationSpeed);
        SetPropertyFloat(serializedTurret, "aimTolerance", entry.aimTolerance);
        serializedTurret.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject OpenOrCreateBuildingRoot(string path, string objectName, out bool loaded)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
        {
            loaded = true;
            return PrefabUtility.LoadPrefabContents(path);
        }

        loaded = false;
        return new GameObject(objectName);
    }

    private static void ClosePrefabRoot(GameObject root, bool loaded)
    {
        if (root == null) return;

        if (loaded) PrefabUtility.UnloadPrefabContents(root);
        else UnityEngine.Object.DestroyImmediate(root);
    }

    private static void ResetBuildingRoot(GameObject root, string objectName)
    {
        root.name = objectName;
        root.tag = "Building";
        root.layer = 0;
        root.transform.localScale = Vector3.one;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localPosition = Vector3.zero;

        CleanupBuildingRoot(root);

        RemoveComponent<BuildingHealth>(root);
        RemoveComponent<ResourceProducer>(root);
        RemoveComponent<CrossbowTurret>(root);
        RemoveComponent<SpikeTrap>(root);
        RemoveComponent<NavMeshObstacle>(root);
    }

    private static void RemoveComponent<T>(GameObject root) where T : Component
    {
        T[] components = root.GetComponents<T>();
        foreach (T component in components)
        {
            if (component != null) UnityEngine.Object.DestroyImmediate(component);
        }
    }

    private static void AddBoxCollider(GameObject root, Vector3 size, Vector3 center)
    {
        BoxCollider collider = root.AddComponent<BoxCollider>();
        collider.center = center;
        collider.size = size;
        collider.isTrigger = false;
    }

    private static BuildingHealth AddBuildingHealthComponent(
        GameObject root,
        BuildManager.BuildingType type,
        GameBalanceConfig config)
    {
        BuildingHealth buildingHealth = root.AddComponent<BuildingHealth>();
        SetInt(buildingHealth, "buildingType", (int)type);
        GameBalanceConfig.BuildingBalance entry = config.GetBuilding(type);
        SetBool(buildingHealth, "blockNavMesh", entry.blocksMovement);
        return buildingHealth;
    }

    private static GameObject CreateModelRoot(GameObject root)
    {
        GameObject model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        return model;
    }

    private static Transform FindDeepChild(Transform root, string childName)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            if (child != null && child.name == childName) return child;
        }
        return null;
    }

    private static void CleanupBuildingRoot(GameObject root)
    {
        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            UnityEngine.Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        }

        MeshFilter filter = root.GetComponent<MeshFilter>();
        if (filter != null) UnityEngine.Object.DestroyImmediate(filter);

        MeshRenderer renderer = root.GetComponent<MeshRenderer>();
        if (renderer != null) UnityEngine.Object.DestroyImmediate(renderer);

        Collider[] colliders = root.GetComponents<Collider>();
        foreach (Collider collider in colliders)
        {
            UnityEngine.Object.DestroyImmediate(collider);
        }
    }

    // ---------- модели ----------

    private static void BuildFarmModel(Transform model, MaterialPalette p)
    {
        Box(model, "Foundation", new Vector3(0f, 0.15f, 0f), new Vector3(3.8f, 0.3f, 3.2f), p.Stone);
        Box(model, "Walls", new Vector3(0f, 1.15f, 0f), new Vector3(3.4f, 1.7f, 2.8f), p.Wood);
        Box(model, "WallsDark", new Vector3(0f, 1.15f, 1.41f), new Vector3(3.4f, 1.7f, 0.06f), p.DarkWood);

        BoxRot(model, "RoofLeft", new Vector3(-0.88f, 2.3f, 0f), new Vector3(2.2f, 0.16f, 3.3f), p.Roof, Quaternion.Euler(0f, 0f, 32f));
        BoxRot(model, "RoofRight", new Vector3(0.88f, 2.3f, 0f), new Vector3(2.2f, 0.16f, 3.3f), p.Roof, Quaternion.Euler(0f, 0f, -32f));

        Box(model, "Door", new Vector3(0f, 0.85f, 1.46f), new Vector3(0.9f, 1.5f, 0.08f), p.DarkWood);
        Box(model, "DoorHandle", new Vector3(0.28f, 0.9f, 1.51f), new Vector3(0.1f, 0.1f, 0.06f), p.Metal);
        Box(model, "WindowLeft", new Vector3(-1.05f, 1.45f, 1.46f), new Vector3(0.65f, 0.55f, 0.08f), p.Glass);
        Box(model, "WindowRight", new Vector3(1.05f, 1.45f, 1.46f), new Vector3(0.65f, 0.55f, 0.08f), p.Glass);
        Box(model, "Chimney", new Vector3(1.15f, 2.5f, -0.7f), new Vector3(0.38f, 1.1f, 0.38f), p.DarkStone);

        for (int i = -1; i <= 1; i++)
        {
            Box(model, "FieldRow" + i, new Vector3(i * 1.1f, 0.06f, 1.95f), new Vector3(0.8f, 0.12f, 1.1f), p.Field);
            Box(model, "Crop" + i, new Vector3(i * 1.1f, 0.16f, 1.95f), new Vector3(0.45f, 0.2f, 0.7f), p.Leaf);
        }
    }

    private static void BuildSawmillModel(Transform model, MaterialPalette p)
    {
        Box(model, "Foundation", new Vector3(0f, 0.15f, 0f), new Vector3(4.2f, 0.3f, 3.6f), p.Stone);
        Box(model, "Shed", new Vector3(0f, 1.1f, -0.5f), new Vector3(3.3f, 1.7f, 2.4f), p.Wood);
        Box(model, "ShedDark", new Vector3(0f, 1.1f, 0.71f), new Vector3(3.3f, 1.7f, 0.06f), p.DarkWood);

        BoxRot(model, "Roof", new Vector3(0f, 2.15f, -0.35f), new Vector3(4.0f, 0.16f, 3.4f), p.Roof, Quaternion.Euler(7f, 0f, 0f));

        Box(model, "PostLeft", new Vector3(-1.75f, 1.1f, 1.25f), new Vector3(0.18f, 2.2f, 0.18f), p.DarkWood);
        Box(model, "PostRight", new Vector3(1.75f, 1.1f, 1.25f), new Vector3(0.18f, 2.2f, 0.18f), p.DarkWood);
        Box(model, "PostBeam", new Vector3(0f, 2.25f, 1.25f), new Vector3(3.7f, 0.18f, 0.18f), p.DarkWood);

        Cylinder(model, "Log1", new Vector3(0.8f, 0.28f, 1.55f), 0.25f, 3.0f, p.DarkWood, Quaternion.Euler(0f, 0f, 90f));
        Cylinder(model, "Log2", new Vector3(0.8f, 0.78f, 1.55f), 0.25f, 3.0f, p.Wood, Quaternion.Euler(0f, 0f, 90f));
        Cylinder(model, "Log3", new Vector3(0.8f, 1.28f, 1.55f), 0.25f, 3.0f, p.DarkWood, Quaternion.Euler(0f, 0f, 90f));

        // Вращающийся узел пилы: локальная ось Y направлена вдоль вала,
        // поэтому ResourceProducer крутит диск с зубьями вокруг своей оси.
        GameObject sawBlade = new GameObject("SawBlade");
        sawBlade.transform.SetParent(model, false);
        sawBlade.transform.localPosition = new Vector3(-1.2f, 1.3f, 0.05f);
        sawBlade.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

        Cylinder(sawBlade.transform, "Disc", Vector3.zero, 0.68f, 0.12f, p.Metal, Quaternion.identity);
        Cylinder(sawBlade.transform, "SawHub", Vector3.zero, 0.22f, 0.4f, p.DarkStone, Quaternion.identity);

        for (int i = 0; i < 6; i++)
        {
            float angle = i * 60f;
            Vector3 toothDir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            BoxRot(sawBlade.transform, "Tooth" + i, toothDir * 0.72f,
                new Vector3(0.16f, 0.14f, 0.12f), p.DarkStone, Quaternion.Euler(0f, angle, 0f));
        }

        Box(model, "Bench", new Vector3(-0.3f, 0.55f, 1.45f), new Vector3(1.5f, 0.16f, 0.5f), p.Wood);
    }

    private static void BuildQuarryModel(Transform model, MaterialPalette p)
    {
        Box(model, "PitFloor", new Vector3(0f, 0.08f, 0f), new Vector3(4.4f, 0.16f, 4.4f), p.DarkStone);

        BoxRot(model, "RockBig", new Vector3(0.1f, 0.7f, -0.2f), new Vector3(3.0f, 1.3f, 3.0f), p.Stone, Quaternion.Euler(0f, 18f, 0f));
        BoxRot(model, "RockSmall1", new Vector3(-1.6f, 0.45f, 1.2f), new Vector3(1.2f, 0.9f, 1.1f), p.LightStone, Quaternion.Euler(0f, -25f, 8f));
        BoxRot(model, "RockSmall2", new Vector3(1.7f, 0.5f, 1.25f), new Vector3(1.3f, 1.0f, 1.0f), p.DarkStone, Quaternion.Euler(0f, 35f, -6f));
        BoxRot(model, "RockSmall3", new Vector3(1.5f, 0.35f, -1.6f), new Vector3(1.1f, 0.7f, 1.2f), p.Stone, Quaternion.Euler(0f, -12f, 4f));

        Box(model, "Entrance", new Vector3(0f, 0.85f, -2.15f), new Vector3(1.4f, 1.5f, 0.25f), p.DarkStone);
        Box(model, "EntranceTop", new Vector3(0f, 1.65f, -2.1f), new Vector3(1.7f, 0.2f, 0.35f), p.Wood);
        Box(model, "EntranceLeft", new Vector3(-0.8f, 0.9f, -2.1f), new Vector3(0.2f, 1.8f, 0.35f), p.Wood);
        Box(model, "EntranceRight", new Vector3(0.8f, 0.9f, -2.1f), new Vector3(0.2f, 1.8f, 0.35f), p.Wood);

        Box(model, "CranePostLeft", new Vector3(-1.4f, 1.3f, 0.8f), new Vector3(0.18f, 2.6f, 0.18f), p.DarkWood);
        Box(model, "CranePostRight", new Vector3(1.4f, 1.3f, 0.8f), new Vector3(0.18f, 2.6f, 0.18f), p.DarkWood);
        Box(model, "CraneBeam", new Vector3(0f, 2.55f, 0.8f), new Vector3(3.2f, 0.18f, 0.18f), p.Wood);
        Box(model, "CraneRope", new Vector3(0f, 1.9f, 0.8f), new Vector3(0.04f, 1.3f, 0.04f), p.Metal);

        // Вертикальное колесо-ворот на балке: локальная ось Y горизонтальна,
        // поэтому вращение вокруг неё выглядит как вращение ворота.
        GameObject craneWheel = new GameObject("CraneWheel");
        craneWheel.transform.SetParent(model, false);
        craneWheel.transform.localPosition = new Vector3(0.95f, 2.12f, 0.8f);
        craneWheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        Box(craneWheel.transform, "SpokeA", Vector3.zero, new Vector3(0.12f, 0.16f, 1.0f), p.Wood);
        Box(craneWheel.transform, "SpokeB", Vector3.zero, new Vector3(1.0f, 0.16f, 0.12f), p.Wood);
        Cylinder(craneWheel.transform, "Hub", Vector3.zero, 0.16f, 0.24f, p.Metal, Quaternion.identity);

        for (int i = 0; i < 4; i++)
        {
            BoxRot(model, "Ore" + i, new Vector3(-0.9f + i * 0.6f, 0.18f, 1.85f), new Vector3(0.35f, 0.3f, 0.35f), p.DarkStone, Quaternion.Euler(0f, i * 23f, 0f));
        }
    }

    private static void BuildWoodBarricadeModel(Transform model, MaterialPalette p)
    {
        for (int i = -2; i <= 2; i++)
        {
            Cylinder(model, "Log" + i, new Vector3(i * 0.62f, 0.8f, 0f), 0.28f, 1.5f, i % 2 == 0 ? p.Wood : p.DarkWood, Quaternion.identity);
        }

        Box(model, "BeamLow", new Vector3(0f, 0.38f, 0.28f), new Vector3(3.1f, 0.16f, 0.12f), p.DarkWood);
        Box(model, "BeamHigh", new Vector3(0f, 1.2f, 0.28f), new Vector3(3.1f, 0.16f, 0.12f), p.DarkWood);
        BoxRot(model, "Brace", new Vector3(0f, 0.8f, -0.28f), new Vector3(3.0f, 0.14f, 0.12f), p.Wood, Quaternion.Euler(0f, 0f, 28f));

        Cylinder(model, "TipLeft", new Vector3(-1.35f, 1.28f, 0f), 0.18f, 0.55f, p.DarkWood, Quaternion.Euler(0f, 0f, 25f));
        Cylinder(model, "TipRight", new Vector3(1.35f, 1.28f, 0f), 0.18f, 0.55f, p.DarkWood, Quaternion.Euler(0f, 0f, -25f));
    }

    private static void BuildReinforcedBarricadeModel(Transform model, MaterialPalette p)
    {
        for (int i = -2; i <= 2; i++)
        {
            Cylinder(model, "Log" + i, new Vector3(i * 0.64f, 1.0f, 0f), 0.32f, 1.9f, i % 2 == 0 ? p.Wood : p.DarkWood, Quaternion.identity);
        }

        Box(model, "BandLow", new Vector3(0f, 0.35f, 0.32f), new Vector3(3.25f, 0.16f, 0.14f), p.Metal);
        Box(model, "BandMid", new Vector3(0f, 1.0f, 0.32f), new Vector3(3.25f, 0.16f, 0.14f), p.Metal);
        Box(model, "BandHigh", new Vector3(0f, 1.65f, 0.32f), new Vector3(3.25f, 0.16f, 0.14f), p.Metal);

        Box(model, "FootLeft", new Vector3(-1.15f, 0.15f, 0f), new Vector3(0.7f, 0.3f, 0.62f), p.Stone);
        Box(model, "FootRight", new Vector3(1.15f, 0.15f, 0f), new Vector3(0.7f, 0.3f, 0.62f), p.Stone);

        BoxRot(model, "BraceLeft", new Vector3(-0.7f, 0.9f, -0.34f), new Vector3(1.7f, 0.14f, 0.12f), p.DarkWood, Quaternion.Euler(0f, 0f, 35f));
        BoxRot(model, "BraceRight", new Vector3(0.7f, 0.9f, -0.34f), new Vector3(1.7f, 0.14f, 0.12f), p.DarkWood, Quaternion.Euler(0f, 0f, -35f));

        Cylinder(model, "TipLeft", new Vector3(-1.32f, 1.7f, 0f), 0.2f, 0.55f, p.Metal, Quaternion.Euler(0f, 0f, 25f));
        Cylinder(model, "TipRight", new Vector3(1.32f, 1.7f, 0f), 0.2f, 0.55f, p.Metal, Quaternion.Euler(0f, 0f, -25f));
    }

    private static void BuildStoneBarricadeModel(Transform model, MaterialPalette p)
    {
        Box(model, "Base", new Vector3(0f, 0.15f, 0f), new Vector3(3.2f, 0.3f, 0.85f), p.DarkStone);

        for (int row = 0; row < 4; row++)
        {
            int count = 4 - row;
            float y = 0.3f + row * 0.44f;
            float offset = (count - 1) * 0.42f;

            for (int i = 0; i < count; i++)
            {
                float x = -offset + i * 0.84f;
                Material material = (row + i) % 2 == 0 ? p.Stone : p.LightStone;
                BoxRot(model, $"Stone_{row}_{i}", new Vector3(x, y, 0f), new Vector3(0.8f, 0.42f, 0.7f), material, Quaternion.Euler(0f, (row + i) * 7f, 0f));
            }
        }

        Box(model, "BraceLeft", new Vector3(-1.55f, 0.9f, -0.2f), new Vector3(0.2f, 1.6f, 0.2f), p.DarkWood);
        Box(model, "BraceRight", new Vector3(1.55f, 0.9f, -0.2f), new Vector3(0.2f, 1.6f, 0.2f), p.DarkWood);
        Box(model, "BraceTop", new Vector3(0f, 1.7f, -0.2f), new Vector3(3.3f, 0.2f, 0.2f), p.DarkWood);

        Cylinder(model, "SpikeLeft", new Vector3(-1.35f, 2.0f, 0f), 0.12f, 0.55f, p.Metal, Quaternion.Euler(0f, 0f, 20f));
        Cylinder(model, "SpikeRight", new Vector3(1.35f, 2.0f, 0f), 0.12f, 0.55f, p.Metal, Quaternion.Euler(0f, 0f, -20f));
    }

    private static TurretParts BuildWoodenTowerModel(Transform model, MaterialPalette p)
    {
        Cylinder(model, "Base", new Vector3(0f, 0.12f, 0f), 0.95f, 0.24f, p.Stone, Quaternion.identity);

        for (int ix = -1; ix <= 1; ix += 2)
        {
            for (int iz = -1; iz <= 1; iz += 2)
            {
                Box(model, $"Leg_{ix}_{iz}", new Vector3(ix * 0.6f, 1.22f, iz * 0.6f),
                    new Vector3(0.18f, 2.2f, 0.18f), p.Wood);
            }
        }

        BoxRot(model, "BraceFrontA", new Vector3(0f, 1.2f, 0.62f), new Vector3(1.55f, 0.12f, 0.1f), p.DarkWood, Quaternion.Euler(0f, 0f, 35f));
        BoxRot(model, "BraceFrontB", new Vector3(0f, 1.2f, 0.62f), new Vector3(1.55f, 0.12f, 0.1f), p.DarkWood, Quaternion.Euler(0f, 0f, -35f));
        BoxRot(model, "BraceBackA", new Vector3(0f, 1.2f, -0.62f), new Vector3(1.55f, 0.12f, 0.1f), p.DarkWood, Quaternion.Euler(0f, 0f, 35f));
        BoxRot(model, "BraceBackB", new Vector3(0f, 1.2f, -0.62f), new Vector3(1.55f, 0.12f, 0.1f), p.DarkWood, Quaternion.Euler(0f, 0f, -35f));

        Box(model, "Platform", new Vector3(0f, 2.4f, 0f), new Vector3(1.8f, 0.16f, 1.8f), p.Wood);
        Box(model, "RailFront", new Vector3(0f, 2.68f, 0.86f), new Vector3(1.7f, 0.4f, 0.08f), p.DarkWood);
        Box(model, "RailBack", new Vector3(0f, 2.68f, -0.86f), new Vector3(1.7f, 0.4f, 0.08f), p.DarkWood);
        Box(model, "RailLeft", new Vector3(-0.86f, 2.68f, 0f), new Vector3(0.08f, 0.4f, 1.7f), p.DarkWood);
        Box(model, "RailRight", new Vector3(0.86f, 2.68f, 0f), new Vector3(0.08f, 0.4f, 1.7f), p.DarkWood);

        for (int ix = -1; ix <= 1; ix += 2)
        {
            for (int iz = -1; iz <= 1; iz += 2)
            {
                Box(model, $"RoofPost_{ix}_{iz}", new Vector3(ix * 0.78f, 3.3f, iz * 0.78f),
                    new Vector3(0.14f, 1.0f, 0.14f), p.DarkWood);
            }
        }

        BoxRot(model, "RoofLeft", new Vector3(-0.52f, 3.94f, 0f), new Vector3(1.3f, 0.16f, 2.15f), p.Roof, Quaternion.Euler(0f, 0f, 24f));
        BoxRot(model, "RoofRight", new Vector3(0.52f, 3.94f, 0f), new Vector3(1.3f, 0.16f, 2.15f), p.Roof, Quaternion.Euler(0f, 0f, -24f));
        Box(model, "RoofCap", new Vector3(0f, 4.3f, 0f), new Vector3(0.24f, 0.16f, 2.2f), p.DarkWood);

        return BuildCrossbowHead(model, new Vector3(0f, 2.82f, 0f), 1.05f, p, false);
    }

    private static TurretParts BuildBallistaModel(Transform model, MaterialPalette p)
    {
        Box(model, "Base", new Vector3(0f, 0.16f, 0f), new Vector3(2.1f, 0.32f, 2.3f), p.DarkStone);
        Box(model, "Deck", new Vector3(0f, 0.38f, 0f), new Vector3(1.8f, 0.14f, 1.9f), p.Wood);

        Cylinder(model, "WheelLeft", new Vector3(-1.18f, 0.45f, 0.35f), 0.45f, 0.22f, p.DarkWood, Quaternion.Euler(0f, 0f, 90f));
        Cylinder(model, "WheelRight", new Vector3(1.18f, 0.45f, 0.35f), 0.45f, 0.22f, p.DarkWood, Quaternion.Euler(0f, 0f, 90f));
        Box(model, "Axle", new Vector3(0f, 0.45f, 0.35f), new Vector3(2.4f, 0.12f, 0.12f), p.Metal);

        Box(model, "FramePostLeft", new Vector3(-0.62f, 0.95f, -0.25f), new Vector3(0.2f, 1.2f, 0.2f), p.DarkWood);
        Box(model, "FramePostRight", new Vector3(0.62f, 0.95f, -0.25f), new Vector3(0.2f, 1.2f, 0.2f), p.DarkWood);
        Box(model, "FrameBeam", new Vector3(0f, 1.45f, -0.25f), new Vector3(1.55f, 0.2f, 0.24f), p.Wood);
        BoxRot(model, "BraceLeft", new Vector3(-0.86f, 0.88f, -0.25f), new Vector3(1.25f, 0.14f, 0.14f), p.Wood, Quaternion.Euler(0f, 0f, -32f));
        BoxRot(model, "BraceRight", new Vector3(0.86f, 0.88f, -0.25f), new Vector3(1.25f, 0.14f, 0.14f), p.Wood, Quaternion.Euler(0f, 0f, 32f));

        return BuildCrossbowHead(model, new Vector3(0f, 1.72f, 0.1f), 1.45f, p, true);
    }

    private static TurretParts BuildCrossbowHead(
        Transform parent,
        Vector3 localPosition,
        float scale,
        MaterialPalette p,
        bool heavy)
    {
        Transform head = new GameObject("Head").transform;
        head.SetParent(parent, false);
        head.localPosition = localPosition;
        head.localRotation = Quaternion.identity;
        head.localScale = Vector3.one * scale;

        Box(head, "Body", new Vector3(0f, 0f, 0.15f), new Vector3(0.26f, 0.24f, 1.05f), p.DarkWood);
        Box(head, "Stock", new Vector3(0f, -0.02f, -0.55f), new Vector3(0.2f, 0.18f, 0.5f), p.Wood);
        Box(head, "Rail", new Vector3(0f, 0.08f, 0.35f), new Vector3(0.1f, 0.1f, 0.8f), p.Metal);

        if (heavy)
        {
            Box(head, "BoltChannel", new Vector3(0f, 0.15f, 0.42f), new Vector3(0.16f, 0.08f, 1.0f), p.Metal);
            BoxRot(head, "BowLeft", new Vector3(-0.72f, 0f, 0.42f), new Vector3(1.35f, 0.11f, 0.17f), p.Metal, Quaternion.Euler(0f, 17f, 0f));
            BoxRot(head, "BowRight", new Vector3(0.72f, 0f, 0.42f), new Vector3(1.35f, 0.11f, 0.17f), p.Metal, Quaternion.Euler(0f, -17f, 0f));
            Cylinder(head, "WinchLeft", new Vector3(-0.34f, -0.02f, -0.28f), 0.14f, 0.28f, p.DarkStone, Quaternion.Euler(0f, 0f, 90f));
            Cylinder(head, "WinchRight", new Vector3(0.34f, -0.02f, -0.28f), 0.14f, 0.28f, p.DarkStone, Quaternion.Euler(0f, 0f, 90f));
        }
        else
        {
            BoxRot(head, "BowLeft", new Vector3(-0.48f, 0f, 0.42f), new Vector3(0.9f, 0.08f, 0.13f), p.Metal, Quaternion.Euler(0f, 16f, 0f));
            BoxRot(head, "BowRight", new Vector3(0.48f, 0f, 0.42f), new Vector3(0.9f, 0.08f, 0.13f), p.Metal, Quaternion.Euler(0f, -16f, 0f));
        }

        Box(head, "BowGrip", new Vector3(0f, 0f, 0.18f), new Vector3(0.22f, 0.16f, 0.18f), p.Wood);

        Transform muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(head, false);
        muzzle.localPosition = new Vector3(0f, 0.02f, 0.9f);

        return new TurretParts { Head = head, Muzzle = muzzle };
    }

    private static Transform BuildSpikeTrapModel(Transform model, MaterialPalette p)
    {
        Box(model, "Frame", new Vector3(0f, 0.07f, 0f), new Vector3(2.8f, 0.14f, 2.8f), p.DarkWood);
        Box(model, "Plate", new Vector3(0f, 0.145f, 0f), new Vector3(2.4f, 0.03f, 2.4f), p.DarkStone);
        Box(model, "RimFront", new Vector3(0f, 0.1f, 1.36f), new Vector3(2.8f, 0.16f, 0.1f), p.Metal);
        Box(model, "RimBack", new Vector3(0f, 0.1f, -1.36f), new Vector3(2.8f, 0.16f, 0.1f), p.Metal);
        Box(model, "RimLeft", new Vector3(-1.36f, 0.1f, 0f), new Vector3(0.1f, 0.16f, 2.8f), p.Metal);
        Box(model, "RimRight", new Vector3(1.36f, 0.1f, 0f), new Vector3(0.1f, 0.16f, 2.8f), p.Metal);

        GameObject spikes = new GameObject("Spikes");
        spikes.transform.SetParent(model, false);
        spikes.transform.localPosition = new Vector3(0f, -0.5f, 0f);
        spikes.transform.localRotation = Quaternion.identity;

        int index = 0;
        for (int ix = -1; ix <= 1; ix++)
        {
            for (int iz = -1; iz <= 1; iz++)
            {
                if (ix == 0 && iz == 0) continue;
                Cylinder(spikes.transform, "Spike" + index++,
                    new Vector3(ix * 0.72f, 0.28f, iz * 0.72f),
                    0.09f, 0.56f, p.Metal, Quaternion.identity);
            }
        }

        Cylinder(spikes.transform, "SpikeCenter", new Vector3(0f, 0.28f, 0f),
            0.11f, 0.62f, p.LightStone, Quaternion.identity);

        return spikes.transform;
    }

    private static void CreateCrossbowTurretPrefab(GameObject boltPrefab)
    {
        GameObject root = new GameObject("CrossbowTurret");
        root.tag = "Building";
        root.layer = 0;

        BoxCollider collider = root.AddComponent<BoxCollider>();
        collider.center = new Vector3(0f, 1.1f, 0f);
        collider.size = new Vector3(1.8f, 2.2f, 1.8f);
        collider.isTrigger = false;

        BuildingHealth health = root.AddComponent<BuildingHealth>();
        SetFloat(health, "maxHealth", 180f);

        GameObject model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);

        TurretParts parts = BuildCrossbowTurretModel(model.transform, palette);

        CrossbowTurret turret = root.AddComponent<CrossbowTurret>();

        SerializedObject serializedTurret = new SerializedObject(turret);
        serializedTurret.FindProperty("head").objectReferenceValue = parts.Head;
        serializedTurret.FindProperty("muzzle").objectReferenceValue = parts.Muzzle;
        serializedTurret.FindProperty("boltPrefab").objectReferenceValue = boltPrefab;
        serializedTurret.FindProperty("range").floatValue = 20f;
        serializedTurret.FindProperty("fireInterval").floatValue = 1.05f;
        serializedTurret.FindProperty("damage").floatValue = 30f;
        serializedTurret.FindProperty("boltSpeed").floatValue = 28f;
        serializedTurret.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(root, CrossbowTurretPrefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        Debug.Log("[GameSetup] Создана арбалетная башня.");
    }

    private static TurretParts BuildCrossbowTurretModel(Transform model, MaterialPalette p)
    {
        Cylinder(model, "Base", new Vector3(0f, 0.15f, 0f), 0.8f, 0.3f, p.Stone, Quaternion.identity);
        Cylinder(model, "BaseTop", new Vector3(0f, 0.33f, 0f), 0.55f, 0.18f, p.DarkStone, Quaternion.identity);
        Box(model, "Post", new Vector3(0f, 0.85f, 0f), new Vector3(0.38f, 1.3f, 0.38f), p.Wood);
        Box(model, "Seat", new Vector3(0f, 1.3f, 0f), new Vector3(0.7f, 0.16f, 0.7f), p.DarkWood);

        Transform head = new GameObject("Head").transform;
        head.SetParent(model, false);
        head.localPosition = new Vector3(0f, 1.5f, 0f);
        head.localRotation = Quaternion.identity;

        Box(head, "Body", new Vector3(0f, 0f, 0.15f), new Vector3(0.26f, 0.24f, 1.05f), p.DarkWood);
        Box(head, "Stock", new Vector3(0f, -0.02f, -0.55f), new Vector3(0.2f, 0.18f, 0.5f), p.Wood);
        Box(head, "Rail", new Vector3(0f, 0.08f, 0.35f), new Vector3(0.1f, 0.1f, 0.8f), p.Metal);

        BoxRot(head, "BowLeft", new Vector3(-0.48f, 0f, 0.42f), new Vector3(0.9f, 0.08f, 0.13f), p.Metal, Quaternion.Euler(0f, 16f, 0f));
        BoxRot(head, "BowRight", new Vector3(0.48f, 0f, 0.42f), new Vector3(0.9f, 0.08f, 0.13f), p.Metal, Quaternion.Euler(0f, -16f, 0f));
        Box(head, "BowGrip", new Vector3(0f, 0f, 0.18f), new Vector3(0.22f, 0.16f, 0.18f), p.Wood);

        Transform muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(head, false);
        muzzle.localPosition = new Vector3(0f, 0.02f, 0.9f);

        return new TurretParts { Head = head, Muzzle = muzzle };
    }

    private static GameObject CreateBoltPrefab()
    {
        GameObject root = new GameObject("Bolt");
        root.layer = 0;

        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        visual.name = "Visual";
        visual.transform.SetParent(root.transform, false);
        visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        visual.transform.localScale = new Vector3(0.055f, 0.3f, 0.055f);

        Collider visualCollider = visual.GetComponent<Collider>();
        if (visualCollider != null) UnityEngine.Object.DestroyImmediate(visualCollider);

        visual.GetComponent<Renderer>().sharedMaterial = palette.Metal;

        root.AddComponent<Bolt>();

        GameObject boltAsset = PrefabUtility.SaveAsPrefabAsset(root, BoltPrefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        Debug.Log("[GameSetup] Создан болт для арбалета.");
        return boltAsset;
    }

    // ---------- примитивы ----------

    private static GameObject Box(Transform parent, string name, Vector3 localPosition, Vector3 size, Material material)
    {
        return BoxRot(parent, name, localPosition, size, material, Quaternion.identity);
    }

    private static GameObject BoxRot(Transform parent, string name, Vector3 localPosition, Vector3 size, Material material, Quaternion rotation)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = rotation;
        go.transform.localScale = size;

        Collider collider = go.GetComponent<Collider>();
        if (collider != null) UnityEngine.Object.DestroyImmediate(collider);

        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;

        return go;
    }

    private static GameObject Cylinder(Transform parent, string name, Vector3 localPosition, float radius, float height, Material material, Quaternion rotation)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = rotation;
        go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);

        Collider collider = go.GetComponent<Collider>();
        if (collider != null) UnityEngine.Object.DestroyImmediate(collider);

        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;

        return go;
    }

    // ==========================================================
    // СЦЕНА
    // ==========================================================

    private static void SetupScene(AnimatorController playerController)
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        SetupBuildManagerInScene();
        SetupEconomyInScene();
        SetupBuildZonesInScene();
        SetupPlayerInScene(playerController);
        SetupWaveManagerInScene();

        DisableOldSpawners();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log("[GameSetup] Сцена сохранена: " + ScenePath);
    }

    private static void SetupBuildManagerInScene()
    {
        BuildManager buildManager = UnityEngine.Object.FindFirstObjectByType<BuildManager>();
        if (buildManager == null)
        {
            throw new Exception("В сцене не найден BuildManager");
        }

        SerializedObject serialized = new SerializedObject(buildManager);

        AssignPrefab(serialized, "woodenTowerPrefab", WoodenTowerPrefabPath);
        AssignPrefab(serialized, "stoneBarricadePrefab", StoneBarricadePrefabPath);
        AssignPrefab(serialized, "ballistaPrefab", BallistaPrefabPath);
        AssignPrefab(serialized, "spikeTrapPrefab", SpikeTrapPrefabPath);
        AssignPrefab(serialized, "sawmillPrefab", SawmillPrefabPath);
        AssignPrefab(serialized, "quarryPrefab", QuarryPrefabPath);

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(buildManager);

        Debug.Log("[GameSetup] BuildManager: назначены префабы всех 6 построек.");
    }

    private static void AssignPrefab(SerializedObject serialized, string fieldName, string prefabPath)
    {
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            throw new Exception($"У BuildManager нет поля {fieldName}");
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            throw new Exception("Не найден префаб: " + prefabPath);
        }

        property.objectReferenceValue = prefab;
    }

    private static void SetupEconomyInScene()
    {
        EconomyManager economy = UnityEngine.Object.FindFirstObjectByType<EconomyManager>();
        if (economy == null)
        {
            GameObject holder = new GameObject("_EconomyManager ");
            economy = holder.AddComponent<EconomyManager>();
        }

        EditorUtility.SetDirty(economy);

        Debug.Log("[GameSetup] EconomyManager настроен: стартовые ресурсы, лимиты склада и " +
                  "цены берутся из GameBalanceConfig.");
    }

    // ==========================================================
    // ПРИРОДНЫЕ ЗОНЫ (ЛЕС / СКАЛЫ)
    // ==========================================================

    private static void SetupBuildZonesInScene()
    {
        EnsureBuildZoneObject(ForestZoneName, BuildZoneKind.Forest,
            new Vector3(-12f, 0.02f, 12f), ZoneRadius);
        EnsureBuildZoneObject(RockyZoneName, BuildZoneKind.Rocky,
            new Vector3(12f, 0.02f, 12f), ZoneRadius);

        Debug.Log("[GameSetup] Зоны строительства добавлены: лесная и скальная.");
    }

    private static void EnsureBuildZoneObject(
        string objectName,
        BuildZoneKind kind,
        Vector3 position,
        float radius)
    {
        BuildZone existing = null;
        BuildZone[] zones = UnityEngine.Object.FindObjectsByType<BuildZone>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (BuildZone candidate in zones)
        {
            if (candidate != null && candidate.Kind == kind)
            {
                existing = candidate;
                break;
            }
        }

        GameObject zoneObject = existing != null ? existing.gameObject : new GameObject(objectName);
        zoneObject.name = objectName;
        zoneObject.transform.position = position;
        zoneObject.transform.rotation = Quaternion.identity;
        zoneObject.transform.localScale = Vector3.one;

        BuildZone zone = zoneObject.GetComponent<BuildZone>();
        if (zone == null) zone = zoneObject.AddComponent<BuildZone>();

        SerializedObject serialized = new SerializedObject(zone);
        SerializedProperty kindProperty = serialized.FindProperty("kind");
        if (kindProperty != null) kindProperty.intValue = (int)kind;
        SerializedProperty radiusProperty = serialized.FindProperty("radius");
        if (radiusProperty != null) radiusProperty.floatValue = radius;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        BuildZoneDecor(zoneObject.transform, kind, radius);

        EditorUtility.SetDirty(zone);
        EditorUtility.SetDirty(zoneObject);
    }

    private static void BuildZoneDecor(Transform zoneTransform, BuildZoneKind kind, float radius)
    {
        Transform previous = zoneTransform.Find("Decor");
        if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);

        GameObject decor = new GameObject("Decor");
        decor.transform.SetParent(zoneTransform, false);
        decor.transform.localPosition = Vector3.zero;
        decor.transform.localRotation = Quaternion.identity;

        if (kind == BuildZoneKind.Forest)
        {
            const int treeCount = 18;
            for (int i = 0; i < treeCount; i++)
            {
                float angle = (i / (float)treeCount) * Mathf.PI * 2f + Mathf.Sin(i * 12.9898f) * 0.14f;
                float distance = radius + 1.6f + Mathf.Abs(Mathf.Sin(i * 4.1414f)) * 2.8f;
                Vector3 local = new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                float scale = 0.8f + Mathf.Abs(Mathf.Sin(i * 7.13f)) * 0.55f;

                GameObject tree = new GameObject("Tree" + i);
                tree.transform.SetParent(decor.transform, false);
                tree.transform.localPosition = local;
                tree.transform.localRotation = Quaternion.Euler(0f, i * 47f, 0f);
                tree.transform.localScale = Vector3.one * scale;

                Cylinder(tree.transform, "Trunk", new Vector3(0f, 0.7f, 0f), 0.16f, 1.4f, palette.DarkWood, Quaternion.identity);
                Cylinder(tree.transform, "CrownLow", new Vector3(0f, 1.55f, 0f), 0.85f, 0.85f, palette.Leaf, Quaternion.identity);
                Cylinder(tree.transform, "CrownMid", new Vector3(0f, 2.15f, 0f), 0.62f, 0.75f, palette.Leaf, Quaternion.identity);
                Cylinder(tree.transform, "CrownTop", new Vector3(0f, 2.68f, 0f), 0.38f, 0.68f, palette.Leaf, Quaternion.identity);
            }
        }
        else if (kind == BuildZoneKind.Rocky)
        {
            const int rockCount = 16;
            Material[] rockMaterials = { palette.Stone, palette.DarkStone, palette.LightStone };
            for (int i = 0; i < rockCount; i++)
            {
                float angle = (i / (float)rockCount) * Mathf.PI * 2f + Mathf.Cos(i * 9.731f) * 0.12f;
                float distance = radius + 1.5f + Mathf.Abs(Mathf.Cos(i * 3.371f)) * 2.6f;
                Vector3 local = new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                float size = 1.0f + Mathf.Abs(Mathf.Sin(i * 5.77f)) * 1.1f;

                GameObject rock = BoxRot(decor.transform, "Rock" + i,
                    local + Vector3.up * (size * 0.32f),
                    new Vector3(size * 1.25f, size * 0.85f, size),
                    rockMaterials[i % rockMaterials.Length],
                    Quaternion.Euler(Mathf.Sin(i * 2.1f) * 12f, i * 53f, Mathf.Cos(i * 1.7f) * 10f));
                rock.name = "Rock" + i;
            }
        }
    }

    private static void SetupPlayerInScene(AnimatorController playerController)
    {
        PlayerController playerControllerComponent = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
        if (playerControllerComponent == null)
        {
            throw new Exception("В сцене не найден PlayerController");
        }

        GameObject player = playerControllerComponent.gameObject;

        // Модель персонажа — дочерний объект с Animator
        Transform model = null;
        foreach (Transform child in player.transform)
        {
            if (child.GetComponentInChildren<Animator>(true) != null)
            {
                model = child;
                break;
            }
        }

        if (model == null)
        {
            throw new Exception("У игрока не найдена модель с Animator (HumanM_Model)");
        }

        model.gameObject.SetActive(true);

        Animator animator = model.GetComponentInChildren<Animator>(true);
        if (animator == null)
        {
            animator = model.gameObject.AddComponent<Animator>();
        }

        if (animator.avatar == null) animator.avatar = LoadAvatar(PlayerModelPath);

        animator.runtimeAnimatorController = playerController;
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

        // Прячем капсулу, оставляя её коллайдер и физику
        MeshRenderer capsuleRenderer = player.GetComponent<MeshRenderer>();
        if (capsuleRenderer != null) capsuleRenderer.enabled = false;

        // Настройки движения и атаки
        playerControllerComponent.moveSpeed = 6f;
        playerControllerComponent.runMultiplier = 1.65f;
        playerControllerComponent.attackCooldown = 0.8f;

        MeleeWeapon meleeWeapon = player.GetComponentInChildren<MeleeWeapon>(true);
        if (meleeWeapon != null)
        {
            playerControllerComponent.meleeWeapon = meleeWeapon;
            meleeWeapon.damage = 50f;
            meleeWeapon.hitRadius = 2.4f;

            Collider weaponCollider = meleeWeapon.GetComponent<Collider>();
            if (weaponCollider != null) weaponCollider.isTrigger = true;
        }
        else
        {
            Debug.LogWarning("[GameSetup] У игрока не найден MeleeWeapon (SwordZone). Удары не будут наносить урон.");
        }

        PlayerHealth playerHealth = player.GetComponent<PlayerHealth>();
        if (playerHealth != null)
        {
            playerHealth.maxHealth = 150;
            playerHealth.healthRegenRate = 0.4f;
            playerHealth.regenDelay = 6f;

            SerializedObject serializedHealth = new SerializedObject(playerHealth);
            SerializedProperty currentHealth = serializedHealth.FindProperty("currentHealth");
            if (currentHealth != null) currentHealth.intValue = 150;
            serializedHealth.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(playerHealth);
        }

        ConvertMaterialsToUrp(model.gameObject, "Player");

        EditorUtility.SetDirty(playerControllerComponent);
        EditorUtility.SetDirty(playerAnimation);
        if (meleeWeapon != null) EditorUtility.SetDirty(meleeWeapon);

        Debug.Log("[GameSetup] Игрок: модель " + model.name + ", анимации Idle/Walk/Run/Attack/Death, меч в руке.");
    }

    private static void SetupWaveManagerInScene()
    {
        WaveManager[] existing = UnityEngine.Object.FindObjectsByType<WaveManager>(FindObjectsSortMode.None);
        foreach (WaveManager manager in existing)
        {
            UnityEngine.Object.DestroyImmediate(manager.gameObject);
        }

        GameObject waveObject = new GameObject("WaveManager");
        WaveManager waveManager = waveObject.AddComponent<WaveManager>();

        GameObject zombiePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ZombiePrefabPath);
        if (zombiePrefab == null) throw new Exception("Не найден префаб зомби: " + ZombiePrefabPath);

        SerializedObject serialized = new SerializedObject(waveManager);
        SetObject(serialized, "zombiePrefab", zombiePrefab);
        SetObject(serialized, "bossPrefab", zombiePrefab);
        SetFloat(serialized, "firstWaveDelay", 15f);
        SetFloat(serialized, "timeBetweenWaves", 20f);
        SetFloat(serialized, "spawnInterval", 0.7f);
        SetInt(serialized, "baseZombieCount", 4);
        SetInt(serialized, "zombiesPerWave", 2);
        SetInt(serialized, "maxZombiesPerWave", 36);
        SetInt(serialized, "maxAlive", 22);
        SetFloat(serialized, "spawnRadiusMin", 17f);
        SetFloat(serialized, "spawnRadiusMax", 26f);
        SetFloat(serialized, "healthPerWave", 0.18f);
        SetFloat(serialized, "damagePerWave", 0.12f);
        SetInt(serialized, "bossEveryNWaves", 5);
        SetFloat(serialized, "bossHealthMultiplier", 5f);
        SetFloat(serialized, "bossDamageMultiplier", 2.2f);
        SetFloat(serialized, "bossScale", 1.7f);
        SetBool(serialized, "showHud", true);
        serialized.ApplyModifiedPropertiesWithoutUndo();

        Debug.Log("[GameSetup] WaveManager добавлен: волны, HUD, мини-босс каждые 5 волн.");
    }

    private static void DisableOldSpawners()
    {
        EnemySpawner spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawner>();
        if (spawner != null)
        {
            spawner.StopSpawning();
            spawner.enabled = false;
            EditorUtility.SetDirty(spawner);
            Debug.Log("[GameSetup] Старый EnemySpawner отключён (теперь волны).");
        }

        GridZoneSpawner zoneSpawner = UnityEngine.Object.FindFirstObjectByType<GridZoneSpawner>();
        if (zoneSpawner != null)
        {
            zoneSpawner.enabled = false;
            EditorUtility.SetDirty(zoneSpawner);
            Debug.Log("[GameSetup] Старый спавнер грядок отключён (строительство в любом месте).");
        }
    }

    // ==========================================================
    // МАТЕРИАЛЫ МОДЕЛЕЙ (URP)
    // ==========================================================

    private static void ConvertMaterialsToUrp(GameObject root, string prefix)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        Dictionary<Material, Material> converted = new Dictionary<Material, Material>();
        int created = 0;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue;

            Material[] materials = renderer.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < materials.Length; i++)
            {
                Material source = materials[i];

                if (source == null)
                {
                    materials[i] = GetOrCreateMaterial(prefix + "_Fallback", new Color(0.72f, 0.62f, 0.52f), 0f, 0.2f);
                    changed = true;
                    continue;
                }

                if (source.shader != null && source.shader.name.StartsWith("Universal Render Pipeline", StringComparison.Ordinal))
                {
                    continue;
                }

                Material replacement;
                if (!converted.TryGetValue(source, out replacement))
                {
                    replacement = new Material(urpLit);
                    replacement.name = prefix + "_" + SanitizeName(source.name);

                    Texture mainTexture = null;
                    if (source.HasProperty("_MainTex")) mainTexture = source.GetTexture("_MainTex");
                    if (mainTexture == null && source.HasProperty("_BaseMap")) mainTexture = source.GetTexture("_BaseMap");

                    if (mainTexture != null) replacement.SetTexture("_BaseMap", mainTexture);

                    Color color = source.color;
                    replacement.SetColor("_BaseColor", color);

                    string materialPath = MaterialDir + "/" + replacement.name + ".mat";
                    materialPath = AssetDatabase.GenerateUniqueAssetPath(materialPath);
                    AssetDatabase.CreateAsset(replacement, materialPath);

                    converted[source] = replacement;
                    created++;
                }

                materials[i] = replacement;
                changed = true;
            }

            if (changed) renderer.sharedMaterials = materials;
        }

        if (created > 0)
        {
            Debug.Log($"[GameSetup] Материалы {prefix}: конвертировано в URP {created} шт.");
        }
    }

    private static string SanitizeName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "Material";

        foreach (char c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }

        return name.Replace(' ', '_');
    }

    // ==========================================================
    // УТИЛИТЫ
    // ==========================================================

    private static void DeleteAssetIfExists(string path)
    {
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
        {
            AssetDatabase.DeleteAsset(path);
        }
    }

    private static void SetFloat(UnityEngine.Object target, string fieldName, float value)
    {
        SerializedObject serialized = new SerializedObject(target);
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            Debug.LogWarning($"[GameSetup] Поле {fieldName} не найдено у {target.GetType().Name}");
            return;
        }

        property.floatValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetInt(UnityEngine.Object target, string fieldName, int value)
    {
        SerializedObject serialized = new SerializedObject(target);
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            Debug.LogWarning($"[GameSetup] Поле {fieldName} не найдено у {target.GetType().Name}");
            return;
        }

        property.intValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetBool(UnityEngine.Object target, string fieldName, bool value)
    {
        SerializedObject serialized = new SerializedObject(target);
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            Debug.LogWarning($"[GameSetup] Поле {fieldName} не найдено у {target.GetType().Name}");
            return;
        }

        property.boolValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetPropertyInt(SerializedObject serialized, string fieldName, int value)
    {
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            throw new Exception("Не найдено поле " + fieldName +
                                " у " + serialized.targetObject.GetType().Name);
        }

        property.intValue = value;
    }

    private static void SetPropertyFloat(SerializedObject serialized, string fieldName, float value)
    {
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            throw new Exception("Не найдено поле " + fieldName +
                                " у " + serialized.targetObject.GetType().Name);
        }

        property.floatValue = value;
    }

    private static void SetPropertyObject(SerializedObject serialized, string fieldName, UnityEngine.Object value)
    {
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            throw new Exception("Не найдено поле " + fieldName +
                                " у " + serialized.targetObject.GetType().Name);
        }

        property.objectReferenceValue = value;
    }

    private static void SetFloat(SerializedObject serialized, string fieldName, float value)
    {
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            throw new Exception("Не найдено поле WaveManager." + fieldName);
        }

        property.floatValue = value;
    }

    private static void SetInt(SerializedObject serialized, string fieldName, int value)
    {
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            throw new Exception("Не найдено поле WaveManager." + fieldName);
        }

        property.intValue = value;
    }

    private static void SetBool(SerializedObject serialized, string fieldName, bool value)
    {
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            throw new Exception("Не найдено поле WaveManager." + fieldName);
        }

        property.boolValue = value;
    }

    private static void SetObject(SerializedObject serialized, string fieldName, UnityEngine.Object value)
    {
        SerializedProperty property = serialized.FindProperty(fieldName);
        if (property == null)
        {
            throw new Exception("Не найдено поле WaveManager." + fieldName);
        }

        property.objectReferenceValue = value;
    }
}
