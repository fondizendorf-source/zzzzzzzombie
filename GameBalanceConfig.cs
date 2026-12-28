using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Единая таблица баланса экономики, построек, ремонта, улучшений и волн.
/// Значения можно менять в Resources/GameBalanceConfig.asset без правки кода.
/// Если ассет ещё не создан, используются те же значения из кода.
/// </summary>
[CreateAssetMenu(fileName = "GameBalanceConfig", menuName = "ZombieWaves/Game Balance Config")]
public class GameBalanceConfig : ScriptableObject
{
    public const string ResourcePath = "GameBalanceConfig";

    [Serializable]
    public class BuildingBalance
    {
        public BuildManager.BuildingType type;

        [Header("Стоимость постройки")]
        public int costGold;
        public int costWood;
        public int costStone;

        [Header("Прочность и правила")]
        public float maxHealth = 150f;
        public bool blocksMovement = true;
        public bool requiresForestZone;
        public bool requiresRockyZone;

        [Header("Улучшение и ремонт")]
        public int maxLevel = 5;
        public int upgradeBaseCostGold = 35;
        public float upgradeCostGrowth = 1.6f;
        public float healthPerLevel = 0.15f;
        public float repairFullCostGold = 20f;

        [Header("Производство (лесопилка / каменоломня)")]
        public float productionPerSecond = 1f;
        public float productionPerLevel = 0.18f;

        [Header("Башня / баллиста")]
        public float range = 20f;
        public float damage = 28f;
        public float fireInterval = 1f;
        public float boltSpeed = 30f;
        public float rotationSpeed = 240f;
        public float aimTolerance = 15f;
        public float projectileHitRadius = 0.16f;
        public int basePierce = 1;
        public float armorPierce = 0.25f;
        public float upgradeDamagePerLevel = 0.25f;
        public float upgradeFireRatePerLevel = 0.10f;
        public float upgradeRangePerLevel = 0.08f;
        public int upgradePierceEveryLevels = 2;

        [Header("Шипы")]
        public float trapRadius = 2f;
        public float trapDamage = 26f;
        public float trapSlowPercent = 0.45f;
        public float trapSlowDuration = 2.2f;
        public float trapCooldown = 2f;
        public float trapDamagePerLevel = 0.22f;
        public float trapCooldownReductionPerLevel = 0.07f;
    }

    [Header("Старт забега")]
    public int startingGold = 150;
    public int startingWood = 80;
    public int startingStone = 55;

    [Header("Склад: базовая вместимость и улучшения за золото")]
    public int baseWoodCap = 120;
    public int baseStoneCap = 100;
    public int woodCapPerTier = 80;
    public int stoneCapPerTier = 70;
    public int maxStorageTier = 6;
    public int storageUpgradeBaseCostGold = 60;
    public float storageUpgradeCostGrowth = 1.65f;
    public string storageTierPrefKey = "YW.StorageTier";

    [Header("Золото за убийства и серия убийств")]
    public int killGoldMin = 5;
    public int killGoldMax = 12;
    public int miniBossGoldMultiplier = 8;
    public float killComboWindow = 2.2f;
    public int killComboMaxStacks = 5;
    public float killComboBonusPerStack = 0.1f;

    [Header("Постройки")]
    public List<BuildingBalance> buildings = new List<BuildingBalance>();

    [Header("Волны")]
    public int waveBaseCount = 4;
    public int waveZombiesPerWave = 2;
    public int waveMaxCount = 80;
    public int waveMaxAlive = 34;
    public float waveSpawnInterval = 0.62f;
    public float waveSpawnIntervalDecayPerWave = 0.012f;
    public float waveMinSpawnInterval = 0.22f;
    public float waveFirstDelay = 18f;
    public float waveBetweenDelay = 14f;
    public float waveHealthPerWave = 0.15f;
    public float waveDamagePerWave = 0.10f;
    public float waveSpeedPerWave = 0.004f;
    public float waveMaxSpeedMultiplier = 1.35f;
    public int waveBossEvery = 5;
    public float waveBossHealthMultiplier = 5.5f;
    public float waveBossDamageMultiplier = 2.2f;
    public float waveBossScale = 1.7f;

    [Header("Поведение зомби против построек")]
    public float bruteBarricadeAggroRange = 7f;
    public float bruteBarricadeDamageMultiplier = 2f;
    public float bruteBuildingDamageMultiplier = 1.5f;

    [Header("Естественные связки (без подсказок)")]
    public float markDuration = 8f;
    public float markRange = 30f;
    public float greatswordTrapBonus = 0.25f;
    public float bowBuildingTargetBonus = 0.25f;
    public float ballistaMarkedBonus = 0.35f;
    public float ballistaBossBonus = 0.25f;
    public float towerFrozenBonus = 0.25f;
    public float hammerStunnedBonus = 0.25f;

    private static GameBalanceConfig cached;

    public static GameBalanceConfig Load()
    {
        if (cached != null) return cached;

        GameBalanceConfig asset = Resources.Load<GameBalanceConfig>(ResourcePath);
        if (asset == null)
        {
            asset = CreateInstance<GameBalanceConfig>();
            asset.name = "GameBalanceConfig (runtime defaults)";
            asset.hideFlags = HideFlags.HideAndDontSave;
        }

        asset.EnsureDefaults();
        cached = asset;
        return cached;
    }

    /// <summary>Сбрасывает кэш (используется автотестами и редактором).</summary>
    public static void ResetCache()
    {
        cached = null;
    }

    private void OnEnable()
    {
        EnsureDefaults();
    }

