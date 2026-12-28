using System;
using UnityEngine;
using YandexGames;

/// <summary>
/// Экономика забега. Ровно три ресурса: золото (только убийства),
/// дерево (лесопилки в лесных зонах) и камень (каменоломни в скальных зонах).
/// Все числа берутся из GameBalanceConfig.
/// </summary>
public class EconomyManager : MonoBehaviour
{
    public static EconomyManager Instance { get; private set; }

    public int Gold { get; private set; }
    public int Wood { get; private set; }
    public int Stone { get; private set; }

    public int StorageTier { get; private set; }
    public int WoodCap => Config.GetWoodCap(StorageTier);
    public int StoneCap => Config.GetStoneCap(StorageTier);
    public int MaxStorageTier => Config.maxStorageTier;
    public bool StorageAtMaxTier => StorageTier >= Config.maxStorageTier;

    public float WoodPerSecond
    {
        get
        {
            float rate = 0f;
            ResourceProducer[] producers = ResourceProducer.ActiveProducers;
            for (int i = 0; i < producers.Length; i++)
            {
                ResourceProducer p = producers[i];
                if (p != null && p.Resource == ResourceProducer.ResourceType.Wood) rate += p.ProductionPerSecond;
            }
            return rate;
        }
    }

    public float StonePerSecond
    {
        get
        {
            float rate = 0f;
            ResourceProducer[] producers = ResourceProducer.ActiveProducers;
            for (int i = 0; i < producers.Length; i++)
            {
                ResourceProducer p = producers[i];
                if (p != null && p.Resource == ResourceProducer.ResourceType.Stone) rate += p.ProductionPerSecond;
            }
            return rate;
        }
    }

    public int CurrentKillCombo { get; private set; }
    public float CurrentComboBonus => Mathf.Min(Config.killComboMaxStacks, Mathf.Max(0, CurrentKillCombo - 1)) *
                                      Config.killComboBonusPerStack;
    public int LastKillGold { get; private set; }
    public float ComboTimeRemaining => Mathf.Max(0f, comboExpireTime - Time.time);

    /// <summary>Любое изменение золота, дерева, камня или уровня склада.</summary>
    public event Action Changed;

    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    private float comboExpireTime;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        LoadStorageTier();
        ResetForNewRun(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (CurrentKillCombo > 0 && Time.time > comboExpireTime)
        {
            CurrentKillCombo = 0;
        }
    }

    /// <summary>Новый забег: стартовые ресурсы из конфига, уровень склада сохраняется.</summary>
    public void ResetForNewRun(bool reloadTier = true)
    {
        if (reloadTier) LoadStorageTier();

        Gold = Mathf.Max(0, Config.startingGold);
        Wood = Mathf.Clamp(Config.startingWood, 0, WoodCap);
        Stone = Mathf.Clamp(Config.startingStone, 0, StoneCap);
        CurrentKillCombo = 0;
        LastKillGold = 0;
        comboExpireTime = 0f;
        Changed?.Invoke();
    }

    // ==========================================================
    // Склад
    // ==========================================================

    private void LoadStorageTier()
    {
        int saved = PlayerPrefs.GetInt(Config.storageTierPrefKey, 0);
        StorageTier = Mathf.Clamp(saved, 0, Mathf.Max(0, Config.maxStorageTier));
    }

    private void SaveStorageTier()
    {
        PlayerPrefs.SetInt(Config.storageTierPrefKey, StorageTier);
        PlayerPrefs.Save();
    }

    public int GetStorageUpgradeCost()
    {
        return Config.GetStorageUpgradeCost(StorageTier);
    }

    public bool CanUpgradeStorage()
    {
        return !StorageAtMaxTier && Gold >= GetStorageUpgradeCost();
    }

    /// <summary>Улучшает склад за золото. Возвращает false и причину, если нельзя.</summary>
    public bool TryUpgradeStorage(out string failure)
    {
        failure = null;

        if (StorageAtMaxTier)
        {
            failure = "Максимальный уровень склада";
            return false;
        }

        int cost = GetStorageUpgradeCost();
        if (Gold < cost)
        {
            failure = "Не хватает ресурсов: " + cost + " зол.";
            return false;
        }

        Gold -= cost;
        StorageTier++;
        SaveStorageTier();
        Changed?.Invoke();
        return true;
    }

    public bool TryUpgradeStorage()
    {
        return TryUpgradeStorage(out _);
    }

    // ==========================================================
    // Начисления и траты
    // ==========================================================

