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
    private static bool s_positionsRandomized;

    /// <summary>LAN-клиент: какой тип зоны показывать во время его режима строительства.</summary>
    public static BuildZoneKind ClientPreviewKind = BuildZoneKind.None;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_positionsRandomized = false;
        ClientPreviewKind = BuildZoneKind.None;
        activeZones.Clear();
    }

    private GameObject visualRoot;

    public static IReadOnlyList<BuildZone> ActiveZones => activeZones;

    public BuildZoneKind Kind => kind;
    public float Radius => radius;
    public Vector3 Center => transform.position;

    // Half-size of the square build area (radius is used as half-size for compatibility).
    public float HalfSize => Mathf.Max(1f, radius);

    private void Awake()
    {
        EnsureVisual();
        EnsureDepositDecor();
        UpdateVisualVisibility();
    }

    private void Start()
    {
        TryRandomizeZonePositions();
        UpdateVisualVisibility();
    }

    private void Update()
    {
        UpdateVisualVisibility();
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
        // Square zone: easier to read and place buildings in.
        Vector3 delta = point - transform.position;
        return Mathf.Abs(delta.x) <= HalfSize && Mathf.Abs(delta.z) <= HalfSize;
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
        // Rebuild old circular visual into a square one.
        if (existing != null)
        {
            // If it's already the square version, keep it.
            if (existing.Find("ZoneSquare") != null)
            {
                visualRoot = existing.gameObject;
                visualRoot.SetActive(false);
                return;
            }
            Destroy(existing.gameObject);
            Transform oldRing = transform.Find("ZoneRing");
            if (oldRing != null) Destroy(oldRing.gameObject);
        }

        GameObject visual = new GameObject("ZoneVisual");
        visual.transform.SetParent(transform, false);
        visual.transform.localPosition = Vector3.zero;
        visualRoot = visual;

        Color color = GetZoneColor(kind);
        float hs = HalfSize;

        // Semi-transparent square on the ground (no collider).
        GameObject square = GameObject.CreatePrimitive(PrimitiveType.Quad);
        square.name = "ZoneSquare";
        square.transform.SetParent(visual.transform, false);
        square.transform.localPosition = new Vector3(0f, 0.04f, 0f);
        square.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        square.transform.localScale = new Vector3(hs * 2f, hs * 2f, 1f);
        RemoveCollider(square);

        Material fillMat = CreateColorMaterial(color, 2990);
        var mr = square.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.sharedMaterial = fillMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // Border around the square.
        GameObject ringObject = new GameObject("ZoneRing");
        ringObject.transform.SetParent(visual.transform, false);
        ringObject.transform.localPosition = new Vector3(0f, 0.07f, 0f);

        LineRenderer ring = ringObject.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.widthMultiplier = 0.2f;
        ring.positionCount = 4;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        ring.material = GetZoneMaterial();
        Color ringColor = color;
        ringColor.a = 0.9f;
        ring.startColor = ringColor;
        ring.endColor = ringColor;
        ring.SetPosition(0, new Vector3(-hs, 0f, -hs));
        ring.SetPosition(1, new Vector3(-hs, 0f, hs));
        ring.SetPosition(2, new Vector3(hs, 0f, hs));
        ring.SetPosition(3, new Vector3(hs, 0f, -hs));

        if (visualRoot != null) visualRoot.SetActive(false);
    }

    private void UpdateVisualVisibility()
    {
        if (visualRoot == null) return;
        bool show = ShouldShow();
        if (visualRoot.activeSelf != show) visualRoot.SetActive(show);
    }

    private bool ShouldShow()
    {
        if (ClientPreviewKind != BuildZoneKind.None) return kind == ClientPreviewKind;

        BuildManager bm = BuildManager.Instance;
        if (bm == null || !bm.IsPlacing) return false;
        if (kind == BuildZoneKind.Forest) return bm.CurrentType == BuildManager.BuildingType.Sawmill;
        if (kind == BuildZoneKind.Rocky) return bm.CurrentType == BuildManager.BuildingType.Quarry;
        return false;
    }

    private static void TryRandomizeZonePositions()
    {
        if (s_positionsRandomized) return;
        if (!Application.isPlaying) return;
        if (LanMode.Client) return;

        BuildZone forest = null;
        BuildZone rocky = null;
        for (int i = 0; i < activeZones.Count; i++)
        {
            BuildZone z = activeZones[i];
            if (z == null) continue;
            if (z.kind == BuildZoneKind.Forest && forest == null) forest = z;
            else if (z.kind == BuildZoneKind.Rocky && rocky == null) rocky = z;
        }

        if (forest == null || rocky == null) return; // wait until both are registered
        s_positionsRandomized = true;

        Vector3 forestPos = PickRandomZonePosition(Vector3.zero, 12f, 22f, Vector3.zero, false, 0f);
        Vector3 rockyPos = PickRandomZonePosition(Vector3.zero, 12f, 22f, forestPos, true, 10f);

        forest.transform.position = new Vector3(forestPos.x, forest.transform.position.y, forestPos.z);
        rocky.transform.position = new Vector3(rockyPos.x, rocky.transform.position.y, rockyPos.z);
    }

    private static Vector3 PickRandomZonePosition(Vector3 center, float minRadius, float maxRadius, Vector3 avoid, bool useAvoid, float minDistance)
    {
        for (int i = 0; i < 30; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(minRadius, maxRadius);
            Vector3 pos = new Vector3(center.x + Mathf.Cos(angle) * dist, 0.02f, center.z + Mathf.Sin(angle) * dist);

            if (useAvoid)
            {
                Vector3 delta = pos - avoid;
                delta.y = 0f;
                if (delta.magnitude < minDistance) continue;
            }

            // Keep away from player spawn.
            Vector3 fromSpawn = pos;
            fromSpawn.y = 0f;
            if (fromSpawn.magnitude < minRadius) continue;

            return pos;
        }

        // Fallback.
        float fallbackAngle = Random.Range(0f, Mathf.PI * 2f);
        return new Vector3(Mathf.Cos(fallbackAngle) * maxRadius, 0.02f, Mathf.Sin(fallbackAngle) * maxRadius);
    }

    private static void RemoveCollider(GameObject go)
    {
        if (go == null) return;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
    }

    private static Material CreateColorMaterial(Color color, int renderQueue)
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Standard");

        Material mat = new Material(shader)
        {
            name = "BuildZone_Fill",
            hideFlags = HideFlags.HideAndDontSave,
            color = color,
            renderQueue = renderQueue
        };
        return mat;
    }

    private void EnsureDepositDecor()
    {
        // Remove old bulky generated decor (lots of trees/rocks around the circle).
        Transform oldDecor = transform.Find("Decor");
        if (oldDecor != null)
        {
            bool looksOld = oldDecor.childCount >= 8;
            if (looksOld) Destroy(oldDecor.gameObject);
        }

        if (transform.Find("DepositDecor") != null) return;

        GameObject decor = new GameObject("DepositDecor");
        decor.transform.SetParent(transform, false);
        decor.transform.localPosition = Vector3.zero;
        decor.transform.localRotation = Quaternion.identity;

        if (kind == BuildZoneKind.Forest) BuildForestDeposits(decor.transform);
        else if (kind == BuildZoneKind.Rocky) BuildRockDeposits(decor.transform);
    }

    private void BuildForestDeposits(Transform parent)
    {
        // Compact log piles near the square edge (not bulky).
        float offset = HalfSize + 1.6f;
        CreateLogPile(parent, new Vector3(offset, 0f, -1.2f), 0f);
        CreateLogPile(parent, new Vector3(offset + 0.8f, 0f, 1.4f), 18f);
        CreateLogPile(parent, new Vector3(-offset, 0f, 0.8f), -12f);
    }

    private void CreateLogPile(Transform parent, Vector3 localPos, float yRot)
    {
        GameObject pile = new GameObject("LogPile");
        pile.transform.SetParent(parent, false);
        pile.transform.localPosition = localPos;
        pile.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);

        // 3 logs stacked in a small pile.
        CreateCylinder(pile.transform, "Log1", new Vector3(-0.25f, 0.18f, 0f), new Vector3(0.36f, 0.9f, 0.36f),
            new Color(0.45f, 0.28f, 0.14f), Quaternion.Euler(0f, 0f, 90f));
        CreateCylinder(pile.transform, "Log2", new Vector3(0.25f, 0.18f, 0f), new Vector3(0.36f, 0.9f, 0.36f),
            new Color(0.38f, 0.23f, 0.11f), Quaternion.Euler(0f, 0f, 90f));
        CreateCylinder(pile.transform, "Log3", new Vector3(0f, 0.5f, 0f), new Vector3(0.34f, 0.85f, 0.34f),
            new Color(0.5f, 0.32f, 0.16f), Quaternion.Euler(0f, 0f, 90f));
    }

    private void BuildRockDeposits(Transform parent)
    {
        // Compact stone piles near the square edge (not bulky).
        float offset = HalfSize + 1.6f;
        CreateStonePile(parent, new Vector3(offset, 0f, -0.8f), 10f);
        CreateStonePile(parent, new Vector3(-offset, 0f, 1.0f), -20f);
        CreateStonePile(parent, new Vector3(offset - 0.5f, 0f, 1.8f), 35f);
    }

    private void CreateStonePile(Transform parent, Vector3 localPos, float yRot)
    {
        GameObject pile = new GameObject("StonePile");
        pile.transform.SetParent(parent, false);
        pile.transform.localPosition = localPos;
        pile.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);

        CreateBox(pile.transform, "Stone1", new Vector3(0f, 0.22f, 0f), new Vector3(0.9f, 0.44f, 0.7f),
            new Color(0.52f, 0.52f, 0.54f), Quaternion.Euler(0f, 8f, 0f));
        CreateBox(pile.transform, "Stone2", new Vector3(0.45f, 0.16f, 0.35f), new Vector3(0.55f, 0.32f, 0.5f),
            new Color(0.42f, 0.43f, 0.46f), Quaternion.Euler(0f, -18f, 0f));
        CreateBox(pile.transform, "Stone3", new Vector3(-0.15f, 0.52f, 0.05f), new Vector3(0.5f, 0.28f, 0.45f),
            new Color(0.6f, 0.6f, 0.62f), Quaternion.Euler(0f, 22f, 0f));
    }

    private static void CreateBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Color color, Quaternion localRot)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = scale;
        RemoveCollider(go);
        ApplyColor(go, color);
    }

    private static void CreateCylinder(Transform parent, string name, Vector3 localPos, Vector3 scale, Color color, Quaternion localRot)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = scale;
        RemoveCollider(go);
        ApplyColor(go, color);
    }

    private static void ApplyColor(GameObject go, Color color)
    {
        var mr = go.GetComponent<MeshRenderer>();
        if (mr == null) return;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var mat = new Material(shader)
        {
            name = go.name + "_Mat",
            hideFlags = HideFlags.HideAndDontSave,
            color = color
        };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        mr.receiveShadows = true;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = kind == BuildZoneKind.Forest
            ? new Color(0.3f, 0.85f, 0.3f, 0.6f)
            : new Color(0.9f, 0.75f, 0.35f, 0.6f);
        Vector3 c = new Vector3(transform.position.x, transform.position.y, transform.position.z);
        Vector3 size = new Vector3(HalfSize * 2f, 0.1f, HalfSize * 2f);
        Gizmos.DrawWireCube(c, size);
    }
#endif
}
