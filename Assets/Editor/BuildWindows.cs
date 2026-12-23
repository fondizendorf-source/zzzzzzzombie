using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Сборка ПК-версии под Windows x64 и упаковка в zip для передачи на тест.
/// Меню: Build → Build Windows64.
/// Batch: Unity.exe -batchMode -quit -buildTarget Win64 -projectPath ...
///        -executeMethod BuildWindows.BuildWindows64 -logFile Logs\build_windows.log
/// </summary>
public static class BuildWindows
{
    private const string BuildFolderName = "Windows";
    private const string ArchiveName = "ZombieWaves-Windows.zip";
    private const string ExeName = "ZombieWaves.exe";

    /// <summary>
    /// Windows 11 по умолчанию выбирает Direct3D 12, который на старых
    /// интегрированных GPU (например, Intel HD Graphics 620) работает
    /// заметно медленнее Direct3D 11. Фиксируем D3D11 для Standalone-сборки.
    /// </summary>
    private static void ApplyStandaloneGraphicsApi()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
            new[] { GraphicsDeviceType.Direct3D11 });
        AssetDatabase.SaveAssets();

        GraphicsDeviceType[] apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
        Debug.Log("[BuildWindows] Graphics API (Standalone Windows64): " +
                  (apis != null && apis.Length > 0 ? apis[0].ToString() : "не задан"));
    }

    [MenuItem("Build/Build Windows64")]
    public static void BuildWindows64()
    {
        ApplyStandaloneGraphicsApi();

        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        string buildRoot = Path.Combine(projectRoot, "Builds");
        string buildDir = Path.Combine(buildRoot, BuildFolderName);
        string zipPath = Path.Combine(buildRoot, ArchiveName);

        if (!BuildPipeline.IsBuildTargetSupported(
                BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
        {
            Fail("Windows Build Support не установлен в Unity Hub.");
            return;
        }

        string[] scenes = GetEnabledScenes();
        if (scenes.Length == 0)
        {
            Fail("В Build Settings нет включённых сцен.");
            return;
        }

        if (Directory.Exists(buildDir)) Directory.Delete(buildDir, true);
        Directory.CreateDirectory(buildDir);

        Debug.Log("[BuildWindows] Scenes: " + string.Join(", ", scenes));
        Debug.Log("[BuildWindows] Output: " + buildDir);

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Path.Combine(buildDir, ExeName),
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result != BuildResult.Succeeded)
        {
            Fail("Сборка Windows не удалась: " + summary.result +
                 ", ошибок: " + summary.totalErrors);
            return;
        }

        string exePath = Path.Combine(buildDir, ExeName);
        string dataDir = Path.Combine(buildDir, "ZombieWaves_Data");
        if (!File.Exists(exePath) || !Directory.Exists(dataDir))
        {
            Fail("В сборке нет " + ExeName + " или папки ZombieWaves_Data.");
            return;
        }

        // Unity пишет отладочную информацию Burst рядом с игрой — она не нужна.
        foreach (string debugDir in Directory.GetDirectories(
                     buildDir, "*_BurstDebugInformation_DoNotShip",
                     SearchOption.TopDirectoryOnly))
        {
            Directory.Delete(debugDir, true);
        }

        long buildSize = GetDirectorySize(buildDir);
        Debug.Log("[BuildWindows] Размер сборки: " + FormatSize(buildSize));

        if (File.Exists(zipPath)) File.Delete(zipPath);
        ZipFile.CreateFromDirectory(
            buildDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, false);

        long zipSize = new FileInfo(zipPath).Length;
        Debug.Log("[BuildWindows] Архив: " + zipPath + " (" + FormatSize(zipSize) + ")");
        Debug.Log("[BuildWindows] Готово. Можно отправлять архив другу.");
    }

    private static string[] GetEnabledScenes()
    {
        EditorBuildSettingsScene[] all = EditorBuildSettings.scenes;
        int count = 0;
        foreach (EditorBuildSettingsScene scene in all)
        {
            if (scene.enabled && !string.IsNullOrEmpty(scene.path)) count++;
        }

        string[] scenes = new string[count];
        int index = 0;
        foreach (EditorBuildSettingsScene scene in all)
        {
            if (scene.enabled && !string.IsNullOrEmpty(scene.path)) scenes[index++] = scene.path;
        }
        return scenes;
    }

    private static long GetDirectorySize(string path)
    {
        long total = 0;
        foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
        {
            total += new FileInfo(file).Length;
        }
        return total;
    }

    private static string FormatSize(long bytes)
    {
        return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " МБ";
    }

    private static void Fail(string message)
    {
        Debug.LogError("[BuildWindows] " + message);
        if (Application.isBatchMode)
        {
            throw new BuildFailedException(message);
        }

        EditorUtility.DisplayDialog("Build Windows", message, "OK");
        throw new BuildFailedException(message);
    }
}
