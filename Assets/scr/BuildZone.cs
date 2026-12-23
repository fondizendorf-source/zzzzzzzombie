using System.Collections.Generic;
using UnityEngine;

public enum BuildZoneKind
{
    None = 0,
    Forest = 1,
    Rocky = 2
}

/// <summary>
/// Природная зона для добывающих построек: лесопилку можно ставить только
/// в лесной зоне, каменоломню — только в скальной. Зона не блокирует движение
/// и не имеет коллайдеров, только визуальную отметку на земле.
/// </summary>
public class BuildZone : MonoBehaviour
{
    [SerializeField] private BuildZoneKind kind = BuildZoneKind.Forest;
    [SerializeField] private float radius = 9f;

    private static readonly List<BuildZone> activeZones = new List<BuildZone>();
    private static Material zoneMaterial;

    public static IReadOnlyList<BuildZone> ActiveZones => activeZones;

    public BuildZoneKind Kind => kind;
    public float Radius => radius;
    public Vector3 Center => transform.position;

    private void Awake()
    {
        EnsureVisual();
    }

    private void OnEnable()
    {
        if (!activeZones.Contains(this)) activeZones.Add(this);
    }

    private void OnDisable()
    {
        activeZones.Remove(this);
    }

    public bool Contains(Vector3 point)
    {
        Vector3 delta = point - transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude <= radius * radius;
    }

    public static bool ContainsKind(BuildZoneKind zoneKind, Vector3 point)
    {
        for (int i = 0; i < activeZones.Count; i++)
        {
            BuildZone zone = activeZones[i];
            if (zone != null && zone.kind == zoneKind && zone.Contains(point)) return true;
        }

        return false;
    }

    public static BuildZone FindZone(BuildZoneKind zoneKind, Vector3 point)
    {
        for (int i = 0; i < activeZones.Count; i++)
        {
            BuildZone zone = activeZones[i];
            if (zone != null && zone.kind == zoneKind && zone.Contains(point)) return zone;
        }

        return null;
    }

    public static string GetDisplayName(BuildZoneKind zoneKind)
    {
        switch (zoneKind)
        {
            case BuildZoneKind.Forest: return "лесной зоне";
            case BuildZoneKind.Rocky: return "скальной зоне";
            default: return "подходящей зоне";
        }
    }

    public static void Configure(BuildZone zone, BuildZoneKind zoneKind, float zoneRadius)
    {
        if (zone == null) return;
        zone.kind = zoneKind;
        zone.radius = Mathf.Max(1f, zoneRadius);
        zone.EnsureVisual();
    }

    private static Material GetZoneMaterial()
    {
        if (zoneMaterial != null) return zoneMaterial;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return null;

        zoneMaterial = new Material(shader)
        {
            name = "BuildZone_Runtime",
            hideFlags = HideFlags.HideAndDontSave
        };
        return zoneMaterial;
    }

    private static Color GetZoneColor(BuildZoneKind zoneKind)
    {
        switch (zoneKind)
        {
            case BuildZoneKind.Forest: return new Color(0.34f, 0.72f, 0.28f, 0.22f);
            case BuildZoneKind.Rocky: return new Color(0.72f, 0.63f, 0.42f, 0.22f);
            default: return new Color(0.7f, 0.7f, 0.7f, 0.18f);
        }
    }

    private void EnsureVisual()
    {
        Transform existing = transform.Find("ZoneVisual");
        if (existing != null) return;

        GameObject visual = new GameObject("ZoneVisual");
        visual.transform.SetParent(transform, false);
        visual.transform.localPosition = new Vector3(0f, 0.04f, 0f);

        Color color = GetZoneColor(kind);

        // Полупрозрачный диск на земле (без коллайдера).
        Mesh mesh = BuildDiscMesh(radius * 0.96f, 40);
        MeshFilter filter = visual.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;

        MeshRenderer meshRenderer = visual.AddComponent<MeshRenderer>();
        Material discMaterial = new Material(GetZoneMaterial() != null ? GetZoneMaterial().shader : Shader.Find("Sprites/Default"));
        discMaterial.name = "BuildZone_Disc";
        discMaterial.color = color;
        discMaterial.renderQueue = 2990;
        meshRenderer.sharedMaterial = discMaterial;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        // Яркое кольцо по краю зоны.
        GameObject ringObject = new GameObject("ZoneRing");
        ringObject.transform.SetParent(transform, false);
        ringObject.transform.localPosition = new Vector3(0f, 0.07f, 0f);

        LineRenderer ring = ringObject.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.widthMultiplier = 0.18f;
        ring.positionCount = 64;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        ring.material = GetZoneMaterial();
        Color ringColor = color;
        ringColor.a = 0.85f;
        ring.startColor = ringColor;
        ring.endColor = ringColor;

        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = (i / (float)ring.positionCount) * Mathf.PI * 2f;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }
    }

    private static Mesh BuildDiscMesh(float discRadius, int segments)
    {
        Vector3[] vertices = new Vector3[segments + 1];
        int[] triangles = new int[segments * 3];

        vertices[0] = Vector3.zero;
        for (int i = 0; i < segments; i++)
        {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            vertices[i + 1] = new Vector3(Mathf.Cos(angle) * discRadius, 0f, Mathf.Sin(angle) * discRadius);
        }

        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % segments;
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = next + 1;
            triangles[i * 3 + 2] = i + 1;
        }

        Mesh mesh = new Mesh { name = "BuildZoneDisc" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = kind == BuildZoneKind.Forest
            ? new Color(0.3f, 0.85f, 0.3f, 0.6f)
            : new Color(0.9f, 0.75f, 0.35f, 0.6f);
        Gizmos.DrawWireSphere(new Vector3(transform.position.x, transform.position.y, transform.position.z), radius);
    }
#endif
}
