using System;
using UnityEngine;

/// <summary>
/// Улучшения текущего забега. Работают бесконечно: каждая награда складывается
/// с предыдущими. Сбрасываются при загрузке сцены (новый забег), рекорд при этом
/// хранится отдельно в PlayerPrefs.
/// </summary>
public static class UpgradeSystem
{
    public const string BestWaveKey = "BestWave";

    public static float DamageMultiplier { get; private set; } = 1f;
    public static float AttackSpeedMultiplier { get; private set; } = 1f;
    public static float HitRadiusMultiplier { get; private set; } = 1f;
    public static float MoveSpeedMultiplier { get; private set; } = 1f;
    public static float IncomeMultiplier { get; private set; } = 1f;
    public static float GoldMultiplier { get; private set; } = 1f;
    public static float BuildingHealthMultiplier { get; private set; } = 1f;
    public static float TurretDamageMultiplier { get; private set; } = 1f;
    public static float TurretFireRateMultiplier { get; private set; } = 1f;
    public static float RegenMultiplier { get; private set; } = 1f;
    public static float RepairCostMultiplier { get; private set; } = 1f;
    public static float BuildingDamageResistance { get; private set; } = 0f;
    public static float PlayerDamageResistance { get; private set; } = 0f;
    public static float ProductionMultiplier { get; private set; } = 1f;
    public static int MaxHealthBonus { get; private set; }
    public static int TotalUpgrades { get; private set; }

    public static event Action Changed;

    #if !LAN_PROTOTYPE
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    #endif
    private static void ResetForNewRun()
    {
        ResetRun();
    }

    public static void ResetRun()
    {
        DamageMultiplier = 1f;
        AttackSpeedMultiplier = 1f;
        HitRadiusMultiplier = 1f;
        MoveSpeedMultiplier = 1f;
        IncomeMultiplier = 1f;
        GoldMultiplier = 1f;
        BuildingHealthMultiplier = 1f;
        TurretDamageMultiplier = 1f;
        TurretFireRateMultiplier = 1f;
        RegenMultiplier = 1f;
        RepairCostMultiplier = 1f;
        BuildingDamageResistance = 0f;
        PlayerDamageResistance = 0f;
        ProductionMultiplier = 1f;
        MaxHealthBonus = 0;
        TotalUpgrades = 0;

        Changed?.Invoke();
    }

    // ==========================================================
    // Применение улучшений
    // ==========================================================

    public static void AddDamage(float amount = 0.18f)
    {
        DamageMultiplier += amount;
        TotalUpgrades++;
        RefreshWeapon();
        Changed?.Invoke();
    }

    public static void AddAttackSpeed(float amount = 0.1f)
    {
        AttackSpeedMultiplier += amount;
        TotalUpgrades++;
        RefreshWeapon();
        Changed?.Invoke();
    }

    public static void AddHitRadius(float amount = 0.08f)
    {
        HitRadiusMultiplier += amount;
        TotalUpgrades++;
        RefreshWeapon();
        Changed?.Invoke();
    }

    public static void AddMaxHealth(int amount = 25)
    {
        MaxHealthBonus += amount;
        TotalUpgrades++;

        PlayerHealth health = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
        if (health != null) health.ApplyUpgradeHealth(amount);

        Changed?.Invoke();
    }

    public static void AddRegen(float amount = 0.5f)
    {
        RegenMultiplier += amount;
        TotalUpgrades++;
        Changed?.Invoke();
    }

    public static void AddMoveSpeed(float amount = 0.06f)
    {
        MoveSpeedMultiplier += amount;
        TotalUpgrades++;
        Changed?.Invoke();
    }

    public static void AddIncome(float amount = 0.2f)
    {
        IncomeMultiplier += amount;
        TotalUpgrades++;
        Changed?.Invoke();
    }

    public static void AddGold(float amount = 0.2f)
    {
        GoldMultiplier += amount;
        TotalUpgrades++;
        Changed?.Invoke();
    }

    public static void AddBuildingHealth(float amount = 0.2f)
    {
        BuildingHealthMultiplier += amount;
        TotalUpgrades++;

        var buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth building = buildings[i];
            if (building != null && building.enabled) building.ApplyUpgradeHealth();
        }

        Changed?.Invoke();
    }

    public static void AddTurretDamage(float amount = 0.2f)
    {
        TurretDamageMultiplier += amount;
        TotalUpgrades++;
        Changed?.Invoke();
    }

    public static void AddTurretFireRate(float amount = 0.08f)
    {
        TurretFireRateMultiplier += amount;
        TotalUpgrades++;
        Changed?.Invoke();
    }

    /// <summary>Снижает стоимость ремонта и мгновенно лечит часть недостающего HP всех построек.</summary>
    public static void AddRepairEfficiency(float reduction = 0.2f, float instantRepairFraction = 0.25f)
    {
        RepairCostMultiplier = Mathf.Max(0.15f, RepairCostMultiplier - Mathf.Max(0f, reduction));
        TotalUpgrades++;

        if (instantRepairFraction > 0f)
        {
            var buildings = BuildingHealth.ActiveBuildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                BuildingHealth building = buildings[i];
                if (building != null && !building.IsDestroyed)
                    building.RepairMissingFraction(instantRepairFraction);
            }
        }

        Changed?.Invoke();
    }

    public static void AddBuildingResistance(float amount = 0.1f)
    {
        BuildingDamageResistance = Mathf.Clamp(BuildingDamageResistance + Mathf.Max(0f, amount), 0f, 0.8f);
        TotalUpgrades++;
        Changed?.Invoke();
    }

    public static void AddPlayerResistance(float amount = 0.08f)
    {
        PlayerDamageResistance = Mathf.Clamp(PlayerDamageResistance + Mathf.Max(0f, amount), 0f, 0.75f);
        TotalUpgrades++;
        Changed?.Invoke();
    }

    public static void AddProduction(float amount = 0.25f)
    {
        ProductionMultiplier += amount;
        TotalUpgrades++;
        Changed?.Invoke();
    }

    private static void RefreshWeapon()
    {
        WeaponSystem weapons = UnityEngine.Object.FindFirstObjectByType<WeaponSystem>();
        if (weapons != null) weapons.RefreshCurrentWeapon();
    }

#if UNITY_EDITOR
    public static void SetTotalUpgradesForTests(int value)
    {
        TotalUpgrades = Mathf.Max(0, value);
    }
#endif
}
