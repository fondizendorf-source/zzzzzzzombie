using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Освещение сцены: направленное «солнце» с мягкими тенями и трёхцветный ambient,
/// чтобы процедурное покрытие земли читалось, а не тонуло в тусклом небесном свете.
/// Меню: Tools/Zombie Game/Setup Lighting.
/// </summary>
public static class SceneLightingSetup
{
    private const string ScenePath = "Assets/Scenes/Main.unity";
    private const string SunObjectName = "Sun";

    [MenuItem("Tools/Zombie Game/Setup Lighting")]
    public static void Apply()
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.56f, 0.60f, 0.66f);
        RenderSettings.ambientEquatorColor = new Color(0.44f, 0.43f, 0.40f);
        RenderSettings.ambientGroundColor = new Color(0.26f, 0.23f, 0.18f);
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.66f, 0.66f, 0.62f);
        RenderSettings.fogStartDistance = 90f;
        RenderSettings.fogEndDistance = 240f;

        GameObject sunObject = GameObject.Find(SunObjectName);
        if (sunObject == null)
        {
            sunObject = new GameObject(SunObjectName);
        }

        Light sun = sunObject.GetComponent<Light>();
        if (sun == null)
        {
            sun = sunObject.AddComponent<Light>();
        }

        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.93f, 0.82f);
        sun.intensity = 1.45f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.72f;
        sun.shadowBias = 0.04f;
        sun.shadowNormalBias = 0.35f;
        sun.shadowNearPlane = 0.2f;
        sun.renderMode = LightRenderMode.ForcePixel;

        sunObject.transform.rotation = Quaternion.Euler(34f, -42f, 0f);
        sunObject.transform.position = new Vector3(0f, 22f, 0f);

        RenderSettings.sun = sun;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log("[Освещение] Солнце и ambient настроены, туман включён.");
    }
}
