using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Кислотный снаряд плевуна. Летит по прямой, наносит урон игроку и постройкам.
/// Снаряды переиспользуются через пул.
/// </summary>
public class AcidProjectile : MonoBehaviour
{
    public float speed = 15f;
    public float lifetime = 4f;
    public float damage = 7f;
    public float radius = 0.18f;
    public Color splashColor = new Color(0.45f, 1f, 0.25f);

    private Vector3 direction = Vector3.forward;
    private float dieAt;
    private int hitMask;
    private bool active;
    private Renderer cachedRenderer;

    private static readonly Stack<AcidProjectile> pool = new Stack<AcidProjectile>();
    private static Transform poolRoot;
    private static Material acidMaterial;

    public bool IsActive => active;

    public void Launch(Vector3 newDirection, float newSpeed, float newDamage, Color color)
    {
        direction = newDirection.sqrMagnitude > 0.001f ? newDirection.normalized : Vector3.forward;
        speed = Mathf.Max(1f, newSpeed);
        damage = Mathf.Max(1f, newDamage);
        splashColor = color;
        dieAt = Time.time + Mathf.Max(0.2f, lifetime);
        active = true;

        int enemyLayer = LayerMask.NameToLayer("Enemy");
        // Снаряд не должен попадать в самого плевуна и других зомби.
        hitMask = enemyLayer >= 0 ? ~(1 << enemyLayer) : ~0;

        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
    }

    private void Update()
    {
        if (!active) return;
        if (GameTime.IsPaused) return;

        float dt = Time.deltaTime;
        float step = speed * dt;

        if (Physics.SphereCast(transform.position, radius, direction, out RaycastHit hit,
                step, hitMask, QueryTriggerInteraction.Ignore))
        {
            Impact(hit.point, hit.collider);
            return;
        }

        transform.position += direction * step;
        transform.Rotate(0f, 0f, 320f * dt, Space.Self);

        if (Time.time >= dieAt)
        {
            Despawn();
        }
    }

    private void Impact(Vector3 point, Collider collider)
    {
        PlayerHealth playerHealth = collider.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null && !playerHealth.IsDead)
        {
            playerHealth.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(damage)));
        }

        LanRemotePlayer remote = collider.GetComponentInParent<LanRemotePlayer>();
        if (remote != null && !remote.IsDead)
        {
            remote.ApplyZombieDamage(Mathf.Max(1, Mathf.RoundToInt(damage)));
        }

        BuildingHealth building = collider.GetComponentInParent<BuildingHealth>();
        if (building != null && !building.IsDestroyed)
        {
            building.TakeDamage(damage);
        }

        CombatFeedback.AcidSplash(point, splashColor);
        Despawn();
    }

    public static AcidProjectile Spawn(Vector3 position, Vector3 direction, float speed, float damage, Color color)
    {
        AcidProjectile projectile = null;

        while (pool.Count > 0 && projectile == null)
        {
            projectile = pool.Pop();
        }

        if (projectile == null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "AcidProjectile";
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.localScale = Vector3.one * 0.26f;
            projectile = go.AddComponent<AcidProjectile>();
            projectile.cachedRenderer = go.GetComponent<Renderer>();
            if (projectile.cachedRenderer != null)
            {
                projectile.cachedRenderer.sharedMaterial = GetAcidMaterial(color);
                projectile.cachedRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        projectile.transform.SetParent(null, false);
        projectile.transform.position = position + direction.normalized * 0.55f;
        projectile.gameObject.SetActive(true);
        projectile.Launch(direction, speed, damage, color);
        return projectile;
    }

    private static Material GetAcidMaterial(Color color)
    {
        if (acidMaterial != null)
        {
            if (acidMaterial.HasProperty("_BaseColor")) acidMaterial.SetColor("_BaseColor", color);
            else acidMaterial.color = color;
            return acidMaterial;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        acidMaterial = new Material(shader);
        acidMaterial.name = "AcidProjectileMaterial";

        if (acidMaterial.HasProperty("_BaseColor")) acidMaterial.SetColor("_BaseColor", color);
        else acidMaterial.color = color;

        if (acidMaterial.HasProperty("_EmissionColor"))
        {
            acidMaterial.EnableKeyword("_EMISSION");
            acidMaterial.SetColor("_EmissionColor", color * 1.6f);
        }

        return acidMaterial;
    }

    public void Despawn()
    {
        if (!active && !gameObject.activeSelf) return;
        active = false;

        if (poolRoot == null)
        {
            GameObject root = GameObject.Find("AcidProjectilePool");
            if (root == null) root = new GameObject("AcidProjectilePool");
            poolRoot = root.transform;
        }

        transform.SetParent(poolRoot, false);
        gameObject.SetActive(false);
        if (!pool.Contains(this)) pool.Push(this);
    }

    private void OnDisable()
    {
        active = false;
    }

#if UNITY_EDITOR
    public static int PoolCountForTests => pool.Count;
#endif
}
