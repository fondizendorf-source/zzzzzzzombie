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

        private static void PrepareProject()
        {
            EnsureFolder("Assets/LAN");
            EnsureFolder("Assets/LAN/Scenes");
            EnsureFolder("Assets/LAN/Resources");
            EnsureFolder("Assets/LAN/Resources/LanMaterials");
            AssetDatabase.Refresh();
            SetupMaterials();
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
            Debug.Log("[LanBuild] Materials ready with shader " + shader.name);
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
