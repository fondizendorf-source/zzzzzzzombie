using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Сборки LAN-кооператива для основной игры.
/// Хост: Windows-exe с теми же настройками, что и обычная Windows-сборка (без LAN_CLIENT).
/// Клиент: WebGL с define LAN_CLIENT и шаблоном LanClient, копируется в webclient рядом с exe.
/// Batch: -executeMethod BuildLanMain.BuildAll
/// </summary>
public static class BuildLanMain
{
    private const string WebClientDirName = "LanWebClient";
    private const string HostDirName = "LanHost";
    private const string HostExeName = "ZombieWavesLAN.exe";
    private const string LanTemplate = "PROJECT:LanClient";

    [MenuItem("Build/LAN/Compile Check")]
    public static void CompileOnly()
    {
        AssetDatabase.Refresh();
        Debug.Log("[BuildLanMain] Compile check OK");
    }

    [MenuItem("Build/LAN/Build WebGL Client")]
    public static void BuildWebGLClient()
    {
        string outDir = Path.Combine(ProjectRoot(), "Builds", WebClientDirName);
        BuildReport report = null;
        WebGLSettingsSnapshot saved = WebGLSettingsSnapshot.Capture();
        try
        {
            ApplyWebGLSettings();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);

            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = GetEnabledScenes(),
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
                extraScriptingDefines = new[] { "LAN_CLIENT" }
            };

            report = BuildPipeline.BuildPlayer(options);
        }
        finally
        {
            saved.Restore();
        }

        Debug.Log("[BuildLanMain] WebGL result=" + report.summary.result + " size=" + report.summary.totalSize +
                  " time=" + report.summary.totalTime);
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("LAN WebGL build failed: " + report.summary.result);
    }

    [MenuItem("Build/LAN/Build Windows Host + Copy Web Client")]
    public static void BuildHostAndCopy()
    {
        string hostDir = Path.Combine(ProjectRoot(), "Builds", HostDirName);
        string webSrc = Path.Combine(ProjectRoot(), "Builds", WebClientDirName);
        if (!File.Exists(Path.Combine(webSrc, "index.html")))
            throw new Exception("WebGL client build not found at " + webSrc + ". Run Build WebGL Client first.");

        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
        AssetDatabase.SaveAssets();

        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        if (Directory.Exists(hostDir)) Directory.Delete(hostDir, true);
        Directory.CreateDirectory(hostDir);

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = GetEnabledScenes(),
            locationPathName = Path.Combine(hostDir, HostExeName),
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log("[BuildLanMain] Host result=" + report.summary.result + " size=" + report.summary.totalSize +
                  " time=" + report.summary.totalTime);
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("LAN host build failed: " + report.summary.result);

        string webDst = Path.Combine(hostDir, "webclient");
        CopyDirectory(webSrc, webDst);
        Debug.Log("[BuildLanMain] Copied web client -> " + webDst);
    }

    [MenuItem("Build/LAN/Build All")]
    public static void BuildAll()
    {
        BuildWebGLClient();
        BuildHostAndCopy();
    }

    private static void ApplyWebGLSettings()
    {
        PlayerSettings.WebGL.template = LanTemplate;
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
    }

    private static string ProjectRoot()
    {
        return Path.GetDirectoryName(Application.dataPath);
    }

    private static string[] GetEnabledScenes()
    {
        List<string> scenes = new List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene.enabled) scenes.Add(scene.path);
        }
        if (scenes.Count == 0) throw new Exception("В Build Settings нет включённых сцен.");
        return scenes.ToArray();
    }

    private static void CopyDirectory(string source, string destination)
    {
        if (Directory.Exists(destination)) Directory.Delete(destination, true);
        Directory.CreateDirectory(destination);
        foreach (string dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            string rel = dir.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Directory.CreateDirectory(Path.Combine(destination, rel));
        }
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string rel = file.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            File.Copy(file, Path.Combine(destination, rel), true);
        }
    }

    private sealed class WebGLSettingsSnapshot
    {
        private string template;
        private WebGLCompressionFormat compression;
        private bool decompressionFallback;
        private bool dataCaching;
        private bool threads;
        private WebGLExceptionSupport exceptions;
        private bool hashes;
        private ScriptingImplementation backend;
        private ManagedStrippingLevel stripping;
        private Il2CppCompilerConfiguration il2cpp;

        public static WebGLSettingsSnapshot Capture()
        {
            return new WebGLSettingsSnapshot
            {
                template = PlayerSettings.WebGL.template,
                compression = PlayerSettings.WebGL.compressionFormat,
                decompressionFallback = PlayerSettings.WebGL.decompressionFallback,
                dataCaching = PlayerSettings.WebGL.dataCaching,
                threads = PlayerSettings.WebGL.threadsSupport,
                exceptions = PlayerSettings.WebGL.exceptionSupport,
                hashes = PlayerSettings.WebGL.nameFilesAsHashes,
                backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.WebGL),
                stripping = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.WebGL),
                il2cpp = PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL)
            };
        }

        public void Restore()
        {
            PlayerSettings.WebGL.template = template;
            PlayerSettings.WebGL.compressionFormat = compression;
            PlayerSettings.WebGL.decompressionFallback = decompressionFallback;
            PlayerSettings.WebGL.dataCaching = dataCaching;
            PlayerSettings.WebGL.threadsSupport = threads;
            PlayerSettings.WebGL.exceptionSupport = exceptions;
            PlayerSettings.WebGL.nameFilesAsHashes = hashes;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.WebGL, backend);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, stripping);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL, il2cpp);
            AssetDatabase.SaveAssets();
        }
    }
}
