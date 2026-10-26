using UnityEngine;

public class EconomyManager : MonoBehaviour
{
    public static EconomyManager Instance;

    [Header("Текущие ресурсы игрока")]
    public int Gold = 50; // Даем немного на старте для покупки первой фермы
    public int Food = 0;
    public int Wood = 0;
    public int Stone = 0;

    [Header("Цены базовых зданий")]
    [SerializeField] private int farmGoldCost = 50;
    
    [SerializeField] private int lumbermillGoldCost = 100;
    [SerializeField] private int lumbermillFoodCost = 30;

    [SerializeField] private int mineGoldCost = 200;
    [SerializeField] private int mineFoodCost = 80;
    [SerializeField] private int mineWoodCost = 50;

    [Header("Префабы зданий для спавна")]
    [SerializeField] private GameObject farmPrefab;
    [SerializeField] private GameObject lumbermillPrefab;
    [SerializeField] private GameObject minePrefab;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    // ==========================================
    // СИСТЕМА ПОКУПКИ ЗДАНИЙ
    // ==========================================

    public void BuyFarm(Vector3 spawnPosition)
    {
        if (Gold >= farmGoldCost)
        {
            Gold -= farmGoldCost;
            Instantiate(farmPrefab, spawnPosition, Quaternion.identity);
            Debug.Log("[Экономика] Ферма успешно куплена!");
        }
        else Debug.Log("[Экономика] Недостаточно золота для фермы!");
    }

    public void BuyLumbermill(Vector3 spawnPosition)
    {
        if (Gold >= lumbermillGoldCost && Food >= lumbermillFoodCost)
        {
            Gold -= lumbermillGoldCost;
            Food -= lumbermillFoodCost;
            Instantiate(lumbermillPrefab, spawnPosition, Quaternion.identity);
            Debug.Log("[Экономика] Лесопилка успешно куплена!");
        }
        else Debug.Log("[Экономика] Недостаточно ресурсов для лесопилки!");
    }

    public void BuyMine(Vector3 spawnPosition)
    {
        if (Gold >= mineGoldCost && Food >= mineFoodCost && Wood >= mineWoodCost)
        {
            Gold -= mineGoldCost;
            Food -= mineFoodCost;
            Wood -= mineWoodCost;
            Instantiate(minePrefab, spawnPosition, Quaternion.identity);
            Debug.Log("[Экономика] Каменоломня успешно куплена!");
        }
        else Debug.Log("[Экономика] Недостаточно ресурсов для каменоломни!");
    }

    // ==========================================
    // МЕСТО ДЛЯ ПОКУПКИ ЗАЩИТНЫХ СООРУЖЕНИЙ
    // ==========================================
    
    // [ЗАГОТОВКА] Цены для защитных сооружений (настройте под себя)
    [Header("Цены защитных сооружений")]
    [SerializeField] private int wallWoodCost = 40;
    [SerializeField] private int wallStoneCost = 20;
    [SerializeField] private int turretGoldCost = 150;
    [SerializeField] private int turretWoodCost = 60;
    [SerializeField] private int turretStoneCost = 40;

    [Header("Префабы защиты")]
    [SerializeField] private GameObject wallPrefab;
    [SerializeField] private GameObject turretPrefab;

    public void BuyDefenseWall(Vector3 spawnPosition)
    {
        // Пример покупки стены за Дерево и Камень
        if (Wood >= wallWoodCost && Stone >= wallStoneCost)
        {
            Wood -= wallWoodCost;
            Stone -= wallStoneCost;
            Instantiate(wallPrefab, spawnPosition, Quaternion.identity);
            Debug.Log("[Защита] Стена построена!");
        }
        else Debug.Log("[Защита] Не хватает дерева или камня для стены!");
    }

    public void BuyDefenseTurret(Vector3 spawnPosition)
    {
        // Пример покупки турели за Золото, Дерево и Камень
        if (Gold >= turretGoldCost && Wood >= turretWoodCost && Stone >= turretStoneCost)
        {
            Gold -= turretGoldCost;
            Wood -= turretWoodCost;
            Stone -= turretStoneCost;
            Instantiate(turretPrefab, spawnPosition, Quaternion.identity);
            Debug.Log("[Защита] Оборонительная турель построена!");
        }
        else Debug.Log("[Защита] Не хватает ресурсов для турели!");
    }

    // ==========================================
    // ДОБАВЛЕНИЕ РЕСУРСОВ
    // ==========================================
    public void AddResource(string type, int amount)
    {
        switch (type.ToLower())
        {
            case "gold": Gold += amount; break;
            case "food": Food += amount; break;
            case "wood": Wood += amount; break;
            case "stone": Stone += amount; break;
        }
    }
}
