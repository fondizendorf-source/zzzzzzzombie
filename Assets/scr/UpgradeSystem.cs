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
    public static float RegenMultiplier { get; private set; } = 1f;
    public static int MaxHealthBonus { get; private set; }
    public static int TotalUpgrades { get; private set; }

    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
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
        RegenMultiplier = 1f;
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

        BuildingHealth[] buildings = UnityEngine.Object.FindObjectsByType<BuildingHealth>(FindObjectsSortMode.None);
        foreach (BuildingHealth building in buildings)
        {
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

    private static void RefreshWeapon()
    {
        WeaponSystem weapons = UnityEngine.Object.FindFirstObjectByType<WeaponSystem>();
        if (weapons != null) weapons.RefreshCurrentWeapon();
    }
}