    public int GetCap(string resource)
    {
        switch ((resource ?? string.Empty).ToLowerInvariant())
        {
            case "wood": return WoodCap;
            case "stone": return StoneCap;
            default: return int.MaxValue;
        }
    }

    public int GetAmount(string resource)
    {
        switch ((resource ?? string.Empty).ToLowerInvariant())
        {
            case "gold": return Gold;
            case "wood": return Wood;
            case "stone": return Stone;
            default: return 0;
        }
    }

    public bool IsAtCap(string resource)
    {
        switch ((resource ?? string.Empty).ToLowerInvariant())
        {
            case "wood": return Wood >= WoodCap;
            case "stone": return Stone >= StoneCap;
            default: return false;
        }
    }

    public int GetSpace(string resource)
    {
        switch ((resource ?? string.Empty).ToLowerInvariant())
        {
            case "wood": return Mathf.Max(0, WoodCap - Wood);
            case "stone": return Mathf.Max(0, StoneCap - Stone);
            default: return int.MaxValue;
        }
    }

    public bool CanAfford(int gold, int wood, int stone)
    {
        return Gold >= Mathf.Max(0, gold) &&
               Wood >= Mathf.Max(0, wood) &&
               Stone >= Mathf.Max(0, stone);
    }

    public bool Spend(int gold, int wood, int stone)
    {
        if (!CanAfford(gold, wood, stone)) return false;

        Gold -= Mathf.Max(0, gold);
        Wood -= Mathf.Max(0, wood);
        Stone -= Mathf.Max(0, stone);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Добавляет ресурс с учётом лимита склада. Возвращает фактически добавленное.</summary>
    public int AddResource(string type, int amount)
    {
        if (amount == 0) return 0;

        switch ((type ?? string.Empty).ToLowerInvariant())
        {
            case "gold":
            {
                int before = Gold;
                Gold = Mathf.Max(0, Gold + amount);
                int added = Gold - before;
                if (added > 0)
                {
                    YandexGamesManager.NotifyGoldEarned(added);
                }
                Changed?.Invoke();
                return added;
            }
            case "wood":
            {
                int before = Wood;
                Wood = Mathf.Clamp(Wood + amount, 0, WoodCap);
                int added = Wood - before;
                if (added != 0) Changed?.Invoke();
                return added;
            }
            case "stone":
            {
                int before = Stone;
                Stone = Mathf.Clamp(Stone + amount, 0, StoneCap);
                int added = Stone - before;
                if (added != 0) Changed?.Invoke();
                return added;
            }
            default:
                // Еды больше нет: любые старые вызовы с "food" игнорируются.
                return 0;
        }
    }

    /// <summary>Золото за убийство: обычный/элитный/мини-босс + серия убийств.</summary>
    public int AwardKillGold(int baseGold, bool isBoss)
    {
        int amount = Mathf.Max(1, baseGold);
        if (isBoss) amount *= Mathf.Max(1, Config.miniBossGoldMultiplier);

        if (Time.time <= comboExpireTime && CurrentKillCombo > 0)
        {
            CurrentKillCombo = Mathf.Min(Config.killComboMaxStacks + 1, CurrentKillCombo + 1);
        }
        else
        {
            CurrentKillCombo = 1;
        }

        comboExpireTime = Time.time + Mathf.Max(0.1f, Config.killComboWindow);

        float comboMultiplier = 1f + CurrentComboBonus;
        float upgradeMultiplier = Mathf.Max(0.1f, UpgradeSystem.GoldMultiplier);
        int finalGold = Mathf.Max(1, Mathf.RoundToInt(amount * comboMultiplier * upgradeMultiplier));

        LastKillGold = finalGold;
        Gold += finalGold;
        YandexGamesManager.NotifyGoldEarned(finalGold);
        Changed?.Invoke();
        return finalGold;
    }

#if UNITY_EDITOR
    public void SetResourcesForTests(int gold, int wood, int stone)
    {
        Gold = Mathf.Max(0, gold);
        Wood = Mathf.Clamp(wood, 0, WoodCap);
        Stone = Mathf.Clamp(stone, 0, StoneCap);
        Changed?.Invoke();
    }

    public void SetStorageTierForTests(int tier, bool saveToPrefs)
    {
        StorageTier = Mathf.Clamp(tier, 0, Mathf.Max(0, Config.maxStorageTier));
        if (saveToPrefs) SaveStorageTier();
        else PlayerPrefs.SetInt(Config.storageTierPrefKey, StorageTier);
        Changed?.Invoke();
    }
#endif
}
