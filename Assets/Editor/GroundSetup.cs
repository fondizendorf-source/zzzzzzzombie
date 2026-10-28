using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Генерация покрытия земли: бесшовные процедурные текстуры (трава, земля, гравий,
/// макро-маска, нормали, затенение), материал Zombie/GroundBlend и назначение его полу в сцене.
/// Меню: Tools/Zombie Game/Setup Ground.
/// </summary>
public static class GroundSetup
{
    private const string ScenePath = "Assets/Scenes/Main.unity";
    private const string TextureDir = "Assets/Textures/Ground";
    private const string MaterialDir = "Assets/Materials";
    private const string MaterialPath = "Assets/Materials/Ground.mat";
    private const string ShaderName = "Zombie/GroundBlend";
    private const string GroundObjectName = "grjond";

    private const int AlbedoSize = 1024;
    private const int MaskSize = 1024;

    /// <summary>Полная настройка мира: покрытие земли + освещение.</summary>
    public static void SetupAll()
    {
        Setup();
        SceneLightingSetup.Apply();
        Debug.Log("[Земля] Полная настройка мира завершена.");
    }

    /// <summary>Полная настройка плюс контрольные кадры (для итераций).</summary>
    public static void SetupAllWithPreview()
    {
        SetupAll();
        GroundPreview.Preview();
        GroundPreview.PreviewShadows();
    }

    /// <summary>Быстрое обновление только материала (для подбора параметров).</summary>
    public static void ApplyMaterialOnly()
    {
        CreateMaterial();
        AssignToScene();
        ValidateShader();
        AssetDatabase.SaveAssets();
        Debug.Log("[Земля] Параметры материала обновлены.");
    }

    [MenuItem("Tools/Zombie Game/Setup Ground")]
    public static void Setup()
    {
        Directory.CreateDirectory(TextureDir);
        Directory.CreateDirectory(MaterialDir);

        // ---------- Трава ----------
        BuildGrass();

        // ---------- Земля ----------
        BuildDirt();

        // ---------- Сухая трава ----------
        BuildDryGrass();

        // ---------- Гравий ----------
        BuildGravel();

        // ---------- Нормали и затенение ----------
        BuildNormalAndOcclusion();

        // ---------- Макро-маска ----------
        BuildMacroMask();

        AssetDatabase.Refresh();
        ConfigureImporter(TextureDir + "/Ground_Grass.png", false, true);
        ConfigureImporter(TextureDir + "/Ground_Dirt.png", false, true);
        ConfigureImporter(TextureDir + "/Ground_Gravel.png", false, true);
        ConfigureImporter(TextureDir + "/Ground_Dry.png", false, true);
        ConfigureImporter(TextureDir + "/Ground_Macro.png", false, false);
        ConfigureImporter(TextureDir + "/Ground_Occlusion.png", false, false);
        ConfigureImporter(TextureDir + "/Ground_Normal.png", true, false);

        CreateMaterial();
        AssignToScene();

        ValidateShader();

        AssetDatabase.SaveAssets();
        Debug.Log("[Земля] Покрытие сгенерировано и назначено.");
    }

    // ==========================================================
    // Текстуры
    // ==========================================================

    private static void BuildGrass()
    {
        Texture2D texture = NewTexture(AlbedoSize);
        Color32[] pixels = new Color32[AlbedoSize * AlbedoSize];

        Color dark = new Color(0.22f, 0.30f, 0.13f);
        Color light = new Color(0.47f, 0.58f, 0.27f);
        Color dry = new Color(0.68f, 0.62f, 0.34f);

        for (int y = 0; y < AlbedoSize; y++)
        {
            float v = (float)y / AlbedoSize;

            for (int x = 0; x < AlbedoSize; x++)
            {
                float u = (float)x / AlbedoSize;

                float patches = Fbm(u, v, 3, 3, 4, 11);
                float micro = Fbm(u, v, 24, 24, 3, 23);
                float blades = Fbm(u, v, 220, 40, 2, 37, 0.45f);

                float value = patches * 0.45f + micro * 0.28f + blades * 0.27f;
                Color color = Color.Lerp(dark, light, Mathf.Clamp01(value * 1.25f));

                // Сухие былинки
                float dryMask = Fbm(u, v, 90, 90, 2, 47);
                if (dryMask > 0.72f)
                {
                    color = Color.Lerp(color, dry, (dryMask - 0.72f) * 1.6f);
                }

                // Совсем редкие светлые точки
                float speck = Hash(x, y, 91);
                if (speck > 0.9965f) color = Color.Lerp(color, new Color(0.72f, 0.70f, 0.42f), 0.55f);

                pixels[y * AlbedoSize + x] = color;
            }
        }

        SaveTexture("Ground_Grass", texture, pixels);
    }

    private static void BuildDirt()
    {
        Texture2D texture = NewTexture(AlbedoSize);
        Color32[] pixels = new Color32[AlbedoSize * AlbedoSize];

        float[] height = BuildHeightField(AlbedoSize, 0.55f, 90, 0.55f, 7, 71, 1.1f);

        Color dark = new Color(0.28f, 0.23f, 0.17f);
        Color light = new Color(0.46f, 0.38f, 0.30f);

        for (int y = 0; y < AlbedoSize; y++)
        {
            float v = (float)y / AlbedoSize;

            for (int x = 0; x < AlbedoSize; x++)
            {
                float u = (float)x / AlbedoSize;
                float h = height[y * AlbedoSize + x];

                float blotch = Fbm(u, v, 6, 6, 4, 53);
                float tint = Fbm(u, v, 2, 2, 3, 67);

                Color color = Color.Lerp(dark, light, Mathf.Clamp01(h * 0.65f + blotch * 0.45f));
                color = Color.Lerp(color, new Color(0.36f, 0.27f, 0.17f), (tint - 0.5f) * 0.3f + 0.15f);

                pixels[y * AlbedoSize + x] = color;
            }
        }

        SaveTexture("Ground_Dirt", texture, pixels);
    }

    /// <summary>Сухая трава: желтоватые былинки, чтобы зелень не была однотонной.</summary>
    private static void BuildDryGrass()
    {
        Texture2D texture = NewTexture(AlbedoSize);
        Color32[] pixels = new Color32[AlbedoSize * AlbedoSize];

        Color dark = new Color(0.36f, 0.31f, 0.15f);
        Color light = new Color(0.68f, 0.62f, 0.33f);
        Color pale = new Color(0.78f, 0.74f, 0.50f);

        for (int y = 0; y < AlbedoSize; y++)
        {
            float v = (float)y / AlbedoSize;

            for (int x = 0; x < AlbedoSize; x++)
            {
                float u = (float)x / AlbedoSize;

                float patches = Fbm(u, v, 4, 4, 4, 151);
                float micro = Fbm(u, v, 28, 28, 3, 163);
                float blades = Fbm(u, v, 240, 48, 2, 173, 0.45f);

                float value = patches * 0.40f + micro * 0.32f + blades * 0.28f;
                Color color = Color.Lerp(dark, light, Mathf.Clamp01(value * 1.3f));

                float paleMask = Fbm(u, v, 80, 80, 2, 181);
                if (paleMask > 0.74f)
                {
                    color = Color.Lerp(color, pale, (paleMask - 0.74f) * 1.5f);
                }

                pixels[y * AlbedoSize + x] = color;
            }
        }

        SaveTexture("Ground_Dry", texture, pixels);
    }

    private static void BuildGravel()
    {
        Texture2D texture = NewTexture(AlbedoSize);
        Color32[] pixels = new Color32[AlbedoSize * AlbedoSize];

        float[] height = BuildHeightField(AlbedoSize, 0.75f, 260, 0.85f, 13, 83, 1.6f);

        Color dark = new Color(0.26f, 0.25f, 0.22f);
        Color light = new Color(0.54f, 0.51f, 0.45f);

        for (int y = 0; y < AlbedoSize; y++)
        {
            float v = (float)y / AlbedoSize;

            for (int x = 0; x < AlbedoSize; x++)
            {
                float u = (float)x / AlbedoSize;
                float h = height[y * AlbedoSize + x];

                float grain = Fbm(u, v, 60, 60, 3, 97);
                Color color = Color.Lerp(dark, light, Mathf.Clamp01(h * 0.85f + grain * 0.25f));

                // Ржавые/земляные вкрапления
                float rust = Fbm(u, v, 12, 12, 3, 107);
                color = Color.Lerp(color, new Color(0.40f, 0.31f, 0.20f), Mathf.Clamp01((rust - 0.62f) * 1.4f));

                pixels[y * AlbedoSize + x] = color;
            }
        }

        SaveTexture("Ground_Gravel", texture, pixels);
    }

    private static void BuildNormalAndOcclusion()
    {
        int size = AlbedoSize;
        float[] height = BuildHeightField(size, 0.55f, 190, 0.85f, 19, 113, 1.6f);

        // Мелкое зерно поверх крупных неровностей — иначе поверхность выглядит «волнистой».
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;

            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                height[y * size + x] += Fbm(u, v, 180, 180, 2, 137) * 0.55f;
            }
        }

        Color32[] normals = new Color32[size * size];
        Color32[] occlusion = new Color32[512 * 512];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float left = height[y * size + Mod(x - 1, size)];
                float right = height[y * size + Mod(x + 1, size)];
                float down = height[Mod(y - 1, size) * size + x];
                float up = height[Mod(y + 1, size) * size + x];

                float dx = (right - left) * 5.5f;
                float dy = (up - down) * 5.5f;

                Vector3 normal = new Vector3(-dx, -dy, 1f).normalized;
                normals[y * size + x] = new Color(
                    normal.x * 0.5f + 0.5f,
                    normal.y * 0.5f + 0.5f,
                    normal.z * 0.5f + 0.5f,
                    1f);
            }
        }

        for (int y = 0; y < 512; y++)
        {
            for (int x = 0; x < 512; x++)
            {
                float u = (float)x / 512;
                float v = (float)y / 512;
                float detail = Fbm(u, v, 20, 20, 3, 131);
                float value = Mathf.Lerp(0.72f, 1f, detail);
                occlusion[y * 512 + x] = new Color(value, value, value, 1f);
            }
        }

        SaveTexture("Ground_Normal", NewTexture(size), normals);
        SaveTexture("Ground_Occlusion", NewTexture(512), occlusion);
    }

    private static void BuildMacroMask()
    {
        int size = MaskSize;
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;

            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;

                // Доменное искажение запекаем в маску: без него пороговые пятна читаются как сетка.
                float warpX = Fbm(u, v, 3, 3, 3, 231) - 0.5f;
                float warpY = Fbm(u, v, 3, 3, 3, 241) - 0.5f;
                float uu = Wrap01(u + warpX * 0.18f);
                float vv = Wrap01(v + warpY * 0.18f);

                float dirt = Fbm(uu, vv, 3, 3, 5, 201);
                float gravel = Fbm(uu, vv, 8, 8, 4, 211);
                float tint = Fbm(uu, vv, 2, 2, 3, 221);

                pixels[y * size + x] = new Color(dirt, gravel, tint, 1f);
            }
        }

        SaveTexture("Ground_Macro", NewTexture(size), pixels);
    }

    // ==========================================================
    // Вспомогательная генерация
    // ==========================================================

    private static Texture2D NewTexture(int size)
    {
        return new Texture2D(size, size, TextureFormat.RGBA32, false);
    }

    private static void SaveTexture(string name, Texture2D texture, Color32[] pixels)
    {
        texture.SetPixels32(pixels);
        texture.Apply(false, false);

        string path = TextureDir + "/" + name + ".png";
        File.WriteAllBytes(path, texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);
    }

    private static float[] BuildHeightField(int size, float baseAmount, int pebbles, float pebbleAmount,
                                            int seed, int noiseSeed, float microAmount)
    {
        float[] height = new float[size * size];

        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;

            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                height[y * size + x] = Fbm(u, v, 10, 10, 4, noiseSeed) * baseAmount
                                     + Fbm(u, v, 64, 64, 2, noiseSeed + 7) * (microAmount * 0.25f);
            }
        }

        System.Random random = new System.Random(seed);

        for (int i = 0; i < pebbles; i++)
        {
            float cx = (float)random.NextDouble() * size;
            float cy = (float)random.NextDouble() * size;
            float radius = Mathf.Lerp(0.8f, 6.5f, (float)random.NextDouble());
            float strength = pebbleAmount * Mathf.Lerp(0.35f, 1f, (float)random.NextDouble());

            AddBlob(height, size, cx, cy, radius, strength);
        }

        return height;
    }

    private static void AddBlob(float[] field, int size, float cx, float cy, float radius, float strength)
    {
        int minX = Mathf.FloorToInt(cx - radius);
        int maxX = Mathf.CeilToInt(cx + radius);
        int minY = Mathf.FloorToInt(cy - radius);
        int maxY = Mathf.CeilToInt(cy + radius);

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float dx = x - cx;
                float dy = y - cy;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);

                if (distance >= radius) continue;

                float falloff = Mathf.Sqrt(1f - (distance / radius) * (distance / radius));
                int index = Mod(y, size) * size + Mod(x, size);
                field[index] += falloff * strength;
            }
        }
    }

    private static float Fbm(float u, float v, int periodX, int periodY, int octaves, int seed, float gain = 0.5f)
    {
        float sum = 0f;
        float amplitude = 1f;
        float normalizer = 0f;

        int px = periodX;
        int py = periodY;

        for (int octave = 0; octave < octaves; octave++)
        {
            sum += Noise(u, v, px, py, seed + octave * 131) * amplitude;
            normalizer += amplitude;
            amplitude *= gain;
            px *= 2;
            py *= 2;
        }

        return sum / normalizer;
    }

    private static float Noise(float u, float v, int periodX, int periodY, int seed)
    {
        float x = u * periodX;
        float y = v * periodY;

        int xi = Mathf.FloorToInt(x);
        int yi = Mathf.FloorToInt(y);

        float fx = x - xi;
        float fy = y - yi;

        int x0 = Mod(xi, periodX);
        int x1 = Mod(xi + 1, periodX);
        int y0 = Mod(yi, periodY);
        int y1 = Mod(yi + 1, periodY);

        float v00 = Hash(x0, y0, seed);
        float v10 = Hash(x1, y0, seed);
        float v01 = Hash(x0, y1, seed);
        float v11 = Hash(x1, y1, seed);

        float sx = fx * fx * (3f - 2f * fx);
        float sy = fy * fy * (3f - 2f * fy);

        return Mathf.Lerp(Mathf.Lerp(v00, v10, sx), Mathf.Lerp(v01, v11, sx), sy);
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(seed * 83492791);
            h ^= h >> 15;
            h *= 0x2c1b3c6d;
            h ^= h >> 12;
            h *= 0x297a2d39;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    private static int Mod(int value, int modulus)
    {
        int result = value % modulus;
        return result < 0 ? result + modulus : result;
    }

    private static float Wrap01(float value)
    {
        value -= Mathf.Floor(value);
        return value < 0f ? value + 1f : value;
    }

    // ==========================================================
    // Материал и сцена
    // ==========================================================

    private static void ConfigureImporter(string path, bool isNormal, bool sRgb)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return;

        importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = sRgb;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = 8;
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;

        importer.SaveAndReimport();
    }

    private static void CreateMaterial()
    {
        Shader shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            Debug.LogError("[Земля] Не найден шейдер " + ShaderName);
            return;
        }

        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        else
        {
            material.shader = shader;
        }

        material.SetTexture("_GrassMap", LoadTexture("Ground_Grass"));
        material.SetTexture("_DirtMap", LoadTexture("Ground_Dirt"));
        material.SetTexture("_GravelMap", LoadTexture("Ground_Gravel"));
        material.SetTexture("_DryMap", LoadTexture("Ground_Dry"));
        material.SetTexture("_MacroMap", LoadTexture("Ground_Macro"));
        material.SetTexture("_NormalMap", LoadTexture("Ground_Normal"));
        material.SetTexture("_OcclusionMap", LoadTexture("Ground_Occlusion"));

        material.SetFloat("_Tiling", 0.55f);
        material.SetFloat("_DirtTiling", 0.63f);
        material.SetFloat("_GravelTiling", 0.41f);
        material.SetFloat("_MacroScale", 0.035f);
        material.SetFloat("_DirtAmount", 0.45f);
        material.SetFloat("_GravelAmount", 0.30f);
        material.SetFloat("_DryAmount", 0.45f);
        material.SetFloat("_TintContrast", 0.24f);
        material.SetFloat("_DetailStrength", 0.30f);
        material.SetFloat("_NormalStrength", 1.15f);
        material.SetFloat("_Smoothness", 0.08f);
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_OcclusionStrength", 0.7f);
        material.SetColor("_BaseTint", Color.white);
        material.enableInstancing = true;

        EditorUtility.SetDirty(material);
    }

    private static Texture2D LoadTexture(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Texture2D>(TextureDir + "/" + name + ".png");
    }

    private static void AssignToScene()
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GameObject ground = GameObject.Find(GroundObjectName);
        if (ground == null)
        {
            Debug.LogError("[Земля] В сцене нет объекта " + GroundObjectName);
            return;
        }

        MeshRenderer renderer = ground.GetComponent<MeshRenderer>();
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

        if (renderer != null && material != null)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void ValidateShader()
    {
        Shader shader = Shader.Find(ShaderName);
        if (shader == null) return;

        var messages = ShaderUtil.GetShaderMessages(shader);
        if (messages == null || messages.Length == 0)
        {
            Debug.Log("[Земля] Шейдер скомпилировался без ошибок.");
            return;
        }

        foreach (var message in messages)
        {
            Debug.LogWarning("[Земля][Шейдер] " + message.severity + ": " + message.message +
                             " (" + message.file + ":" + message.line + ")");
        }
    }
}
