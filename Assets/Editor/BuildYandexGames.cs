using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Сборка WebGL для Яндекс Игр: шаблон YandexGames, отключённое сжатие,
/// архив с index.html в корне и проверка лимита 100 МБ.
/// ПК-версия собирается без символа YANDEX_MOBILE, мобильная — с ним,
/// в отдельную папку и отдельный архив.
/// Меню: Yandex Games → Build WebGL for Yandex / ... for Yandex Mobile.
/// Batch: Unity.exe -batchMode -quit -projectPath ... -executeMethod BuildYandexGames.Build
///        Unity.exe -batchMode -quit -projectPath ... -executeMethod BuildYandexGames.BuildMobile
/// </summary>
public static class BuildYandexGames
{
    private const string TemplateName = "PROJECT:YandexGames";
    private const string DesktopBuildFolderName = "YandexGames";
    private const string MobileBuildFolderName = "YandexGamesMobile";
    private const string ProductName = "ZombieWaves";
    private const string MobileDefine = "YANDEX_MOBILE";
    private const long SizeLimitBytes = 100L * 1024L * 1024L;
    private static readonly Regex SafeFileName = new Regex(@"^[A-Za-z0-9._\-/]+$");

    [MenuItem("Yandex Games/Build WebGL for Yandex")]
    public static void Build()
    {
        BuildInternal(false);
    }

    [MenuItem("Yandex Games/Build WebGL for Yandex Mobile")]
    public static void BuildMobile()
    {
        BuildInternal(true);
    }

    private static void BuildInternal(bool mobile)
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        string buildRoot = Path.Combine(projectRoot, "Builds");
        string buildDir = Path.Combine(buildRoot, mobile ? MobileBuildFolderName : DesktopBuildFolderName);
        string zipPath = Path.Combine(buildRoot, ProductName + (mobile
            ? "-YandexGames-Mobile.zip"
            : "-YandexGames.zip"));

        ConfigureProject();

        if (Directory.Exists(buildDir))
        {
            Directory.Delete(buildDir, true);
        }
        Directory.CreateDirectory(buildDir);

        string[] scenes = GetEnabledScenes();
        if (scenes.Length == 0)
        {
            Fail("В Build Settings нет включённых сцен.");
            return;
        }

