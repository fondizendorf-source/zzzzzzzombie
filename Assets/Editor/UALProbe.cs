using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Проверка импорта CC0-библиотеки Quaternius Universal Animation Library:
/// можно ли использовать клипы как Humanoid на модели Kevin Iglesias.
/// </summary>
public static class UALProbe
{
    private const string FbxPath = "Assets/ThirdParty/UniversalAnimationLibrary/UAL1_Standard.fbx";

    [MenuItem("Tools/Zombie Game/Probe UAL Animations")]
    public static void Probe()
    {
        ModelImporter importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError("[UAL] Не найден импортер: " + FbxPath);
            return;
        }

        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.importAnimation = true;
        importer.importBlendShapes = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.SaveAndReimport();

        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(FbxPath);
        Avatar avatar = null;
        int clipCount = 0;
        StringBuilder clips = new StringBuilder();

        foreach (Object asset in assets)
        {
            Avatar foundAvatar = asset as Avatar;
            if (foundAvatar != null) avatar = foundAvatar;

            AnimationClip clip = asset as AnimationClip;
            if (clip == null) continue;
            if (clip.name.StartsWith("__preview__", System.StringComparison.Ordinal)) continue;

            clipCount++;
            clips.AppendLine($"  {clip.name} | {clip.length:0.00}s | human={clip.isHumanMotion} | legacy={clip.legacy}");
        }

        Debug.Log($"[UAL] Аватар: {(avatar != null ? avatar.name : "НЕТ")}, valid={(avatar != null && avatar.isValid)}, human={(avatar != null && avatar.isHuman)}");
        Debug.Log($"[UAL] Клипов: {clipCount}\n{clips}");
    }
}
