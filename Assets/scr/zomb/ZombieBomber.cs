using System.Collections;
using UnityEngine;

/// <summary>
/// Бомбер: после смерти загорается и через короткую задержку взрывается,
/// нанося урон игроку, постройкам и соседним зомби. Красная лампа мигает
/// ещё при жизни — врага видно издалека.
/// </summary>
public class ZombieBomber : MonoBehaviour
{
    [Header("Взрыв")]
    public float radius = 3.2f;
    public float damage = 16f;
    public float fuse = 0.55f;

    private GameObject tank;
    private Light warningLight;
    private bool armed;
    private bool exploded;

    public bool IsArmed => armed;
    public bool HasExploded => exploded;

    public void Init(GameObject tankVisual, Light light)
    {
        tank = tankVisual;
        warningLight = light;
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;
        if (armed) return;

        if (warningLight != null)
        {
            warningLight.intensity = 1.4f + Mathf.PingPong(Time.time * 3.2f, 1.6f);
        }
    }

    /// <summary>Вызывается из EnemyHealth.Die до отключения компонентов.</summary>
    public void OnDeath()
    {
        if (armed || exploded) return;
        armed = true;

        if (warningLight != null)
        {
            warningLight.color = new Color(1f, 0.05f, 0.02f);
            warningLight.range = 5f;
            warningLight.intensity = 4f;
        }

        StartCoroutine(FuseRoutine());
    }

    private IEnumerator FuseRoutine()
    {
        float end = Time.time + Mathf.Max(0.05f, fuse);

        while (Time.time < end)
        {
            if (warningLight != null)
            {
                warningLight.intensity = Mathf.PingPong(Time.time * 18f, 5f) + 1f;
            }

            yield return null;
        }

        Explode();
    }

    private void Explode()
    {
        if (exploded) return;
        exploded = true;

        Vector3 center = transform.position + Vector3.up * 0.9f;

        Collider[] hits = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider hit = hits[i];
            if (hit == null) continue;

            PlayerHealth playerHealth = hit.GetComponentInParent<PlayerHealth>();
            if (playerHealth != null && !playerHealth.IsDead)
            {
                playerHealth.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(damage)));
                continue;
            }

            LanRemotePlayer remote = hit.GetComponentInParent<LanRemotePlayer>();
            if (remote != null && !remote.IsDead)
            {
                remote.ApplyZombieDamage(Mathf.Max(1, Mathf.RoundToInt(damage)));
                continue;
            }

            BuildingHealth building = hit.GetComponentInParent<BuildingHealth>();
            if (building != null && !building.IsDestroyed)
            {
                building.TakeDamage(damage);
                continue;
            }

            EnemyHealth other = hit.GetComponentInParent<EnemyHealth>();
            if (other != null && other != GetComponent<EnemyHealth>() && !other.IsDead)
            {
                other.TakeDamage(new DamageInfo
                {
                    amount = damage * 0.75f,
                    type = DamageType.Blunt,
                    point = other.AimPoint,
                    direction = (other.transform.position - center).normalized,
                    staggerMultiplier = 1.5f
                });
            }
        }

        CombatFeedback.Explosion(center);
        GameAudio.PlayZombieDeath();

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(0.45f);

        if (tank != null) tank.SetActive(false);
        if (warningLight != null) warningLight.enabled = false;
    }
}