    public void EnsureDefaults()
    {
        if (buildings == null) buildings = new List<BuildingBalance>();

        EnsureBuilding(BuildManager.BuildingType.WoodenTower, b =>
        {
            b.costGold = 55; b.costWood = 45; b.costStone = 0;
            b.maxHealth = 180f; b.blocksMovement = true;
            b.range = 19f; b.damage = 26f; b.fireInterval = 0.95f;
            b.boltSpeed = 30f; b.rotationSpeed = 260f; b.aimTolerance = 16f;
            b.projectileHitRadius = 0.16f; b.basePierce = 1; b.armorPierce = 0.25f;
            b.upgradeBaseCostGold = 40; b.upgradeCostGrowth = 1.55f;
            b.upgradeDamagePerLevel = 0.25f; b.upgradeFireRatePerLevel = 0.10f;
            b.upgradeRangePerLevel = 0.08f; b.upgradePierceEveryLevels = 2;
            b.repairFullCostGold = 24f; b.healthPerLevel = 0.15f;
        });

        EnsureBuilding(BuildManager.BuildingType.StoneBarricade, b =>
        {
            b.costGold = 0; b.costWood = 0; b.costStone = 35;
            b.maxHealth = 950f; b.blocksMovement = true;
            b.upgradeBaseCostGold = 25; b.upgradeCostGrowth = 1.6f;
            b.healthPerLevel = 0.20f; b.repairFullCostGold = 30f;
        });

        EnsureBuilding(BuildManager.BuildingType.Ballista, b =>
        {
            b.costGold = 110; b.costWood = 50; b.costStone = 40;
            b.maxHealth = 240f; b.blocksMovement = true;
            b.range = 24f; b.damage = 95f; b.fireInterval = 3.1f;
            b.boltSpeed = 36f; b.rotationSpeed = 150f; b.aimTolerance = 12f;
            b.projectileHitRadius = 0.22f; b.basePierce = 4; b.armorPierce = 0.75f;
            b.upgradeBaseCostGold = 65; b.upgradeCostGrowth = 1.6f;
            b.upgradeDamagePerLevel = 0.30f; b.upgradeFireRatePerLevel = 0.12f;
            b.upgradeRangePerLevel = 0.06f; b.upgradePierceEveryLevels = 2;
            b.repairFullCostGold = 45f; b.healthPerLevel = 0.15f;
        });

        EnsureBuilding(BuildManager.BuildingType.SpikeTrap, b =>
        {
            b.costGold = 30; b.costWood = 25; b.costStone = 0;
            b.maxHealth = 140f; b.blocksMovement = false;
            b.upgradeBaseCostGold = 25; b.upgradeCostGrowth = 1.55f;
            b.healthPerLevel = 0.10f; b.repairFullCostGold = 14f;
            b.trapRadius = 2.0f; b.trapDamage = 26f;
            b.trapSlowPercent = 0.45f; b.trapSlowDuration = 2.2f;
            b.trapCooldown = 2.0f; b.trapDamagePerLevel = 0.22f;
            b.trapCooldownReductionPerLevel = 0.07f;
        });

        EnsureBuilding(BuildManager.BuildingType.Sawmill, b =>
        {
            b.costGold = 40; b.costWood = 20; b.costStone = 0;
            b.maxHealth = 200f; b.blocksMovement = true;
            b.requiresForestZone = true;
            b.productionPerSecond = 1.5f; b.productionPerLevel = 0.18f;
            b.upgradeBaseCostGold = 35; b.upgradeCostGrowth = 1.6f;
            b.healthPerLevel = 0.15f; b.repairFullCostGold = 18f;
        });

        EnsureBuilding(BuildManager.BuildingType.Quarry, b =>
        {
            b.costGold = 40; b.costWood = 0; b.costStone = 20;
            b.maxHealth = 260f; b.blocksMovement = true;
            b.requiresRockyZone = true;
            b.productionPerSecond = 1.0f; b.productionPerLevel = 0.18f;
            b.upgradeBaseCostGold = 35; b.upgradeCostGrowth = 1.6f;
            b.healthPerLevel = 0.15f; b.repairFullCostGold = 20f;
        });

        buildings.Sort((a, b) => a.type.CompareTo(b.type));
    }

    private void EnsureBuilding(BuildManager.BuildingType type, Action<BuildingBalance> configureDefaults)
    {
        BuildingBalance entry = buildings.Find(x => x != null && x.type == type);
        if (entry != null) return;

        entry = new BuildingBalance { type = type };
        configureDefaults(entry);
        buildings.Add(entry);
    }

    public BuildingBalance GetBuilding(BuildManager.BuildingType type)
    {
        EnsureDefaults();
        for (int i = 0; i < buildings.Count; i++)
        {
            if (buildings[i] != null && buildings[i].type == type) return buildings[i];
        }

        BuildingBalance fallback = new BuildingBalance { type = type };
        return fallback;
    }

    public int GetWoodCap(int tier)
    {
        int safeTier = Mathf.Clamp(tier, 0, Mathf.Max(0, maxStorageTier));
        return baseWoodCap + woodCapPerTier * safeTier;
    }

    public int GetStoneCap(int tier)
    {
        int safeTier = Mathf.Clamp(tier, 0, Mathf.Max(0, maxStorageTier));
        return baseStoneCap + stoneCapPerTier * safeTier;
    }

    public int GetStorageUpgradeCost(int currentTier)
    {
        if (currentTier >= maxStorageTier) return 0;
        float cost = storageUpgradeBaseCostGold * Mathf.Pow(storageUpgradeCostGrowth, Mathf.Max(0, currentTier));
        return Mathf.Max(1, Mathf.RoundToInt(cost));
    }
}
