using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LanPrototype
{
    public static class LanBuild
    {
        private const string ScenePath = "Assets/LAN/Scenes/LanPrototype.unity";
        private const string WebClientDirName = "LanWebClient";
        private const string HostDirName = "LanHost";
        private const string HostExeName = "LanHost.exe";

        [MenuItem("LAN Prototype/Build WebGL Client")]
        public static void BuildWebGL()
        {
            PrepareProject();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", WebClientDirName);
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
                // Отключает автозагрузку HUD/меню исходной игры в LAN-сцене.
                extraScriptingDefines = new[] { "LAN_PROTOTYPE" }
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log("[LanBuild] WebGL result=" + report.summary.result +
                      " size=" + report.summary.totalSize +
                      " time=" + report.summary.totalTime);
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("WebGL build failed: " + report.summary.result);
        }

        [MenuItem("LAN Prototype/Build Windows Host + Copy Web Client")]
        public static void BuildHostAndCopy()
        {
            PrepareProject();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            string hostDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", HostDirName);
            Directory.CreateDirectory(hostDir);
            string exePath = Path.Combine(hostDir, HostExeName);

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
                // Отключает автозагрузку HUD/меню исходной игры в LAN-сцене.
                extraScriptingDefines = new[] { "LAN_PROTOTYPE" }
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log("[LanBuild] Host result=" + report.summary.result +
                      " size=" + report.summary.totalSize +
                      " time=" + report.summary.totalTime);
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Host build failed: " + report.summary.result);

            string webSrc = Path.Combine(Directory.GetCurrentDirectory(), "Builds", WebClientDirName);
            string webDst = Path.Combine(hostDir, "webclient");
            if (!Directory.Exists(webSrc) || !File.Exists(Path.Combine(webSrc, "index.html")))
                throw new Exception("WebGL client build not found at " + webSrc + ". Run BuildWebGL first.");
            if (Directory.Exists(webDst)) Directory.Delete(webDst, true);
            CopyDirectory(webSrc, webDst);
            Debug.Log("[LanBuild] Copied web client -> " + webDst);
        }

        [MenuItem("LAN Prototype/Build All")]
        public static void BuildAll()
        {
            BuildWebGL();
            BuildHostAndCopy();
        }

        [MenuItem("LAN Prototype/Prepare Project (no build)")]
        public static void PrepareProjectOnly()
        {
            PrepareProject();
        }

        private static void PrepareProject()
        {
            EnsureFolder("Assets/LAN");
            EnsureFolder("Assets/LAN/Scenes");
            EnsureFolder("Assets/LAN/Resources");
            EnsureFolder("Assets/LAN/Resources/LanMaterials");
            EnsureFolder("Assets/LAN/Resources/LanPrefabs");
            EnsureFolder("Assets/LAN/Resources/LanAnim");
            AssetDatabase.Refresh();
            SetupMaterials();
            SetupVisualPrefabs();
            CreateScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.WebGL.template = "PROJECT:LanClient";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.nameFilesAsHashes = true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.WebGL, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL, Il2CppCompilerConfiguration.Release);
            AssetDatabase.SaveAssets();
            Debug.Log("[LanBuild] PrepareProject done; template=" + PlayerSettings.WebGL.template +
                      " compression=" + PlayerSettings.WebGL.compressionFormat);
        }

        private static void CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject go = new GameObject("LanBootstrap");
            go.AddComponent<LanBootstrap>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[LanBuild] Scene saved: " + ScenePath);
        }

        private static void SetupMaterials()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("[LanBuild] No suitable shader found for prototype materials");
                return;
            }
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Ground.mat", shader, new Color(0.22f, 0.38f, 0.20f, 1f));
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Cube.mat", shader, Color.white);
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Stone.mat", shader, new Color(0.40f, 0.43f, 0.47f, 1f));
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Wood.mat", shader, new Color(0.34f, 0.21f, 0.12f, 1f));
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Foliage.mat", shader, new Color(0.10f, 0.30f, 0.14f, 1f));
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Ember.mat", shader, new Color(1.00f, 0.52f, 0.10f, 1f));
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Blade.mat", shader, new Color(0.78f, 0.85f, 0.94f, 1f));
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Dark.mat", shader, new Color(0.10f, 0.11f, 0.13f, 1f));
            CreateOrUpdateMaterial("Assets/LAN/Resources/LanMaterials/Dirt.mat", shader, new Color(0.25f, 0.21f, 0.17f, 1f));
            Debug.Log("[LanBuild] Materials ready with shader " + shader.name);
        }

        /// <summary>
        /// Готовит LAN-префабы персонажей в Resources: модель рыцаря и зомби с оригинальными
        /// анимационными контроллерами. Сами скрипты исходной игры в LAN не используются.
        /// </summary>
        private static void SetupVisualPrefabs()
        {
            RuntimeAnimatorController playerCtrl = LoadOrCopyController(
                "Assets/scr/pla/Player_Combat_Controller.controller",
                "Assets/LAN/Resources/LanAnim/PlayerCombat.controller");
            RuntimeAnimatorController zombieCtrl = LoadOrCopyController(
                "Assets/scr/zomb/Zombie_Controller.controller",
                "Assets/LAN/Resources/LanAnim/Zombie.controller");

            CreateVisualPrefab(
                "Assets/Kevin Iglesias/Human Animations/Models/HumanM_Model.fbx",
                "Assets/LAN/Resources/LanPrefabs/LanPlayer.prefab",
                "LanPlayer",
                playerCtrl,
                false);
            CreateVisualPrefab(
                "Assets/3D Characters Zombie City Streets Lowpoly Pack - Lite/Prefabs/(P) Characters_Zombie_SuitMan_1.prefab",
                "Assets/LAN/Resources/LanPrefabs/LanZombie.prefab",
                "LanZombie",
                zombieCtrl,
                true);
        }

        private static RuntimeAnimatorController LoadOrCopyController(string sourcePath, string destPath)
        {
            RuntimeAnimatorController existing = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(destPath);
            if (existing != null) return existing;
            if (!AssetDatabase.CopyAsset(sourcePath, destPath))
            {
                Debug.LogWarning("[LanBuild] CopyAsset failed: " + sourcePath + " -> " + destPath);
                return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(sourcePath);
            }
            AssetDatabase.ImportAsset(destPath, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(destPath);
        }

        private static void CreateVisualPrefab(string sourcePath, string destPath, string prefabName,
            RuntimeAnimatorController controller, bool zombieTint)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null)
            {
                Debug.LogError("[LanBuild] Visual source not found: " + sourcePath);
                return;
            }
            GameObject temp = UnityEngine.Object.Instantiate(source);
            temp.name = prefabName;
            temp.transform.position = Vector3.zero;
            temp.transform.rotation = Quaternion.identity;
            temp.transform.localScale = Vector3.one;

            Animator[] animators = temp.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                Animator animator = animators[i];
                if (controller != null) animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            SkinnedMeshRenderer[] smrs = temp.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++) smrs[i].updateWhenOffscreen = true;

            // Убираем коллайдеры/скрипты, если они случайно оказались в визуальном источнике.
            Collider[] colliders = temp.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++) UnityEngine.Object.DestroyImmediate(colliders[i]);

            PrefabUtility.SaveAsPrefabAsset(temp, destPath);
            UnityEngine.Object.DestroyImmediate(temp);
            Debug.Log("[LanBuild] Visual prefab ready: " + destPath + " animators=" + animators.Length +
                      (zombieTint ? " (zombie)" : " (player)"));
        }

        private static void CreateOrUpdateMaterial(string path, Shader shader, Color color)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            EditorUtility.SetDirty(mat);
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string normalized = assetPath.Replace('\\', '/');
            int slash = normalized.LastIndexOf('/');
            if (slash > 0)
            {
                string parent = normalized.Substring(0, slash);
                EnsureFolder(parent);
                string name = normalized.Substring(slash + 1);
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                string rel = dir.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                Directory.CreateDirectory(Path.Combine(destination, rel));
            }
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string target = Path.Combine(destination, rel);
                string targetDir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(targetDir)) Directory.CreateDirectory(targetDir);
                File.Copy(file, target, true);
            }
        }
    }
}
