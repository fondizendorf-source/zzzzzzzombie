using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Диагностика префаба зомби: где находятся кости относительно модели,
/// совпадают ли координаты аксессуаров с телом. Только для редактора.
/// </summary>
public static class ZombieRigProbe
{
    private const string PrefabPath = "Assets/scr/zomb/Zombie.prefab";

    [MenuItem("Tools/Zombie Game/Probe Zombie Rig")]
    public static void Probe()
    {
        StringBuilder log = new StringBuilder();
        log.AppendLine("[ZOMBIE RIG PROBE]");

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            log.AppendLine("MISSING " + PrefabPath);
            Write(log);
            return;
        }

        for (int i = 0; i < 7; i++)
        {
            ZombieArchetype type = (ZombieArchetype)i;
            GameObject instance = Object.Instantiate(prefab);
            instance.name = "Probe_" + type;

            EnemyHealth health = instance.GetComponent<EnemyHealth>();
            ZombieArchetypeConfig config = null;
            foreach (ZombieArchetypeConfig candidate in ZombieArchetypeInfo.CreateDefaultConfigs())
            {
                if (candidate.type == type)
                {
                    config = candidate;
                    break;
                }
            }

            if (health != null && config != null)
            {
                health.Configure(100f, 5f, config.scaleMultiplier, false, 1f);
            }

            ZombieVariant variant = instance.GetComponent<ZombieVariant>();
            if (variant != null && config != null) variant.Apply(config);

            Physics.SyncTransforms();

            Bounds bounds = CalculateBounds(instance);
            log.AppendLine();
            log.AppendLine($"=== {type} scale={config?.scaleMultiplier:0.00} ===");
            log.AppendLine($"  root={instance.transform.position} localScale={instance.transform.localScale}");
            log.AppendLine($"  bounds center={bounds.center} size={bounds.size} min={bounds.min} max={bounds.max}");

            Transform model = instance.transform.childCount > 0 ? instance.transform.GetChild(0) : null;
            if (model != null)
            {
                log.AppendLine($"  model='{model.name}' localPos={model.localPosition} localScale={model.localScale}");
            }

            string[] bones =
            {
                "spine", "spine.001", "spine.002", "spine.003",
                "spine.004", "spine.005", "spine.006", "spine.006_end",
                "shoulder.L", "shoulder.R", "upper_arm.L", "upper_arm.R",
                "forearm.L", "forearm.R", "hand.L", "hand.R",
                "thigh.L", "thigh.R", "shin.L", "shin.R", "foot.L", "foot.R"
            };

            foreach (string bone in bones)
            {
                Transform transform = FindDeep(instance.transform, bone);
                if (transform == null) continue;
                log.AppendLine($"  bone {bone,-13} world={transform.position} " +
                               $"lossy={transform.lossyScale.ToString("0.000")} " +
                               $"height={transform.position.y - bounds.min.y:0.000}");
            }

            Transform[] all = instance.GetComponentsInChildren<Transform>(true);
            foreach (Transform child in all)
            {
                if (child == instance.transform || child == model) continue;
                if (child.name.StartsWith("Zombie") &&
                    (child.name.Contains("Shield") || child.name.Contains("Armor") ||
                     child.name.Contains("Acid") || child.name.Contains("Bomb")))
                {
                    Renderer renderer = child.GetComponent<Renderer>();
                    string size = renderer != null ? renderer.bounds.size.ToString("0.00") : "no-renderer";
                    log.AppendLine($"  part {child.name,-20} world={child.position} " +
                                   $"localScale={child.localScale.ToString("0.00")} " +
                                   $"lossy={child.lossyScale.ToString("0.00")} " +
                                   $"height={child.position.y - bounds.min.y:0.000} size={size}");
                }
            }

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled) continue;
                log.AppendLine($"  renderer {renderer.name,-28} " +
                               $"center={renderer.bounds.center.ToString("0.00")} " +
                               $"size={renderer.bounds.size.ToString("0.00")}");
            }

            Object.DestroyImmediate(instance);
        }

        Write(log);
    }

    private static Bounds CalculateBounds(GameObject instance)
    {
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return new Bounds(instance.transform.position, Vector3.zero);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static Transform FindDeep(Transform root, string name)
    {
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        foreach (Transform transform in all)
        {
            if (transform.name == name) return transform;
        }

        return null;
    }

    private static void Write(StringBuilder log)
    {
        System.IO.Directory.CreateDirectory("Logs");
        System.IO.File.WriteAllText("Logs/zombie_rig_probe.txt", log.ToString(), Encoding.UTF8);
        Debug.Log(log.ToString());
    }
}
