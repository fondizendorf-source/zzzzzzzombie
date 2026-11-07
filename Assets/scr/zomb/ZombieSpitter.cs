using UnityEngine;

/// <summary>
/// Плевун: держит дистанцию и стреляет кислотой. Ближний бой остаётся
/// у базового ZombieAI, но плевун предпочитает не подходить вплотную.
/// </summary>
[RequireComponent(typeof(ZombieAI))]
public class ZombieSpitter : MonoBehaviour
{
    [Header("Стрельба")]
    public float range = 13f;
    public float minRange = 3.2f;
    public float cooldown = 2.8f;
    public float damage = 7f;
    public float projectileSpeed = 15f;
    public Color acidColor = new Color(0.45f, 1f, 0.25f);

    private ZombieAI ai;
    private EnemyHealth health;
    private Transform player;
    private float nextSpitTime;

    private void Start()
    {
        ai = GetComponent<ZombieAI>();
        health = GetComponent<EnemyHealth>();

        if (ai != null)
        {
            ai.SetPreferredDistance(7f);
        }

        nextSpitTime = Time.time + Random.Range(0.4f, 1.2f);
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;
        if (health != null && health.IsDead) return;

        if (player == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found != null) player = found.transform;
        }

        if (player == null || ai == null || ai.IsDead || ai.IsStunned)
        {
            if (ai != null) ai.SetHoldPosition(false);
            return;
        }

        Vector3 origin = transform.position + Vector3.up * 1.35f;
        Vector3 target = player.position + Vector3.up * 1.0f;
        Vector3 toTarget = target - origin;
        float distance = toTarget.magnitude;

        bool inRange = distance <= range && distance >= minRange;
        bool canSee = inRange && HasLineOfSight(origin, target);

        ai.SetHoldPosition(canSee);

        if (!canSee) return;

        FaceTarget(target);

        if (Time.time < nextSpitTime) return;

        nextSpitTime = Time.time + Mathf.Max(0.8f, cooldown);
        Spit(origin, target);
    }

    private bool HasLineOfSight(Vector3 origin, Vector3 target)
    {
        Vector3 direction = target - origin;
        float distance = direction.magnitude;

        if (distance < 0.1f) return true;

        if (!Physics.Raycast(origin, direction / distance, out RaycastHit hit, distance,
                ~0, QueryTriggerInteraction.Ignore))
        {
            return true;
        }

        // Свои и игрок не должны считаться преградой.
        if (hit.collider.GetComponentInParent<EnemyHealth>() != null) return true;
        if (hit.collider.GetComponentInParent<PlayerHealth>() != null) return true;

        return false;
    }

    private void FaceTarget(Vector3 target)
    {
        Vector3 direction = target - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f) return;

        Quaternion desired = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, 360f * Time.deltaTime);
    }

    private void Spit(Vector3 origin, Vector3 target)
    {
        Vector3 direction = (target - origin).normalized;

        GameObject projectileObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        projectileObject.name = "AcidProjectile";
        projectileObject.transform.position = origin + direction * 0.55f;
        projectileObject.transform.localScale = Vector3.one * 0.26f;

        Collider collider = projectileObject.GetComponent<Collider>();
        if (collider != null) Destroy(collider);

        Renderer renderer = projectileObject.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = CreateAcidMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        AcidProjectile projectile = projectileObject.AddComponent<AcidProjectile>();
        projectile.Launch(direction, projectileSpeed, Mathf.Max(4f, damage), acidColor);

        GameAudio.PlayZombieGrowl();
    }

    private Material CreateAcidMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.name = "AcidProjectileMaterial";
        Color color = acidColor;

        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else material.color = color;

        if (material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 1.6f);
        }

        return material;
    }
}
