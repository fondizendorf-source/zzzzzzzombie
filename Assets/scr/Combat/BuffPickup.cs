using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Лежащий на земле бафф: вращающееся светящееся пламя. Игрок подходит —
/// бафф притягивается и активируется. Тип баффа выбирается при создании.
/// </summary>
public class BuffPickup : MonoBehaviour
{
    [Header("Подбор")]
    public float pickupRadius = 1.6f;
    public float magnetRadius = 4.5f;
    public float magnetSpeed = 8f;
    [Tooltip("Сколько секунд бафф лежит на земле")]
    public float lifetime = 60f;

    [Header("Визуал")]
    public float spinSpeed = 90f;
    public float bobHeight = 0.18f;
    public float bobSpeed = 2.2f;

    private BuffType buffType;
    private Transform player;
    private PlayerBuffs buffs;
    private GameObject visualRoot;
    private float baseY;
    private float phase;
    private bool collected;

    public BuffType Type => buffType;

    /// <summary>Создаёт бафф в указанной точке. Высота подбирается по земле.</summary>
    public static BuffPickup Spawn(Vector3 position, BuffType type)
    {
        int mask = ~0;
        int playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer >= 0) mask &= ~(1 << playerLayer);

        // Зомби в момент смерти ещё может иметь включённый коллайдер, поэтому
        // ищем именно поверхность: пропускаем врагов и самого игрока.
        RaycastHit[] hits = Physics.RaycastAll(position + Vector3.up * 0.5f, Vector3.down,
            10f, mask, QueryTriggerInteraction.Ignore);
        bool hasGround = false;
        float groundY = position.y;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null) continue;
            if (hit.collider.GetComponentInParent<EnemyHealth>() != null) continue;
            if (hit.collider.GetComponentInParent<PlayerHealth>() != null) continue;

            if (!hasGround || hit.point.y < groundY)
            {
                groundY = hit.point.y;
                hasGround = true;
            }
        }

        if (hasGround) position.y = groundY + 0.9f;

        GameObject go = new GameObject("BuffPickup");
        go.transform.position = position;

        BuffPickup pickup = go.AddComponent<BuffPickup>();
        pickup.Init(type);
        return pickup;
    }

    public void Init(BuffType type)
    {
        buffType = type;
        baseY = transform.position.y;
        phase = Random.Range(0f, Mathf.PI * 2f);

        BuildVisual();
        FindPlayer();
    }

    private void BuildVisual()
    {
        visualRoot = new GameObject("Visual");
        visualRoot.transform.SetParent(transform, false);

        Color buffColor = PlayerBuffs.GetColor(buffType);
        Material glowMaterial = ProceduralWeaponModels.GetEmissiveMaterial(buffColor);
        Material flameMaterial = ProceduralWeaponModels.GetEmissiveMaterial(new Color(1f, 0.55f, 0.12f));

        // Ядро пламени: три сплюснутых сферы, поднимающиеся вверх.
        for (int i = 0; i < 3; i++)
        {
            float t = i / 2f;
            CreatePart(PrimitiveType.Sphere, "FlameCore",
                new Vector3(0f, 0.02f + t * 0.22f, 0f),
                new Vector3(0.30f - t * 0.08f, 0.42f - t * 0.10f, 0.30f - t * 0.08f),
                Quaternion.identity, flameMaterial);
        }

        // Вращающееся кольцо-«лепестки» вокруг пламени.
        for (int i = 0; i < 4; i++)
        {
            float angle = i * 90f;
            float radians = angle * Mathf.Deg2Rad;

            CreatePart(PrimitiveType.Cube, "FlameRing",
                new Vector3(Mathf.Sin(radians) * 0.42f, 0.16f, Mathf.Cos(radians) * 0.42f),
                new Vector3(0.07f, 0.035f, 0.38f),
                Quaternion.Euler(0f, angle, 0f), glowMaterial);
        }

        GameObject lightObject = new GameObject("BuffLight");
        lightObject.transform.SetParent(visualRoot.transform, false);
        lightObject.transform.localPosition = new Vector3(0f, 0.35f, 0f);

        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = Color.Lerp(buffColor, new Color(1f, 0.6f, 0.2f), 0.5f);
        light.range = 4f;
        light.intensity = 2.2f;
        light.shadows = LightShadows.None;
    }

    private GameObject CreatePart(PrimitiveType type, string name, Vector3 localPosition,
        Vector3 localScale, Quaternion localRotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(visualRoot.transform, false);
        part.transform.localPosition = localPosition;
        part.transform.localRotation = localRotation;
        part.transform.localScale = localScale;

        Collider collider = part.GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
            Destroy(collider);
        }

        Renderer renderer = part.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        return part;
    }

    private void Update()
    {
        if (collected || GameTime.IsPaused) return;

        lifetime -= Time.deltaTime;
        if (lifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        if (visualRoot != null)
        {
            visualRoot.transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        if (player == null) FindPlayer();
        if (player == null) return;

        Vector3 target = player.position + Vector3.up * 1.0f;
        Vector3 toPlayer = target - transform.position;
        float distance = toPlayer.magnitude;

        if (distance <= pickupRadius)
        {
            Collect();
            return;
        }

        if (distance <= magnetRadius)
        {
            transform.position = Vector3.MoveTowards(transform.position, target,
                magnetSpeed * Time.deltaTime);
            return;
        }

        Vector3 position = transform.position;
        position.y = baseY + Mathf.Sin(Time.time * bobSpeed + phase) * bobHeight;
        transform.position = position;
    }

    /// <summary>Активирует бафф у игрока.</summary>
    public bool Collect()
    {
        if (collected) return false;

        if (buffs == null && player != null)
        {
            buffs = player.GetComponent<PlayerBuffs>();
        }

        if (buffs == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found != null)
            {
                buffs = found.GetComponent<PlayerBuffs>();
                if (buffs == null) buffs = found.AddComponent<PlayerBuffs>();
                player = found.transform;
            }
        }

        if (buffs == null) return false;
        if (!buffs.ApplyBuff(buffType)) return false;

        collected = true;
        CombatFeedback.Pickup(transform.position + Vector3.up * 0.4f, PlayerBuffs.GetColor(buffType));
        BuffHUD.ShowPickup(buffType);
        Destroy(gameObject);
        return true;
    }

    private void FindPlayer()
    {
        GameObject found = GameObject.FindGameObjectWithTag("Player");
        if (found == null) return;

        player = found.transform;
        buffs = found.GetComponent<PlayerBuffs>();
    }
}
