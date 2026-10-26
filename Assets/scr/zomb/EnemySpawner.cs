using UnityEngine;

public class EnemySpawner : MonoBehaviour
{
    public GameObject zombiePrefab;
    public float spawnInterval = 3f;   // Интервал между попытками спавна
    public float spawnRadius = 25f;    // Радиус спавна вокруг центра карты

    [Header("Ограничение популяции")]
    [Tooltip("Максимум одновременно живых зомби. 0 = без ограничения")]
    public int maxAliveZombies = 20;

    private bool isSpawning = false;

    void Start()
    {
        StartSpawning();
    }

    public void StartSpawning()
    {
        if (isSpawning) return;
        isSpawning = true;
        InvokeRepeating("SpawnZombie", 2f, spawnInterval);
    }

    public void StopSpawning()
    {
        isSpawning = false;
        CancelInvoke("SpawnZombie");
    }

    void SpawnZombie()
    {
        if (zombiePrefab == null)
        {
            Debug.LogError("Внимание! Префаб зомби потерян или не назначен в EnemySpawner!");
            return;
        }

        // Не спавним сверх лимита
        if (maxAliveZombies > 0)
        {
            int alive = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None).Length;
            if (alive >= maxAliveZombies) return;
        }

        // Случайная точка на окружности вокруг спавнера
        Vector2 randomCircle = Random.insideUnitCircle.normalized * spawnRadius;
        Vector3 spawnPosition = transform.position + new Vector3(randomCircle.x, 1f, randomCircle.y);

        Instantiate(zombiePrefab, spawnPosition, Quaternion.identity);
    }
}