        Debug.Log("[BuildYandexGames] Mode: " + (mobile ? "mobile" : "desktop"));
        Debug.Log("[BuildYandexGames] Scenes: " + string.Join(", ", scenes));
        Debug.Log("[BuildYandexGames] Output: " + buildDir);

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = buildDir,
            target = BuildTarget.WebGL,
            targetGroup = BuildTargetGroup.WebGL,
            options = BuildOptions.None,
            // YANDEX_MOBILE действует только на эту сборку и не остаётся
            // в ProjectSettings: ПК-версия всегда собирается без него.
            extraScriptingDefines = mobile ? new[] { MobileDefine } : Array.Empty<string>(),
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result != BuildResult.Succeeded)
        {
            Fail("Сборка WebGL не удалась: " + summary.result + ", ошибок: " + summary.totalErrors);
            return;
        }

        string indexPath = Path.Combine(buildDir, "index.html");
        if (!File.Exists(indexPath))
        {
            Fail("В сборке нет index.html — проверьте WebGL-шаблон " + TemplateName);
            return;
        }

        // Unity writes Burst debug information next to the player. It is not
        // needed at runtime and only inflates the Yandex archive.
        foreach (string debugDir in Directory.GetDirectories(
                     buildDir, "*_BurstDebugInformation_DoNotShip", SearchOption.TopDirectoryOnly))
        {
            Directory.Delete(debugDir, true);
        }

        ValidateOutput(buildDir);

        long uncompressed = GetDirectorySize(buildDir);
        Debug.Log("[BuildYandexGames] Uncompressed size: " + FormatSize(uncompressed));

        if (uncompressed > SizeLimitBytes)
        {
            Fail("Распакованная сборка больше 100 МБ (" + FormatSize(uncompressed) +
                 "). Уменьшите текстуры/аудио или включите сильнее сжатие.");
            return;
        }

        if (File.Exists(zipPath)) File.Delete(zipPath);
        ZipFile.CreateFromDirectory(buildDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, false);

        long zipSize = new FileInfo(zipPath).Length;
        Debug.Log("[BuildYandexGames] Archive: " + zipPath + " (" + FormatSize(zipSize) + ")");

        if (zipSize > SizeLimitBytes)
        {
            Fail("Архив больше 100 МБ (" + FormatSize(zipSize) + "). Уменьшите размер сборки.");
            return;
        }

        Debug.Log("[BuildYandexGames] Готово. Загрузите zip в консоль Яндекс Игр: index.html должен быть в корне архива.");
    }

    /// <summary>Batch-mode проверка компиляции без запуска сборки.</summary>
    public static void CompileOnly()
    {
        Debug.Log("[BuildYandexGames] Compile OK");
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    [MenuItem("Yandex Games/Open Build Folder")]
    public static void OpenBuildFolder()
    {
        OpenFolder(DesktopBuildFolderName, "Build WebGL for Yandex");
    }

    [MenuItem("Yandex Games/Open Mobile Build Folder")]
    public static void OpenMobileBuildFolder()
    {
        OpenFolder(MobileBuildFolderName, "Build WebGL for Yandex Mobile");
    }

    private static void OpenFolder(string folderName, string menuName)
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        string buildDir = Path.Combine(projectRoot, "Builds", folderName);
        if (Directory.Exists(buildDir)) EditorUtility.RevealInFinder(buildDir);
        else EditorUtility.DisplayDialog("Yandex Games", "Сначала соберите игру: Yandex Games → " + menuName + ".", "OK");
    }

    private static void ConfigureProject()
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
        {
            Fail("WebGL Build Support не установлен в Unity Hub.");
            return;
        }

        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);

        PlayerSettings.companyName = ProductName;
        PlayerSettings.productName = ProductName;
        PlayerSettings.runInBackground = true;
        PlayerSettings.defaultWebScreenWidth = 1920;
        PlayerSettings.defaultWebScreenHeight = 1080;

        PlayerSettings.WebGL.template = TemplateName;
        // Yandex Games serves files without Content-Encoding, so gzip/brotli
        // builds fail to load. Compression must be Disabled.
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.threadsSupport = false;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        // Hashed names are ASCII-only and safe for the Yandex CDN.
        PlayerSettings.WebGL.nameFilesAsHashes = true;

        PlayerSettings.SetScriptingBackend(NamedBuildTarget.WebGL, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
        PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.WebGL, Il2CppCompilerConfiguration.Release);

        AssetDatabase.SaveAssets();
    }

    private static void ValidateOutput(string buildDir)
    {
        var badNames = new List<string>();
        var compressed = new List<string>();

        foreach (string file in Directory.GetFiles(buildDir, "*", SearchOption.AllDirectories))
        {
            string relative = file.Substring(buildDir.Length + 1).Replace('\\', '/');
            if (!SafeFileName.IsMatch(relative)) badNames.Add(relative);
            if (relative.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ||
                relative.EndsWith(".br", StringComparison.OrdinalIgnoreCase))
            {
                compressed.Add(relative);
            }
        }

        if (badNames.Count > 0)
        {
            Fail("В сборке есть имена файлов с пробелами или не-ASCII символами: " +
                 string.Join(", ", badNames.GetRange(0, Math.Min(5, badNames.Count))));
            return;
        }

        if (compressed.Count > 0)
        {
            Fail("В сборке остались сжатые файлы (.gz/.br): " +
                 string.Join(", ", compressed.GetRange(0, Math.Min(5, compressed.Count))) +
                 ". Отключите Compression Format в Player Settings → Publishing Settings.");
        }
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
        Debug.LogError("[BuildYandexGames] " + message);
        if (Application.isBatchMode)
        {
            throw new BuildFailedException(message);
        }

        EditorUtility.DisplayDialog("Yandex Games", message, "OK");
        throw new BuildFailedException(message);
    }
}
