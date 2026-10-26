using UnityEngine;
using System.Collections.Generic;

public class GridZoneSpawner : MonoBehaviour
{
    [SerializeField] private GameObject zonePrefab; 
    [SerializeField] private int maxZones = 3;       
    [SerializeField] private Vector2 mapSize = new Vector2(100f, 100f); 
    [SerializeField] private float minDistanceBetweenZones = 55f; 
    [SerializeField] private int maxSpawnAttempts = 300; 

    private List<Vector3> spawnedPositions = new List<Vector3>();

    private void Start()
    {
        // 1. АВТО-СБОР: Находим абсолютно все грядки, которые вы уже поставили на сцену руками
        BuildZoneLogic[] existingZones = FindObjectsByType<BuildZoneLogic>(FindObjectsSortMode.None);
        
        foreach (BuildZoneLogic zone in existingZones)
        {
            spawnedPositions.Add(zone.transform.position);
        }

        Debug.Log($"[Spawner] Найдено {existingZones.Length} готовых зон на сцене. Начинаем доспавн остальных...");

        int spawnedCount = 0;
        int attempts = 0;

        // Корректируем цель, учитывая уже существующие зоны
        int targetsToSpawn = maxZones - existingZones.Length;

        if (targetsToSpawn <= 0)
        {
            Debug.Log("[Spawner] На сцене уже достаточно зон! Спавн отменен.");
            return;
        }

        // 2. ПРОЦЕДУРНЫЙ СПАВН СТРОГО НА ДИСТАНЦИИ
        while (spawnedCount < targetsToSpawn && attempts < maxSpawnAttempts)
        {
            attempts++;
            
            float randomX = Random.Range(-mapSize.x / 2f, mapSize.x / 2f);
            float randomZ = Random.Range(-mapSize.y / 2f, mapSize.y / 2f);
            Vector3 randomPosition = new Vector3(randomX, 0f, randomZ);

            bool isTooClose = false;

            foreach (Vector3 savedPos in spawnedPositions)
            {
                if (Vector3.Distance(randomPosition, savedPos) < minDistanceBetweenZones)
                {
                    isTooClose = true;
                    break; 
                }
            }

            if (!isTooClose)
            {
                Instantiate(zonePrefab, randomPosition, Quaternion.identity);
                spawnedPositions.Add(randomPosition); 
                spawnedCount++;
            }
        }

        Debug.Log($"[Spawner] Дополнительно создано зон: {spawnedCount} за {attempts} попыток.");
    }
}
