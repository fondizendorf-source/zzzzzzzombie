using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Создаёт отдельные клипы двойного оружия из анимаций Kevin Iglesias
/// (Attack1H01_L / Attack1H01_R) и override-контроллер, который подменяет
/// только Combo1/2/3. Общий граф состояний и переходы остаются прежними.
/// </summary>
[InitializeOnLoad]
public static class DualWieldAnimationSetup
{
    private const string LeftAttackPath =
        "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/1H/HumanM@Attack1H01_L.fbx";
    private const string RightAttackPath =
        "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/1H/HumanM@Attack1H01_R.fbx";

    private const string ControllerPath = "Assets/scr/pla/Player_Combat_Controller.controller";
    private const string ClipDir = "Assets/Animations/Generated/Player";
    private const string ResourceDir = "Assets/Resources/DualWield";

    private const string Clip1Path = ClipDir + "/DualWield_1.anim";
    private const string Clip2Path = ClipDir + "/DualWield_2.anim";
    private const string Clip3Path = ClipDir + "/DualWield_3.anim";
    private const string OverridePath = ResourceDir + "/Weapon_DualWield.overrideController";

    static DualWieldAnimationSetup()
    {
        EditorApplication.delayCall += AutoSetup;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    /// <summary>
    /// Если домен перезагрузился при входе в Play Mode, автонастройка
    /// пропускается. Повторяем её после выхода, чтобы клипы не потерялись.
    /// </summary>
    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorApplication.delayCall += AutoSetup;
        }
    }

    private static void AutoSetup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += AutoSetup;
            return;
        }

        bool ready = AssetDatabase.LoadAssetAtPath<AnimationClip>(Clip1Path) != null &&
                     AssetDatabase.LoadAssetAtPath<AnimationClip>(Clip2Path) != null &&
                     AssetDatabase.LoadAssetAtPath<AnimationClip>(Clip3Path) != null &&
                     AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(OverridePath) != null;

        if (ready) return;

        Setup();
    }

    [MenuItem("Tools/Zombie Game/Setup Dual Wield Animation")]
    public static void Setup()
    {
        EnsureFolder("Assets/Animations");
        EnsureFolder("Assets/Animations/Generated");
        EnsureFolder(ClipDir);
        EnsureFolder("Assets/Resources");
        EnsureFolder(ResourceDir);

        // Первый удар — левый замах, второй — правый, третий — полный
        // завершающий левый удар (медленнее и тяжелее первых двух).
        AnimationClip clip1 = CreateRetimedClip(LeftAttackPath, "HumanM@Attack1H01_L",
            Clip1Path, 0.10f, 1f, 0.48f, 0.34f, 0.74f);
        AnimationClip clip2 = CreateRetimedClip(RightAttackPath, "HumanM@Attack1H01_R",
            Clip2Path, 0.08f, 1f, 0.52f, 0.32f, 0.72f);
        AnimationClip clip3 = CreateRetimedClip(LeftAttackPath, "HumanM@Attack1H01_L",
            Clip3Path, 0.02f, 1f, 0.58f, 0.30f, 0.76f);

        if (clip1 == null || clip2 == null || clip3 == null)
        {
            Debug.LogError("[DualWieldSetup] Не удалось создать клипы двойного оружия. " +
                           "Проверьте, что FBX Kevin Iglesias импортированы как Humanoid.");
            return;
        }

        AnimatorController controller =
            AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

        if (controller == null)
        {
            Debug.LogError("[DualWieldSetup] Не найден базовый контроллер: " + ControllerPath);
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(OverridePath) != null)
        {
            AssetDatabase.DeleteAsset(OverridePath);
        }

        AnimatorOverrideController dualWield = new AnimatorOverrideController(controller);
        dualWield.name = "Weapon_DualWield";

        List<KeyValuePair<AnimationClip, AnimationClip>> pairs =
            new List<KeyValuePair<AnimationClip, AnimationClip>>();
        dualWield.GetOverrides(pairs);

        int replaced = 0;
        for (int i = 0; i < pairs.Count; i++)
        {
            AnimationClip key = pairs[i].Key;
            if (key == null) continue;

            AnimationClip replacement = null;
            if (key.name == "Combo_Sword_1") replacement = clip1;
            else if (key.name == "Combo_Sword_2") replacement = clip2;
            else if (key.name == "Combo_Sword_3") replacement = clip3;

            if (replacement == null) continue;

            pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(key, replacement);
            replaced++;
        }

        if (replaced < 3)
        {
            Debug.LogWarning("[DualWieldSetup] Заменено клипов: " + replaced +
                             " из 3. Проверьте имена Combo_Sword_1/2/3 в контроллере.");
        }

        dualWield.ApplyOverrides(pairs);
        AssetDatabase.CreateAsset(dualWield, OverridePath);
        EditorUtility.SetDirty(dualWield);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[DualWieldSetup] Готово: отдельные клипы DualWield_1/2/3 и " +
                  OverridePath + ".");
    }

    private static AnimationClip CreateRetimedClip(string sourcePath, string sourceName,
        string targetPath, float startNormalized, float endNormalized, float targetLength,
        float eventStartNormalized, float eventEndNormalized)
    {
        AnimationClip source = FindClip(sourcePath, sourceName);
        if (source == null)
        {
            Debug.LogError("[DualWieldSetup] Не найден клип " + sourceName + " в " + sourcePath);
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

                float time = Mathf.Clamp((key.time - start) / span * targetLength,
                    0f, targetLength);
                keys.Add(new Keyframe(time, key.value,
                    key.inTangent / rate, key.outTangent / rate,
                    key.inWeight, key.outWeight));
            }

            if (keys.Count == 0) continue;

            AnimationUtility.SetEditorCurve(clip, binding,
                new AnimationCurve(keys.ToArray()));
            copied++;
        }

        EditorCurveBinding[] objectBindings =
            AnimationUtility.GetObjectReferenceCurveBindings(source);
        foreach (EditorCurveBinding binding in objectBindings)
        {
            ObjectReferenceKeyframe[] frames =
                AnimationUtility.GetObjectReferenceCurve(source, binding);
            if (frames == null || frames.Length == 0) continue;

            List<ObjectReferenceKeyframe> retimed = new List<ObjectReferenceKeyframe>();
            foreach (ObjectReferenceKeyframe frame in frames)
            {
                if (frame.time < start - 0.001f || frame.time > end + 0.001f) continue;

                float time = Mathf.Clamp((frame.time - start) / span * targetLength,
                    0f, targetLength);
                retimed.Add(new ObjectReferenceKeyframe { time = time, value = frame.value });
            }

            if (retimed.Count > 0)
            {
                AnimationUtility.SetObjectReferenceCurve(clip, binding, retimed.ToArray());
            }
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.loopBlend = false;
        settings.startTime = 0f;
        settings.stopTime = targetLength;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        float eventStart = Mathf.Clamp(targetLength * eventStartNormalized,
            0f, Mathf.Max(0f, targetLength - 0.03f));
        float eventEnd = Mathf.Clamp(targetLength * eventEndNormalized,
            eventStart + 0.01f, Mathf.Max(eventStart + 0.01f, targetLength - 0.01f));

        AnimationUtility.SetAnimationEvents(clip, new[]
        {
            new AnimationEvent
            {
                time = eventStart,
                functionName = "AnimationEvent_StartAttack"
            },
            new AnimationEvent
            {
                time = eventEnd,
                functionName = "AnimationEvent_EndAttack"
            }
        });

        EditorUtility.SetDirty(clip);
        Debug.Log("[DualWieldSetup] " + targetPath + ": " + targetLength.ToString("0.00") +
                  "s, кривых " + copied + ", удар " + eventStart.ToString("0.00") +
                  "s / " + eventEnd.ToString("0.00") + "s");

        return clip;
    }

    private static AnimationClip FindClip(string assetPath, string preferredName)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        AnimationClip fallback = null;

        foreach (Object asset in assets)
        {
            AnimationClip clip = asset as AnimationClip;
            if (clip == null) continue;
            if (clip.name.StartsWith("__preview__", System.StringComparison.Ordinal)) continue;

            if (clip.name == preferredName) return clip;
            if (fallback == null) fallback = clip;
        }

        return fallback;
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
}
