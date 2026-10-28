using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Служебный предпросмотр земли: рендерит несколько кадров сцены в Logs/*.png,
/// чтобы оценить покрытие без запуска игры. Меню: Tools/Zombie Game/Ground Preview.
/// </summary>
public static class GroundPreview
{
    private const string ScenePath = "Assets/Scenes/Main.unity";
    private const string OutputDir = "Logs";
    private const int Width = 1600;
    private const int Height = 900;

    [MenuItem("Tools/Zombie Game/Ground Preview")]
    public static void Preview()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(OutputDir);

        ReportMaterialState();

        // 1. Вид как в игре: камера за плечом игрока.
        GameObject camA = MakeCamera(new Vector3(0.80f, 3.95f, 9.30f), new Vector3(0.35f, 1.20f, -2.0f), 60f);
        RenderTo(camA, "ground_gameplay.png");

        // 2. Низкий ракурс: детализация травы/земли вблизи.
        GameObject camB = MakeCamera(new Vector3(5.0f, 1.05f, -3.0f), new Vector3(8.5f, 0.15f, -12.0f), 55f);
        RenderTo(camB, "ground_closeup.png");

        // 3. Обзор сверху: крупные пятна, отсутствие видимых швов.
        GameObject camC = MakeCamera(new Vector3(-6.0f, 22.0f, -26.0f), new Vector3(2.0f, 0.0f, -6.0f), 60f);
        RenderTo(camC, "ground_overview.png");

        Object.DestroyImmediate(camA);
        Object.DestroyImmediate(camB);
        Object.DestroyImmediate(camC);

        Debug.Log("[Земля] Превью сохранено в Logs/ground_gameplay.png, ground_closeup.png, ground_overview.png");
    }

    /// <summary>Проверка теней: ставит временные кубы и рендерит кадр.</summary>
    public static void PreviewShadows()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GameObject[] cubes = new GameObject[3];
        for (int i = 0; i < cubes.Length; i++)
        {
            cubes[i] = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cubes[i].transform.position = new Vector3(-2.5f + i * 2.4f, 0.6f, 1.2f);
            cubes[i].transform.localScale = new Vector3(0.9f, 1.2f, 0.9f);
        }

        GameObject camera = MakeCamera(new Vector3(0.8f, 4.2f, 9.6f), new Vector3(0.0f, 0.4f, -1.0f), 60f);
        RenderTo(camera, "ground_shadows.png");

        Object.DestroyImmediate(camera);
        foreach (GameObject cube in cubes)
        {
            Object.DestroyImmediate(cube);
        }
    }

    private static void ReportMaterialState()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Ground.mat");
        if (material == null)
        {
            Debug.LogError("[Земля] Материал Ground.mat не найден");
            return;
        }

        Debug.Log("[Земля] Материал: shader=" + material.shader.name +
                  " queue=" + material.renderQueue +
                  " tiling=" + material.GetFloat("_Tiling") +
                  " dirt=" + material.GetFloat("_DirtAmount") +
                  " gravel=" + material.GetFloat("_GravelAmount"));

        string[] maps = { "_GrassMap", "_DirtMap", "_GravelMap", "_MacroMap", "_NormalMap", "_OcclusionMap" };
        foreach (string map in maps)
        {
            Texture texture = material.GetTexture(map);
            Debug.Log("[Земля] " + map + " = " + (texture == null ? "NULL" : texture.name + " " + texture.width + "x" + texture.height));
        }

        GameObject ground = GameObject.Find("grjond");
        MeshRenderer renderer = ground != null ? ground.GetComponent<MeshRenderer>() : null;
        Debug.Log("[Земля] Объект grjond: " + (renderer == null ? "нет рендера" : "материал " + renderer.sharedMaterial.name));
    }

    private static GameObject MakeCamera(Vector3 position, Vector3 lookAt, float fov)
    {
        GameObject go = new GameObject("PreviewCamera");
        Camera camera = go.AddComponent<Camera>();
        camera.fieldOfView = fov;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 300f;
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.allowHDR = true;
        camera.allowMSAA = true;

        go.transform.position = position;
        go.transform.rotation = Quaternion.LookRotation((lookAt - position).normalized, Vector3.up);

        return go;
    }

    private static void RenderTo(GameObject cameraObject, string fileName)
    {
        Camera camera = cameraObject.GetComponent<Camera>();

        RenderTexture target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        target.antiAliasing = 4;
        target.Create();

        camera.targetTexture = target;
        camera.Render();

        RenderTexture.active = target;
        Texture2D image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        image.Apply();

        File.WriteAllBytes(Path.Combine(OutputDir, fileName), image.EncodeToPNG());

        RenderTexture.active = null;
        camera.targetTexture = null;

        Object.DestroyImmediate(image);
        target.Release();
        Object.DestroyImmediate(target);

        Debug.Log("[Земля] Кадр сохранён: " + fileName);
    }
}
