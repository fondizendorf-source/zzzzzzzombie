#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Запускает Play Mode автотест боя в batch-режиме.
/// Активируется только при наличии аргумента -combatSelfTest, поэтому
/// в обычной работе редактора ничего не делает. Состояние между
/// перезагрузками домена хранится в SessionState.
///
/// Пример запуска:
/// Unity.exe -batchMode -force-d3d11 -projectPath "..." -combatSelfTest -logFile "..."
/// </summary>
[InitializeOnLoad]
public static class CombatSelfTestLauncher
{
    private const string ScenePath = "Assets/Scenes/Main.unity";
    private const string RequestKey = "CombatSelfTest.Requested";
    private const string RunnerKey = "CombatSelfTest.RunnerAdded";
    private const string StartKey = "CombatSelfTest.PlayStartTime";
    private const string AttemptKey = "CombatSelfTest.LastAttemptTime";
    private const string AttemptsKey = "CombatSelfTest.AttemptCount";
    private const string QuitKey = "CombatSelfTest.Quitting";

    private const string FinishedKey = "CombatSelfTest.Finished";
    private const string FailKey = "CombatSelfTest.FailCount";
    private const string PassKey = "CombatSelfTest.PassCount";

    private const float TimeoutSeconds = 1200f;
    private const float RetryDelaySeconds = 10f;
    private const int MaxAttempts = 6;

    static CombatSelfTestLauncher()
    {
        if (!IsRequested()) return;

        if (SessionState.GetFloat(StartKey, 0f) <= 0f)
        {
            SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
        }

        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    /// <summary>Резервный вход через -executeMethod, если аргумент не передали.</summary>
    public static void Run()
    {
        SessionState.SetBool(RequestKey, true);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        Begin();
    }

    private static void Begin()
    {
        if (!IsRequested()) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

        float now = (float)EditorApplication.timeSinceStartup;

        SessionState.SetInt(AttemptsKey, SessionState.GetInt(AttemptsKey, 0) + 1);
        SessionState.SetFloat(AttemptKey, now);

        if (SessionState.GetFloat(StartKey, 0f) <= 0f)
        {
            SessionState.SetFloat(StartKey, now);
        }

        SessionState.SetBool(RunnerKey, false);
        SessionState.SetBool(QuitKey, false);
        SessionState.SetBool(FinishedKey, false);

        Debug.Log("[CombatSelfTest] Открываю сцену и вхожу в Play Mode: " + ScenePath);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void Tick()
    {
        if (!IsRequested())
        {
            EditorApplication.update -= Tick;
            return;
        }

        if (EditorApplication.isPlaying)
        {
            TickPlayMode();
            return;
        }

        // После выхода из Play Mode забираем результат и завершаем batch.
        if (SessionState.GetBool(QuitKey, false))
        {
            EditorApplication.update -= Tick;

            int fails = SessionState.GetInt(FailKey, 1);
            int passes = SessionState.GetInt(PassKey, 0);

            Debug.Log($"[CombatSelfTest] Завершение: {passes} passed, {fails} failed. " +
                      $"Exit code {(fails > 0 ? 1 : 0)}.");
            EditorApplication.Exit(fails > 0 ? 1 : 0);
            return;
        }

        if (SessionState.GetBool(FinishedKey, false))
        {
            // Отчёт готов, но Play Mode остановился раньше обработки выхода.
            EditorApplication.update -= Tick;

            int fails = SessionState.GetInt(FailKey, 1);
            int passes = SessionState.GetInt(PassKey, 0);

            Debug.Log($"[CombatSelfTest] Отчёт готов: {passes} passed, {fails} failed. " +
                      "Завершаю batch.");
            EditorApplication.Exit(fails > 0 ? 1 : 0);
            return;
        }

        float now = (float)EditorApplication.timeSinceStartup;
        float start = SessionState.GetFloat(StartKey, 0f);

        if (start > 0f && now - start > TimeoutSeconds)
        {
            Fail("тест не дошёл до Play Mode за " + TimeoutSeconds + " секунд");
            return;
        }

        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

        if (start <= 0f)
        {
            Begin();
            return;
        }

        float lastAttempt = SessionState.GetFloat(AttemptKey, 0f);
        if (now - lastAttempt < RetryDelaySeconds) return;

        int attempts = SessionState.GetInt(AttemptsKey, 0);
        if (attempts >= MaxAttempts)
        {
            Fail("Play Mode не запустился после " + attempts + " попыток");
            return;
        }

        // Запрос Play Mode мог потеряться из-за компиляции/перезагрузки домена
        // сразу после входа. Пробуем ещё раз, а не висим до таймаута.
        Debug.Log("[CombatSelfTest] Play Mode не стартовал, повторная попытка " +
                  (attempts + 1) + "/" + MaxAttempts);
        Begin();
    }

    private static void TickPlayMode()
    {
        if (SessionState.GetBool(FinishedKey, false))
        {
            if (!SessionState.GetBool(QuitKey, false))
            {
                SessionState.SetBool(QuitKey, true);

                int fails = SessionState.GetInt(FailKey, 1);
                int passes = SessionState.GetInt(PassKey, 0);
                Debug.Log($"[CombatSelfTest] Отчёт готов: {passes} passed, {fails} failed. " +
                          "Выхожу из Play Mode.");

                EditorApplication.isPlaying = false;
            }

            return;
        }

        if (SessionState.GetBool(RunnerKey, false))
        {
            // Раннер мог исчезнуть при перезагрузке домена — добавляем заново.
            if (GameObject.Find("CombatSelfTestRunner") == null)
            {
                SessionState.SetBool(RunnerKey, false);
            }
            else
            {
                float start = SessionState.GetFloat(StartKey, 0f);
                if (start > 0f &&
                    EditorApplication.timeSinceStartup - start > TimeoutSeconds)
                {
                    Debug.LogError("[CombatSelfTest] Таймаут: тест не записал результат за " +
                                   TimeoutSeconds + " секунд.");

                    SessionState.SetInt(FailKey, 1);
                    SessionState.SetInt(PassKey, 0);
                    SessionState.SetBool(FinishedKey, true);
                    SessionState.SetBool(QuitKey, true);

                    EditorApplication.isPlaying = false;
                }

                return;
            }
        }

        GameObject player = GameObject.FindWithTag("Player");
        if (player == null) return;

        GameObject holder = new GameObject("CombatSelfTestRunner");
        holder.AddComponent<CombatSelfTestRunner>();

        SessionState.SetBool(RunnerKey, true);

        if (SessionState.GetFloat(StartKey, 0f) <= 0f)
        {
            SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
        }

        Debug.Log("[CombatSelfTest] Тест добавлен, игрок: " + player.name);
    }

    private static void Fail(string reason)
    {
        Debug.LogError("[CombatSelfTest] " + reason);

        SessionState.SetInt(FailKey, 1);
        SessionState.SetInt(PassKey, 0);
        SessionState.SetBool(FinishedKey, true);
        SessionState.SetBool(QuitKey, true);

        EditorApplication.update -= Tick;
        EditorApplication.Exit(1);
    }

    private static bool IsRequested()
    {
        if (SessionState.GetBool(RequestKey, false)) return true;

        string[] args = Environment.GetCommandLineArgs();

        foreach (string arg in args)
        {
            if (string.Equals(arg, "-combatSelfTest", StringComparison.OrdinalIgnoreCase))
            {
                SessionState.SetBool(RequestKey, true);
                return true;
            }
        }

        return false;
    }
}
#endif
