using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Выбирает роль после загрузки Main: WebGL-клиент с LAN_CLIENT, Windows-хост
/// (автоматически, если рядом есть webclient/index.html, или с аргументом -lan) либо обычная игра.
/// </summary>
public static class LanBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client)
        {
            LanClientRuntime.Setup();
            return;
        }

        if (!ShouldHost()) return;
        if (UnityEngine.Object.FindFirstObjectByType<LanHostRuntime>() != null) return;

        GameObject holder = new GameObject("LanHostRuntime");
        holder.AddComponent<LanHostRuntime>();
    }

    public static string GetArg(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }
        return null;
    }

    private static bool ShouldHost()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return false;
#else
        string[] args = Environment.GetCommandLineArgs();
        foreach (string arg in args)
        {
            if (string.Equals(arg, "-lan", StringComparison.OrdinalIgnoreCase)) return true;
        }
        if (Application.isEditor) return false;
        return File.Exists(Path.Combine(AppDirectory(), "webclient", "index.html"));
#endif
    }

#if !UNITY_WEBGL || UNITY_EDITOR
    private static string AppDirectory()
    {
        return Path.GetDirectoryName(Application.dataPath);
    }

    public static string ResolveWebRoot()
    {
        string[] candidates =
        {
            Path.Combine(AppDirectory(), "webclient"),
            Path.Combine(Directory.GetCurrentDirectory(), "Builds", "LanHost", "webclient"),
            Path.Combine(Directory.GetCurrentDirectory(), "Builds", "LanWebClient")
        };
        for (int i = 0; i < candidates.Length; i++)
        {
            if (File.Exists(Path.Combine(candidates[i], "index.html"))) return Path.GetFullPath(candidates[i]);
        }
        return Path.Combine(AppDirectory(), "webclient");
    }
#endif
}
