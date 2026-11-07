using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Выпадение метательных ножей с убитых зомби. Шанс небольшой, но каждые
/// несколько убийств нож падает гарантированно, чтобы запас не заканчивался.
/// </summary>
public class KnifeDropSystem : MonoBehaviour
{
    [Header("Выпадение")]
    [Tooltip("Шанс дропа с обычного зомби")]
    [Range(0f, 1f)] public float dropChance = 0.24f;
    [Tooltip("Гарантированный дроп после стольких убийств без ножа")]
    public int pityKills = 5;
    [Tooltip("Сколько ножей может лежать на земле одновременно")]
    public int maxPickups = 8;

    [Header("Префаб")]
    [Tooltip("Префаб лежащего ножа. Если пуст, берётся Resources/KnifePickup")]
    public GameObject pickupPrefab;

    private int killsSinceDrop;

    public int KillsSinceDrop => killsSinceDrop;

    private void Start()
    {
        EnemyHealth.AnyZombieKilled -= OnZombieKilled;
        EnemyHealth.AnyZombieKilled += OnZombieKilled;
    }

    private void OnDestroy()
    {
        EnemyHealth.AnyZombieKilled -= OnZombieKilled;
    }

    private void OnZombieKilled(EnemyHealth zombie)
    {
        if (zombie == null) return;

        killsSinceDrop++;

        bool pity = killsSinceDrop >= Mathf.Max(1, pityKills);
        bool boss = zombie.IsBoss;

        if (!pity && !boss && Random.value > dropChance) return;

        killsSinceDrop = 0;
        SpawnPickup(zombie.transform.position + Vector3.up * 0.35f);
    }

    /// <summary>Создаёт лежащий нож в указанной точке.</summary>
    public KnifePickup SpawnPickup(Vector3 position)
    {
        if (CountPickups() >= Mathf.Max(1, maxPickups)) return null;

        GameObject prefab = ResolvePrefab();
        if (prefab == null) return null;

        GameObject instance = Instantiate(prefab, position, Quaternion.identity);
        instance.name = "KnifePickup";

        // Если в качестве основы взят летящий нож, отключаем полёт и след.
        ThrowingKnife flying = instance.GetComponent<ThrowingKnife>();
        if (flying != null) flying.enabled = false;

        TrailRenderer trail = instance.GetComponent<TrailRenderer>();
        if (trail != null) trail.emitting = false;
        foreach (TrailRenderer childTrail in instance.GetComponentsInChildren<TrailRenderer>())
        {
            if (childTrail != null) childTrail.emitting = false;
        }

        KnifePickup pickup = instance.GetComponent<KnifePickup>();
        if (pickup == null) pickup = instance.AddComponent<KnifePickup>();

        return pickup;
    }

    /// <summary>Принудительный дроп — используется тестами и боссами.</summary>
    public KnifePickup DropFrom(EnemyHealth zombie, bool force)
    {
        if (zombie == null) return null;

        if (!force && Random.value > dropChance) return null;

        killsSinceDrop = 0;
        return SpawnPickup(zombie.transform.position + Vector3.up * 0.35f);
    }

    private GameObject ResolvePrefab()
    {
        if (pickupPrefab != null) return pickupPrefab;

        GameObject loaded = Resources.Load<GameObject>("KnifePickup");
        if (loaded == null) loaded = Resources.Load<GameObject>("ThrowingKnife");

        return loaded;
    }

    private static int CountPickups()
    {
        KnifePickup[] pickups = FindObjectsByType<KnifePickup>(FindObjectsSortMode.None);
        return pickups != null ? pickups.Length : 0;
    }
}
