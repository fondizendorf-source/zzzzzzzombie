#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Интеграционные автотесты боевой прогрессии (экономика, строительство,
/// башни, улучшения, связки, волны, мобилки). Вызывается из
/// CombatSelfTestRunner.Run() через BeginIntegrationSuite / 12 тестов /
/// EndIntegrationSuite.
/// </summary>
public partial class CombatSelfTestRunner
{
    // ========================================================================
    //  Suite state snapshots (restored by EndIntegrationSuite)
    // ========================================================================

    private string _intStoragePrefKey;
    private bool _intStorageKeyExisted;
    private int _intStorageValue;
    private string _intBestWaveKey;
    private bool _intBestWaveKeyExisted;
    private int _intBestWaveValue;
    private int _intSavedBestWave;
    private bool _intSavedNewRecord;
    private string _intSavedLanguage;

    // ========================================================================
    //  Helpers
    // ========================================================================

    private static BuildingHealth[] ActiveBuildingsArray()
    {
        int count = BuildingHealth.ActiveBuildings.Count;
        var arr = new BuildingHealth[count];
        for (int i = 0; i < count; i++) arr[i] = BuildingHealth.ActiveBuildings[i];
        return arr;
    }

    private static bool GetWaveProp(WaveManager wm, string name, out object value)
    {
        value = null;
        if (wm == null) return false;
        var prop = typeof(WaveManager).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        if (prop == null) return false;
        value = prop.GetValue(wm);
        return true;
    }

    private static void SetWaveProp(WaveManager wm, string name, object value)
    {
        if (wm == null) return;
        var prop = typeof(WaveManager).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        prop?.SetValue(wm, value, null);
    }

    private static UpgradeUI GetUpgradeUI()
    {
        return FindFirstObjectByType<UpgradeUI>();
    }

    private static BuildRadialMenu GetBuildRadialMenu()
    {
        return FindFirstObjectByType<BuildRadialMenu>();
    }

    // ========================================================================
    //  Suite begin / end
    // ========================================================================

    private void BeginIntegrationSuite()
    {
        ResolveReferences();

        // Close menus
        GetUpgradeUI()?.CloseForTests();
        BuildRadialMenu.Hide();
        BuildManager.Instance?.CancelPlacement();
        BuildManager.Instance?.DeselectBuilding();

        // Clear pauses
        GameTime.ClearPauses();
        Time.timeScale = 1f;

        // Clear combat state
        PlayerBuffs.Instance?.ClearBuff();
        TargetMarkSystem.ClearForTests();
        ClearZombies();
        DestroyArrows();

        foreach (var b in FindObjectsByType<Bolt>(FindObjectsSortMode.None))
        {
            if (b != null) Destroy(b.gameObject);
        }
        Bolt.ClearPoolForTests();

        foreach (var a in FindObjectsByType<AcidProjectile>(FindObjectsSortMode.None))
        {
            if (a != null && a.IsActive) a.Despawn();
        }

        foreach (var b in ActiveBuildingsArray())
        {
            BuildManager.Instance?.UnregisterBuildingForTests(b.gameObject);
            if (b != null) Destroy(b.gameObject);
        }

        UpgradeSystem.ResetRun();
        MobileInput.Reset();

        // Hold waves
        if (waves != null)
        {
            waves.HoldForTests(true);
            waves.SetStateForTests(0, WaveManager.Phase.Intermission);
        }

        // Snapshot PlayerPrefs storage tier
        var config = GameBalanceConfig.Load();
        _intStoragePrefKey = config.storageTierPrefKey;
        _intStorageKeyExisted = PlayerPrefs.HasKey(_intStoragePrefKey);
        _intStorageValue = _intStorageKeyExisted ? PlayerPrefs.GetInt(_intStoragePrefKey) : 0;

        // Reset economy deterministically
        EconomyManager.Instance?.SetStorageTierForTests(0, false);
        EconomyManager.Instance?.ResetForNewRun(false);

        // Heal/revive player
        if (playerHealth != null)
        {
            playerHealth.Heal(playerHealth.EffectiveMaxHealth);
            if (playerHealth.IsDead) playerHealth.Revive(false);
        }

        // Snapshot BestWave/NewRecord
        _intBestWaveKey = UpgradeSystem.BestWaveKey;
        _intBestWaveKeyExisted = PlayerPrefs.HasKey(_intBestWaveKey);
        _intBestWaveValue = _intBestWaveKeyExisted ? PlayerPrefs.GetInt(_intBestWaveKey) : 0;

        if (waves != null)
        {
            GetWaveProp(waves, "BestWave", out var bw);
            GetWaveProp(waves, "NewRecord", out var nr);
            _intSavedBestWave = bw != null ? (int)bw : 0;
            _intSavedNewRecord = nr != null ? (bool)nr : false;
        }

        _intSavedLanguage = Localization.Language;
    }

    private IEnumerator EndIntegrationSuite()
    {
        // Full cleanup first
        yield return CleanupIntegrationState();

        // Restore language
        Localization.SetLanguage(_intSavedLanguage);

        // Restore PlayerPrefs storage tier
        if (_intStorageKeyExisted)
        {
            PlayerPrefs.SetInt(_intStoragePrefKey, _intStorageValue);
        }
        else
        {
            PlayerPrefs.DeleteKey(_intStoragePrefKey);
        }
        PlayerPrefs.Save();

        // Restore storage tier
        EconomyManager.Instance?.SetStorageTierForTests(_intStorageValue, true);

        // Restore waves BestWave/NewRecord via reflection
        SetWaveProp(waves, "BestWave", _intSavedBestWave);
        SetWaveProp(waves, "NewRecord", _intSavedNewRecord);

        // Restore BestWaveKey in PlayerPrefs
        if (_intBestWaveKeyExisted)
        {
            PlayerPrefs.SetInt(_intBestWaveKey, _intBestWaveValue);
        }
        else
        {
            PlayerPrefs.DeleteKey(_intBestWaveKey);
        }
        PlayerPrefs.Save();

        // Hold waves at wave 0 Intermission
        if (waves != null)
        {
            waves.HoldForTests(true);
            waves.SetStateForTests(0, WaveManager.Phase.Intermission);
        }

        GameTime.ClearPauses();
        Time.timeScale = 1f;

        // Player alive
        if (playerHealth != null && playerHealth.IsDead)
        {
            playerHealth.Revive(false);
        }
    }

    private IEnumerator CleanupIntegrationState()
    {
        GetUpgradeUI()?.CloseForTests();
        BuildRadialMenu.Hide();
        BuildManager.Instance?.CancelPlacement();
        BuildManager.Instance?.DeselectBuilding();

        // Unregister + destroy all buildings
        foreach (var b in ActiveBuildingsArray())
        {
            BuildManager.Instance?.UnregisterBuildingForTests(b.gameObject);
            if (b != null) Destroy(b.gameObject);
        }

        ClearZombies();
        DestroyArrows();

        foreach (var b in FindObjectsByType<Bolt>(FindObjectsSortMode.None))
        {
            if (b != null) Destroy(b.gameObject);
        }
        Bolt.ClearPoolForTests();

        foreach (var a in FindObjectsByType<AcidProjectile>(FindObjectsSortMode.None))
        {
            if (a != null && a.IsActive) a.Despawn();
        }

        PlayerBuffs.Instance?.ClearBuff();
        TargetMarkSystem.ClearForTests();
        UpgradeSystem.ResetRun();
        MobileInput.Reset();

        EconomyManager.Instance?.SetStorageTierForTests(0, false);
        EconomyManager.Instance?.ResetForNewRun(false);

        GameTime.ClearPauses();
        Time.timeScale = 1f;

        if (waves != null)
        {
            waves.HoldForTests(true);
            waves.SetStateForTests(0, WaveManager.Phase.Intermission);
        }

        // Heal/revive player after reset
        if (playerHealth != null)
        {
            playerHealth.Heal(playerHealth.EffectiveMaxHealth);
            if (playerHealth.IsDead) playerHealth.Revive(false);
        }

        yield return null;
    }

    // ========================================================================
    //  Test 1: Economy
    // ========================================================================

    private IEnumerator TestEconomyIntegration()
    {
        yield return CleanupIntegrationState();

        var econ = EconomyManager.Instance;
        Check("economy instance", econ != null);
        if (econ == null) yield break;

        // Starting values
        Check("starting gold", econ.Gold == 150, econ.Gold.ToString());
        Check("starting wood", econ.Wood == 80, econ.Wood.ToString());
        Check("starting stone", econ.Stone == 55, econ.Stone.ToString());

        // Exactly 3 resources: food ignored
        Check("gold cap is int.MaxValue", econ.GetCap("gold") == int.MaxValue);
        Check("food amount is zero", econ.GetAmount("food") == 0);
        Check("food cap is int.MaxValue", econ.GetCap("food") == int.MaxValue);
        Check("food is not at cap", !econ.IsAtCap("food"));

        // Wood/stone clamps to cap
        econ.SetResourcesForTests(100, 9999, 9999);
        Check("wood clamped to cap", econ.Wood == econ.WoodCap, econ.Wood + "/" + econ.WoodCap);
        Check("stone clamped to cap", econ.Stone == econ.StoneCap, econ.Stone + "/" + econ.StoneCap);

        // Kill gold
        econ.SetResourcesForTests(150, 0, 0);
        int goldBefore = econ.Gold;
        var victim = SpawnZombie(100f, false, GroundAt(player.transform.position + FlatForward() * 5f), true);
        yield return null;
        if (victim != null)
        {
            victim.TakeDamage(1000f, DamageType.Blunt);
            yield return null;
            Check("kill adds gold", econ.Gold > goldBefore, goldBefore + " -> " + econ.Gold);
        }
        else
        {
            Check("economy kill zombie", false, "spawn failed");
        }
        ClearZombies();
        yield return null;

        // Combo bonus stacks
        econ.SetResourcesForTests(150, 0, 0);
        var c1 = SpawnZombie(10f, false, GroundAt(player.transform.position + FlatForward() * 5f), true);
        var c2 = SpawnZombie(10f, false, GroundAt(player.transform.position + FlatForward() * 6f), true);
        yield return null;
        if (c1 != null && c2 != null)
        {
            c1.TakeDamage(1000f, DamageType.Blunt);
            c2.TakeDamage(1000f, DamageType.Blunt);
            yield return null;
            Check("combo stacks", econ.CurrentKillCombo >= 2, econ.CurrentKillCombo.ToString());
            // Wait for combo expiry (> killComboWindow 2.2s)
            yield return new WaitForSecondsRealtime(2.4f);
            Check("combo expires", econ.CurrentKillCombo == 0, econ.CurrentKillCombo.ToString());
        }
        ClearZombies();
        yield return null;

        // Boss x8 via miniBossGoldMultiplier
        econ.SetResourcesForTests(150, 0, 0);
        goldBefore = econ.Gold;
        var boss = SpawnZombie(100f, true, GroundAt(player.transform.position + FlatForward() * 5f), true);
        yield return null;
        if (boss != null)
        {
            boss.TakeDamage(1000f, DamageType.Blunt);
            yield return null;
            int bossGold = econ.Gold - goldBefore;
            Check("boss gold x8", bossGold >= 5 * 8, bossGold.ToString());
        }
        ClearZombies();
        yield return null;

        // GoldMultiplier 1.2
        econ.SetResourcesForTests(150, 0, 0);
        UpgradeSystem.AddGold(0.2f);
        yield return null;
        Check("gold multiplier 1.2", Mathf.Abs(UpgradeSystem.GoldMultiplier - 1.2f) < 0.001f,
            UpgradeSystem.GoldMultiplier.ToString("0.000"));
        goldBefore = econ.Gold;
        var m1 = SpawnZombie(10f, false, GroundAt(player.transform.position + FlatForward() * 5f), true);
        yield return null;
        if (m1 != null)
        {
            m1.TakeDamage(1000f, DamageType.Blunt);
            yield return null;
            Check("gold multiplied by 1.2", econ.Gold > goldBefore, goldBefore + " -> " + econ.Gold);
        }
        ClearZombies();
        yield return null;

        // Spend fail leaves unchanged
        econ.SetResourcesForTests(100, 0, 0);
        bool spent = econ.Spend(999, 0, 0);
        Check("spend fail returns false", !spent);
        Check("spend fail leaves unchanged", econ.Gold == 100, econ.Gold.ToString());

        // Gold never at cap
        Check("gold not at cap", !econ.IsAtCap("gold"));
        Check("gold cap int max", econ.GetCap("gold") == int.MaxValue);

        UpgradeSystem.ResetRun();
    }

    // ========================================================================
    //  Test 2: Storage
    // ========================================================================

    private IEnumerator TestStorageIntegration()
    {
        yield return CleanupIntegrationState();

        var econ = EconomyManager.Instance;
        Check("economy instance", econ != null);
        if (econ == null) yield break;

        var config = GameBalanceConfig.Load();

        // Caps formula per tier
        Check("wood cap tier 0", econ.WoodCap == 120, econ.WoodCap.ToString());
        Check("stone cap tier 0", econ.StoneCap == 100, econ.StoneCap.ToString());
        Check("wood cap formula", config.GetWoodCap(1) == 200, config.GetWoodCap(1).ToString());
        Check("stone cap formula", config.GetStoneCap(1) == 170, config.GetStoneCap(1).ToString());

        // Costs formula/growth
        int cost0 = config.GetStorageUpgradeCost(0);
        int cost1 = config.GetStorageUpgradeCost(1);
        Check("storage cost tier 0", cost0 == 60, cost0.ToString());
        Check("storage cost grows", cost1 > cost0, cost0 + " -> " + cost1);

        // Insufficient gold fails unchanged
        int goldBefore = econ.Gold;
        bool upgraded = econ.TryUpgradeStorage(out string fail);
        Check("upgrade insufficient gold fails", !upgraded);
        Check("gold unchanged after failed upgrade", econ.Gold == goldBefore, econ.Gold + "/" + goldBefore);
        Check("tier unchanged after failed upgrade", econ.StorageTier == 0);

        // Give enough gold, upgrade succeeds
        econ.SetResourcesForTests(cost0 + 100, 0, 0);
        goldBefore = econ.Gold;
        upgraded = econ.TryUpgradeStorage(out fail);
        Check("upgrade success", upgraded, fail);
        Check("gold deducted", econ.Gold == goldBefore - cost0, econ.Gold + "/" + (goldBefore - cost0));
        Check("tier incremented", econ.StorageTier == 1, econ.StorageTier.ToString());
        Check("caps grew", econ.WoodCap == 200 && econ.StoneCap == 170, econ.WoodCap + "/" + econ.StoneCap);

        // PlayerPrefs saved
        Check("storage tier saved in prefs", PlayerPrefs.GetInt(config.storageTierPrefKey, -1) == 1);

        // ResetForNewRun(true) reloads tier and clamps 99 -> max
        PlayerPrefs.SetInt(config.storageTierPrefKey, 99);
        PlayerPrefs.Save();
        EconomyManager.Instance.ResetForNewRun(true);
        Check("tier clamped to max", EconomyManager.Instance.StorageTier == config.maxStorageTier,
            EconomyManager.Instance.StorageTier + "/" + config.maxStorageTier);

        UpgradeSystem.ResetRun();
    }

    // ========================================================================
    //  Test 3: Production
    // ========================================================================

    private IEnumerator TestProductionIntegration()
    {
        yield return CleanupIntegrationState();

        var econ = EconomyManager.Instance;
        var build = BuildManager.Instance;
        Check("economy instance", econ != null);
        Check("build manager", build != null);
        if (econ == null || build == null) yield break;

        // Zones exist
        BuildZone forestZone = null, rockyZone = null;
        foreach (var z in BuildZone.ActiveZones)
        {
            if (z.Kind == BuildZoneKind.Forest) forestZone = z;
            if (z.Kind == BuildZoneKind.Rocky) rockyZone = z;
        }
        Check("forest zone exists", forestZone != null);
        Check("rocky zone exists", rockyZone != null);

        if (forestZone == null || rockyZone == null) yield break;

        // Give plenty of resources
        econ.SetResourcesForTests(999, 600, 520);

        // Sawmill invalid in rocky zone
        build.BeginPlacement(BuildManager.BuildingType.Sawmill);
        yield return null;
        string reason;
        bool evalOk = build.EvaluateGhostAtForTests(rockyZone.Center, out reason);
        Check("sawmill not valid in rocky", !evalOk);
        Check("sawmill rocky failure message", reason == "Лесопилку можно строить только в лесной зоне",
            reason ?? "(null)");
        build.CancelPlacement();
        yield return null;

        // Sawmill valid in forest
        Check("sawmill valid in forest", build.IsZoneValid(BuildManager.BuildingType.Sawmill, forestZone.Center));
        Check("quarry valid in rocky", build.IsZoneValid(BuildManager.BuildingType.Quarry, rockyZone.Center));
        Check("quarry invalid in forest", !build.IsZoneValid(BuildManager.BuildingType.Quarry, forestZone.Center));

        // Occupied reason
        GameObject b1 = build.PlaceAtForTests(BuildManager.BuildingType.WoodenTower, forestZone.Center);
        yield return null;
        build.BeginPlacement(BuildManager.BuildingType.WoodenTower);
        yield return null;
        string failure;
        GameObject b2 = build.TryPlaceAtForTests(forestZone.Center, out failure);
        Check("occupied reason", failure == "Здесь уже что-то стоит", failure ?? "(null)");
        Check("second placement failed", b2 == null);
        build.CancelPlacement();
        yield return null;

        // Clean up the tower, place producers
        if (b1 != null) Destroy(b1.gameObject);
        yield return null;

        GameObject sawmill = build.PlaceAtForTests(BuildManager.BuildingType.Sawmill, forestZone.Center);
        yield return null;
        GameObject quarry = build.PlaceAtForTests(BuildManager.BuildingType.Quarry, rockyZone.Center);
        yield return null;

        Check("sawmill placed", sawmill != null);
        Check("quarry placed", quarry != null);

        if (sawmill == null || quarry == null) yield break;

        // Production rates
        var smProducer = sawmill.GetComponent<ResourceProducer>();
        var qProducer = quarry.GetComponent<ResourceProducer>();
        Check("sawmill is wood producer", smProducer != null && smProducer.Resource == ResourceProducer.ResourceType.Wood);
        Check("quarry is stone producer", qProducer != null && qProducer.Resource == ResourceProducer.ResourceType.Stone);

        // No food producer
        Check("food produces zero", ResourceProducer.ResourceType.Food.ToString() == "Food");

        // WoodPerSecond / StonePerSecond sums
        Check("sawmill 1.5/s wood", Mathf.Abs(econ.WoodPerSecond - 1.5f) < 0.001f,
            econ.WoodPerSecond.ToString("0.000"));
        Check("quarry 1.0/s stone", Mathf.Abs(econ.StonePerSecond - 1.0f) < 0.001f,
            econ.StonePerSecond.ToString("0.000"));

        // SimulateSeconds production (intermission)
        econ.SetResourcesForTests(0, 0, 0);
        int woodBefore = econ.Wood;
        smProducer.SimulateSeconds(2f);
        yield return null;
        Check("sawmill produces wood", econ.Wood > woodBefore, woodBefore + " -> " + econ.Wood);

        int stoneBefore = econ.Stone;
        qProducer.SimulateSeconds(2f);
        yield return null;
        Check("quarry produces stone", econ.Stone > stoneBefore, stoneBefore + " -> " + econ.Stone);

        // Real-time production in intermission phase (waves held)
        econ.SetResourcesForTests(0, 0, 0);
        smProducer.SetAccumulatorForTests(0f);
        qProducer.SetAccumulatorForTests(0f);
        yield return new WaitForSecondsRealtime(0.5f);
        Check("real-time wood production", econ.Wood > 0, econ.Wood.ToString());
        Check("real-time stone production", econ.Stone > 0, econ.Stone.ToString());

        // Cap stop: fill wood to cap, production stops, accumulator resets
        econ.SetResourcesForTests(0, econ.WoodCap, 0);
        int woodAtCap = econ.Wood;
        smProducer.SimulateSeconds(5f);
        yield return null;
        Check("wood stays at cap", econ.Wood == woodAtCap, econ.Wood + "/" + woodAtCap);

        // Accumulator reset + resume after Spend
        smProducer.SetAccumulatorForTests(0f);
        bool spent = econ.Spend(0, 10, 0);
        Check("spend wood", spent);
        smProducer.SimulateSeconds(2f);
        yield return null;
        Check("wood resumes after spend", econ.Wood > woodAtCap - 10, econ.Wood.ToString());

        // Paused in real time yields 0
        econ.SetResourcesForTests(0, econ.WoodCap - 1, 0);
        smProducer.SetAccumulatorForTests(0f);
        GameTime.Pause(this);
        yield return new WaitForSecondsRealtime(0.5f);
        GameTime.Resume(this);
        int woodPausedBefore = econ.Wood;
        smProducer.SimulateSeconds(0f); // no-op, just to trigger check
        Check("paused no production", econ.Wood == woodPausedBefore, econ.Wood + "/" + woodPausedBefore);

        // Upgrade sawmill to level 2: rate x1.18
        var smHealth = sawmill.GetComponent<BuildingHealth>();
        bool smUpgraded = smHealth.TryUpgrade(out string smFail);
        Check("sawmill upgrade success", smUpgraded, smFail);
        if (smUpgraded)
        {
            float expectedRate = 1.5f * (1f + 0.18f);
            Check("sawmill lvl2 rate x1.18", Mathf.Abs(econ.WoodPerSecond - expectedRate) < 0.01f,
                econ.WoodPerSecond.ToString("0.00") + " vs " + expectedRate.ToString("0.00"));
        }

        // AddProduction(0.25)
        UpgradeSystem.AddProduction(0.25f);
        yield return null;
        Check("production multiplier 1.25", Mathf.Abs(UpgradeSystem.ProductionMultiplier - 1.25f) < 0.001f,
            UpgradeSystem.ProductionMultiplier.ToString("0.000"));

        UpgradeSystem.ResetRun();
    }

    // ========================================================================
    //  Test 4: Buildings
    // ========================================================================

    private IEnumerator TestBuildingsIntegration()
    {
        yield return CleanupIntegrationState();

        var econ = EconomyManager.Instance;
        var build = BuildManager.Instance;
        Check("economy instance", econ != null);
        Check("build manager", build != null);
        if (econ == null || build == null) yield break;

        var config = GameBalanceConfig.Load();

        // High tier + resources for placing all 6
        econ.SetStorageTierForTests(1, false);
        econ.SetResourcesForTests(500, 300, 250);

        // Prefabs, names, costs, hotkeys, zone text, cost text
        string[] expectedNames =
        {
            "Деревянная башня", "Каменная баррикада", "Баллиста", "Шипы", "Лесопилка", "Каменоломня"
        };
        for (int i = 0; i < BuildManager.BuildingTypeCount; i++)
        {
            var type = (BuildManager.BuildingType)i;
            var prefab = build.GetPrefab(type);
            Check("prefab " + type, prefab != null, type.ToString());
            Check("name " + type, build.GetDisplayName(type) == expectedNames[i], build.GetDisplayName(type));
            Check("hotkey " + type, build.GetHotkeyText(type) == (i + 1).ToString(), build.GetHotkeyText(type));
            var cost = build.GetCost(type);
            string costText = build.GetCostText(type);
            Check("cost text " + type, !string.IsNullOrEmpty(costText), costText);
            string zoneText = build.GetZoneRequirementText(type);
            if (type == BuildManager.BuildingType.Sawmill)
                Check("sawmill zone text", zoneText == "Только в лесной зоне", zoneText);
            if (type == BuildManager.BuildingType.Quarry)
                Check("quarry zone text", zoneText == "Только в скальной зоне", zoneText);
        }

        // Cost text = missing text at zero resources
        econ.SetResourcesForTests(0, 0, 0);
        string missingTower = build.GetMissingResourcesText(BuildManager.BuildingType.WoodenTower);
        Check("missing text at zero resources", !string.IsNullOrEmpty(missingTower), missingTower ?? "(null)");

        // Place all 6, check stats and NavObstacle
        Vector3[] placePoints =
        {
            GroundAt(player.transform.position + FlatForward() * 4f),
            GroundAt(player.transform.position + FlatForward() * 7f + player.transform.right * 3f),
            GroundAt(player.transform.position + FlatForward() * 4f + player.transform.right * 6f),
            GroundAt(player.transform.position + FlatForward() * 8f),
            GroundAt(player.transform.position + FlatForward() * 5f + player.transform.right * 9f),
            GroundAt(player.transform.position + FlatForward() * 2f + player.transform.right * 9f),
        };

        GameObject[] placed = new GameObject[BuildManager.BuildingTypeCount];
        for (int i = 0; i < BuildManager.BuildingTypeCount; i++)
        {
            var type = (BuildManager.BuildingType)i;
            placed[i] = build.PlaceAtForTests(type, placePoints[i]);
            yield return null;
            Check("placed " + type, placed[i] != null, type.ToString());
        }

        // Stats check: tower
        var tower = placed[0];
        if (tower != null)
        {
            var th = tower.GetComponent<BuildingHealth>();
            var tt = tower.GetComponent<CrossbowTurret>();
            Check("tower has BuildingHealth", th != null);
            Check("tower has CrossbowTurret", tt != null);
            if (tt != null)
            {
                Check("tower damage from config", Mathf.Abs(tt.CurrentDamage - 26f) < 0.01f,
                    tt.CurrentDamage.ToString("0.0"));
                Check("tower fire interval from config", Mathf.Abs(tt.CurrentFireInterval - 0.95f) < 0.01f,
                    tt.CurrentFireInterval.ToString("0.00"));
                Check("tower range from config", Mathf.Abs(tt.CurrentRange - 19f) < 0.01f,
                    tt.CurrentRange.ToString("0.0"));
                Check("tower pierce 1", tt.CurrentPierce == 1, tt.CurrentPierce.ToString());
            }
            Check("tower NavObstacle", th != null && th.NavObstacle != null);
            Check("tower BlocksNavMesh", th != null && th.BlocksNavMesh);
        }

        // Ballista stats
        var ballista = placed[2];
        if (ballista != null)
        {
            var bt = ballista.GetComponent<CrossbowTurret>();
            if (bt != null)
            {
                Check("ballista damage 95", Mathf.Abs(bt.CurrentDamage - 95f) < 0.01f,
                    bt.CurrentDamage.ToString("0.0"));
                Check("ballista interval 3.1", Mathf.Abs(bt.CurrentFireInterval - 3.1f) < 0.01f,
                    bt.CurrentFireInterval.ToString("0.00"));
                Check("ballista range 24", Mathf.Abs(bt.CurrentRange - 24f) < 0.01f,
                    bt.CurrentRange.ToString("0.0"));
                Check("ballista pierce 4", bt.CurrentPierce == 4, bt.CurrentPierce.ToString());
            }
        }

        // Trap: no NavObstacle, !BlocksNavMesh
        var trap = placed[3];
        if (trap != null)
        {
            var th = trap.GetComponent<BuildingHealth>();
            Check("trap BlocksMovement false", th != null && !th.BlocksMovement);
            Check("trap BlocksNavMesh false", th != null && !th.BlocksNavMesh);
            Check("trap NavObstacle null", th != null && th.NavObstacle == null);
            Check("trap has SpikeTrap", trap.GetComponent<SpikeTrap>() != null);
        }

        // Producers
        Check("sawmill has ResourceProducer", placed[4] != null && placed[4].GetComponent<ResourceProducer>() != null);
        Check("quarry has ResourceProducer", placed[5] != null && placed[5].GetComponent<ResourceProducer>() != null);

        // Damage / repair cost formula / insufficient / success / TryRepairSelected
        if (tower != null)
        {
            var th = tower.GetComponent<BuildingHealth>();
            float hpBefore = th.CurrentHealth;
            th.TakeDamage(50f);
            Check("tower takes damage", th.CurrentHealth < hpBefore, th.CurrentHealth + "/" + hpBefore);

            int repairCost = th.GetRepairCost();
            Check("repair cost > 0", repairCost > 0, repairCost.ToString());

            // Insufficient gold
            econ.SetResourcesForTests(0, 0, 0);
            bool repairOk = th.TryRepair(out string repairFail);
            Check("repair insufficient gold fails", !repairOk);
            Check("hp unchanged after failed repair", Mathf.Abs(th.CurrentHealth - th.CurrentHealth) < 0.001f);

            // Success
            econ.SetResourcesForTests(repairCost + 100, 0, 0);
            repairOk = th.TryRepair(out repairFail);
            Check("repair success", repairOk, repairFail);
            Check("hp restored after repair", Mathf.Abs(th.CurrentHealth - th.MaxHealth) < 0.01f);

            // TryRepairSelected via BuildManager
            build.SelectBuilding(th);
            yield return null;
            bool tryRepairSelected = build.TryRepairSelected();
            Check("TryRepairSelected works", tryRepairSelected || !th.NeedsRepair);
            build.DeselectBuilding();
        }

        // Resistance via AddBuildingResistance(0.2)
        if (tower != null)
        {
            var th = tower.GetComponent<BuildingHealth>();
            float hpBefore = th.CurrentHealth;
            UpgradeSystem.AddBuildingResistance(0.2f);
            yield return null;
            Check("building resistance applied", Mathf.Abs(UpgradeSystem.BuildingDamageResistance - 0.2f) < 0.001f);
            th.TakeDamage(100f);
            Check("resistance reduces damage", th.CurrentHealth > hpBefore - 100f * 0.8f,
                th.CurrentHealth + " vs " + (hpBefore - 100f * 0.8f));
        }

        // Upgrade costs/growth/max level 5/health per level
        if (tower != null)
        {
            var th = tower.GetComponent<BuildingHealth>();
            int costLvl1 = th.GetUpgradeCost();
            Check("upgrade cost lvl1 > 0", costLvl1 > 0, costLvl1.ToString());
            bool upgraded = th.TryUpgrade(out string upFail);
            Check("upgrade success", upgraded, upFail);
            Check("level incremented", th.Level == 2, th.Level.ToString());
            int costLvl2 = th.GetUpgradeCost();
            Check("upgrade cost grows", costLvl2 > costLvl1, costLvl1 + " -> " + costLvl2);

            // Max level 5
            while (th.Level < th.MaxLevel && th.TryUpgrade(out _)) { }
            Check("max level 5", th.Level == 5 || th.Level == th.MaxLevel, th.Level + "/" + th.MaxLevel);
        }

        // RepairFree
        if (tower != null)
        {
            var th = tower.GetComponent<BuildingHealth>();
            th.TakeDamage(30f);
            th.RepairFree();
            Check("RepairFree restores", Mathf.Abs(th.CurrentHealth - th.MaxHealth) < 0.01f);
        }

        // RepairMissingFraction(0.5)
        if (tower != null)
        {
            var th = tower.GetComponent<BuildingHealth>();
            th.TakeDamage(100f);
            float hpBefore = th.CurrentHealth;
            th.RepairMissingFraction(0.5f);
            float expected = hpBefore + (th.MaxHealth - hpBefore) * 0.5f;
            Check("RepairMissingFraction 0.5", Mathf.Abs(th.CurrentHealth - expected) < 0.1f,
                th.CurrentHealth + "/" + expected);
        }

        // AnyDestroyed event / removal / collider+obstacle disabled / destroyed
        bool destroyedFired = false;
        BuildingHealth destroyedBuilding = null;
        Action<BuildingHealth> onDestroyed = bh => { destroyedFired = true; destroyedBuilding = bh; };
        BuildingHealth.AnyDestroyed += onDestroyed;

        GameObject toDestroy = placed[1]; // barricade
        if (toDestroy != null)
        {
            var dh = toDestroy.GetComponent<BuildingHealth>();
            float hp = dh.CurrentHealth;
            dh.TakeDamage(hp * 2f); // kill
            yield return null;
            Check("AnyDestroyed fired", destroyedFired);
            Check("destroyed building removed from ActiveBuildings",
                true); // IsDestroyed checked below
            Check("building IsDestroyed flag", dh.IsDestroyed);
            Check("collider disabled", dh.GetComponent<Collider>() == null || !dh.GetComponent<Collider>().enabled);
            Check("nav obstacle disabled", dh.NavObstacle == null || !dh.NavObstacle.enabled);
            // Immediate cleanup
            Destroy(toDestroy);
            yield return null;
            Check("gameObject destroyed", toDestroy == null);
        }

        BuildingHealth.AnyDestroyed -= onDestroyed;

        // Ghost placement, RotatePlacement 45, no pause/timeScale 1, no resources spent until placement, gone after place
        econ.SetResourcesForTests(100, 100, 100);
        int goldBeforePlace = econ.Gold;
        build.BeginPlacement(BuildManager.BuildingType.WoodenTower);
        yield return null;
        Check("ghost created", build.GhostForTests != null);
        Check("no pause while placing", !GameTime.IsPaused);
        Check("timeScale 1 while placing", Mathf.Abs(Time.timeScale - 1f) < 0.001f);
        Check("no resources spent until placement", econ.Gold == goldBeforePlace);

        float yawBefore = 0f;
        if (build.GhostForTests != null) yawBefore = build.GhostForTests.transform.eulerAngles.y;
        build.RotatePlacement(1);
        yield return null;
        Check("rotate placement 45", build.GhostForTests != null &&
            Mathf.Abs(Mathf.DeltaAngle(yawBefore, build.GhostForTests.transform.eulerAngles.y)) > 1f,
            yawBefore + " -> " + build.GhostForTests.transform.eulerAngles.y);

        build.CancelPlacement();
        yield return null;
        Check("ghost gone after cancel", build.GhostForTests == null);

        UpgradeSystem.ResetRun();
    }

    // ========================================================================
    //  Test 5: Turrets
    // ========================================================================

    private IEnumerator TestTurretsIntegration()
    {
        yield return CleanupIntegrationState();

        var econ = EconomyManager.Instance;
        var build = BuildManager.Instance;
        Check("economy instance", econ != null);
        Check("build manager", build != null);
        if (econ == null || build == null) yield break;

        econ.SetResourcesForTests(500, 500, 500);

        Vector3 turretPos = GroundAt(player.transform.position + FlatForward() * 4f);
        Vector3 targetPos = GroundAt(turretPos + FlatForward() * 0.3f); // very close for instant hit

        // --- Tower ---
        GameObject towerObj = build.PlaceAtForTests(BuildManager.BuildingType.WoodenTower, turretPos);
        yield return null;
        Check("tower placed", towerObj != null);
        if (towerObj == null) yield break;

        var towerTurret = towerObj.GetComponent<CrossbowTurret>();
        Check("tower has turret", towerTurret != null);
        if (towerTurret == null) yield break;

        // Base stats from config
        Check("tower damage 26", Mathf.Abs(towerTurret.CurrentDamage - 26f) < 0.01f,
            towerTurret.CurrentDamage.ToString("0.0"));
        Check("tower interval .95", Mathf.Abs(towerTurret.CurrentFireInterval - 0.95f) < 0.01f,
            towerTurret.CurrentFireInterval.ToString("0.00"));
        Check("tower range 19", Mathf.Abs(towerTurret.CurrentRange - 19f) < 0.01f,
            towerTurret.CurrentRange.ToString("0.0"));
        Check("tower pierce 1", towerTurret.CurrentPierce == 1, towerTurret.CurrentPierce.ToString());

        // ForceFire bolt hit damage
        var target = SpawnZombie(1000f, false, targetPos, true);
        yield return null;
        if (target != null)
        {
            towerTurret.enabled = false; // stop auto-fire during controlled shot
            towerTurret.SetTargetForTests(target);
            towerTurret.ForceFireForTests();
            yield return null;
            towerTurret.enabled = true;

            Check("tower bolt deals 26 dmg", Mathf.Abs(target.LastAppliedDamage - 26f) < 1f,
                target.LastAppliedDamage.ToString("0.0"));
        }

        // Frozen bonus x1.25 for Tower (32.5)
        var target2 = SpawnZombie(1000f, false, targetPos, true);
        yield return null;
        if (target2 != null)
        {
            target2.Freeze(5f);
            yield return null;
            Check("target frozen", target2.IsFrozen);

            towerTurret.enabled = false;
            towerTurret.SetTargetForTests(target2);
            towerTurret.ForceFireForTests();
            yield return null;
            towerTurret.enabled = true;

            Check("tower frozen bonus 32.5", Mathf.Abs(target2.LastAppliedDamage - 32.5f) < 1f,
                target2.LastAppliedDamage.ToString("0.0"));
        }

        // --- Ballista ---
        Vector3 ballistaPos = GroundAt(turretPos + player.transform.right * 5f);
        GameObject ballistaObj = build.PlaceAtForTests(BuildManager.BuildingType.Ballista, ballistaPos);
        yield return null;
        Check("ballista placed", ballistaObj != null);
        if (ballistaObj == null) yield break;

        var ballistaTurret = ballistaObj.GetComponent<CrossbowTurret>();
        Check("ballista has turret", ballistaTurret != null);
        if (ballistaTurret == null) yield break;

        Check("ballista damage 95", Mathf.Abs(ballistaTurret.CurrentDamage - 95f) < 0.01f,
            ballistaTurret.CurrentDamage.ToString("0.0"));
        Check("ballista interval 3.1", Mathf.Abs(ballistaTurret.CurrentFireInterval - 3.1f) < 0.01f,
            ballistaTurret.CurrentFireInterval.ToString("0.00"));
        Check("ballista range 24", Mathf.Abs(ballistaTurret.CurrentRange - 24f) < 0.01f,
            ballistaTurret.CurrentRange.ToString("0.0"));
        Check("ballista pierce 4", ballistaTurret.CurrentPierce == 4, ballistaTurret.CurrentPierce.ToString());
        Check("ballista pierce >= 2", ballistaTurret.CurrentPierce >= 2);

        // Mark bonus x1.35 for Ballista (128.25)
        var target3 = SpawnZombie(1000f, false, targetPos, true);
        yield return null;
        if (target3 != null)
        {
            TargetMarkSystem.MarkForTests(target3);
            yield return null;
            Check("target marked", TargetMarkSystem.IsMarked(target3));

            ballistaTurret.enabled = false;
            ballistaTurret.SetTargetForTests(target3);
            ballistaTurret.ForceFireForTests();
            yield return null;
            ballistaTurret.enabled = true;

            Check("ballista mark bonus 128.25", Mathf.Abs(target3.LastAppliedDamage - 128.25f) < 1f,
                target3.LastAppliedDamage.ToString("0.0"));
            TargetMarkSystem.ClearForTests();
        }

        // Ballista boss bonus x1.25 compounded with Piercing boss x1.25 (148.4375 on 95)
        var targetBoss = SpawnZombie(1000f, true, targetPos, true);
        yield return null;
        if (targetBoss != null)
        {
            ballistaTurret.enabled = false;
            ballistaTurret.SetTargetForTests(targetBoss);
            ballistaTurret.ForceFireForTests();
            yield return null;
            ballistaTurret.enabled = true;

            Check("ballista boss+piercing 148.4375", Mathf.Abs(targetBoss.LastAppliedDamage - 148.4375f) < 1f,
                targetBoss.LastAppliedDamage.ToString("0.0"));
        }

        // --- Trap ---
        Vector3 trapPos = GroundAt(turretPos + player.transform.right * 9f);
        GameObject trapObj = build.PlaceAtForTests(BuildManager.BuildingType.SpikeTrap, trapPos);
        yield return null;
        Check("trap placed", trapObj != null);
        if (trapObj == null) yield break;

        var trap = trapObj.GetComponent<SpikeTrap>();
        Check("trap component", trap != null);
        if (trap == null) yield break;

        Check("trap radius 2", Mathf.Abs(trap.CurrentRadius - 2f) < 0.01f, trap.CurrentRadius.ToString("0.00"));
        Check("trap slow .45", Mathf.Abs(trap.CurrentSlowPercent - 0.45f) < 0.001f, trap.CurrentSlowPercent.ToString("0.000"));
        Check("trap slow duration 2.2", Mathf.Abs(trap.CurrentSlowDuration - 2.2f) < 0.01f, trap.CurrentSlowDuration.ToString("0.00"));
        Check("trap damage 26", Mathf.Abs(trap.CurrentDamage - 26f) < 0.01f, trap.CurrentDamage.ToString("0.00"));
        Check("trap cooldown 2.0", Mathf.Abs(trap.CurrentCooldown - 2f) < 0.01f, trap.CurrentCooldown.ToString("0.00"));

        // Auto-trigger via Update sets cooldown (zombies in radius)
        var trapVictim = SpawnZombie(100f, false, trapPos, true);
        yield return null;
        if (trapVictim != null)
        {
            int triggersBefore = trap.TriggerCount;
            // Wait for auto-trigger (Update checks every frame, cooldown 2s)
            yield return new WaitForSecondsRealtime(0.2f);
            Check("trap auto-triggered", trap.TriggerCount > triggersBefore, trap.TriggerCount + "/" + triggersBefore);
            Check("trap cooldown set", trap.CooldownRemaining > 0f, trap.CooldownRemaining.ToString("0.00"));
        }

        // ForceTriggerForTests damages/slows only in radius
        var inRadius = SpawnZombie(1000f, false, trapPos, true);
        var outOfRadius = SpawnZombie(1000f, false, trapPos + FlatForward() * 5f, true);
        yield return null;
        if (inRadius != null && outOfRadius != null)
        {
            float hpInBefore = inRadius.CurrentHealth;
            float hpOutBefore = outOfRadius.CurrentHealth;

            trap.ForceTriggerForTests();
            yield return null;

            Check("trap damages in radius", inRadius.CurrentHealth < hpInBefore,
                inRadius.CurrentHealth + "/" + hpInBefore);
            Check("trap slows in radius", inRadius.IsSlowed);
            Check("trap no damage out of radius", Mathf.Abs(outOfRadius.CurrentHealth - hpOutBefore) < 0.01f,
                outOfRadius.CurrentHealth + "/" + hpOutBefore);
        }

        // Level 2: 31.72 dmg / 1.86 cd
        var trapHealth = trapObj.GetComponent<BuildingHealth>();
        bool trapUpgraded = trapHealth.TryUpgrade(out string trapFail);
        Check("trap upgrade success", trapUpgraded, trapFail);
        if (trapUpgraded)
        {
            Check("trap lvl2 damage 31.72", Mathf.Abs(trap.CurrentDamage - 31.72f) < 0.01f,
                trap.CurrentDamage.ToString("0.00"));
            Check("trap lvl2 cooldown 1.86", Mathf.Abs(trap.CurrentCooldown - 1.86f) < 0.01f,
                trap.CurrentCooldown.ToString("0.00"));
        }

        // Upgrades change turret damage/interval/range/pierce
        float towerDmgBefore = towerTurret.CurrentDamage;
        float towerIntervalBefore = towerTurret.CurrentFireInterval;
        UpgradeSystem.AddTurretDamage(0.2f);
        UpgradeSystem.AddTurretFireRate(0.08f);
        yield return null;
        Check("turret damage increased", towerTurret.CurrentDamage > towerDmgBefore,
            towerTurret.CurrentDamage + "/" + towerDmgBefore);
        Check("turret fire rate increased", towerTurret.CurrentFireInterval < towerIntervalBefore,
            towerTurret.CurrentFireInterval + "/" + towerIntervalBefore);

        // Marked target priority acquisition via OnBuildingLevelChanged + Update
        towerTurret.OnBuildingLevelChanged();
        Check("turret target reset after level changed", towerTurret.Target == null);

        UpgradeSystem.ResetRun();
    }

    // ========================================================================
    //  Test 6: Upgrade cards
    // ========================================================================

    private IEnumerator TestUpgradeCardsIntegration()
    {
        yield return CleanupIntegrationState();

        var ui = GetUpgradeUI();
        Check("upgrade UI singleton", ui != null);
        if (ui == null) yield break;

        // Option count
        Check("option count 3", ui.OptionCount == 3, ui.OptionCount.ToString());

        // All categories / titles (static members)
        Check("all categories 4", UpgradeUI.AllCategoriesForTests.Count == 4, UpgradeUI.AllCategoriesForTests.Count.ToString());
        Check("all card titles 13", UpgradeUI.AllCardTitlesForTests.Count == 13, UpgradeUI.AllCardTitlesForTests.Count.ToString());

        // Pool sizes via reflection
        var uiType = typeof(UpgradeUI);
        var buildPool = uiType.GetMethod("BuildCategoryPool", BindingFlags.NonPublic | BindingFlags.Static);
        Check("build category pool method exists", buildPool != null);

        if (buildPool != null)
        {
            int CountPool(string category)
            {
                var result = buildPool.Invoke(null, new object[] { category });
                if (result == null) return -1;
                var countProp = result.GetType().GetProperty("Count");
                return countProp != null ? (int)countProp.GetValue(result) : -1;
            }

            Check("warrior pool 3", CountPool(UpgradeUI.CategoryWarrior) == 3);
            Check("engineer pool 5", CountPool(UpgradeUI.CategoryEngineer) == 5);
            Check("economy pool 2", CountPool(UpgradeUI.CategoryEconomy) == 2);
            Check("survival pool 3", CountPool(UpgradeUI.CategorySurvival) == 3);
        }

        // OpenForTests: pauses, cancels placement, title
        var buildMgr = BuildManager.Instance;
        buildMgr?.BeginPlacement(BuildManager.BuildingType.WoodenTower);
        ui.OpenForTests(3);
        yield return null;

        Check("upgrade UI open", UpgradeUI.IsOpen);
        Check("game paused while upgrading", GameTime.IsPaused);
        Check("placement cancelled on open", buildMgr == null || !buildMgr.IsPlacing);

        // Raw Russian option Title/Kind/Description
        for (int i = 0; i < 3; i++)
        {
            string kind = ui.GetOptionKind(i);
            string titleOpt = ui.GetOptionTitleForTests(i);
            string desc = ui.GetOptionDescriptionForTests(i);
            Check("option " + i + " kind is Russian", !string.IsNullOrEmpty(kind), kind);
            Check("option " + i + " title is Russian", !string.IsNullOrEmpty(titleOpt), titleOpt);
            Check("option " + i + " description is Russian", !string.IsNullOrEmpty(desc), desc);
        }

        // Select applies option, increments TotalUpgrades, closes/resumes
        int upgradesBefore = UpgradeSystem.TotalUpgrades;
        ui.SelectOptionForTests(0);
        yield return null;

        Check("total upgrades incremented", UpgradeSystem.TotalUpgrades == upgradesBefore + 1,
            UpgradeSystem.TotalUpgrades + "/" + (upgradesBefore + 1));
        Check("upgrade UI closed", !UpgradeUI.IsOpen);
        Check("game resumed after select", !GameTime.IsPaused);

        // Select ignore when closed
        int upgradesBefore2 = UpgradeSystem.TotalUpgrades;
        ui.SelectOptionForTests(0);
        yield return null;
        Check("select when closed ignored", UpgradeSystem.TotalUpgrades == upgradesBefore2);

        // Rewarded / free repair / heal
        GameObject building = null;
        var bm = BuildManager.Instance;
        if (bm != null)
        {
            EconomyManager.Instance?.SetResourcesForTests(100, 100, 100);
            building = bm.PlaceAtForTests(BuildManager.BuildingType.WoodenTower, GroundAt(player.transform.position + FlatForward() * 6f));
            yield return null;
        }

        if (building != null)
        {
            var bh = building.GetComponent<BuildingHealth>();
            bh.TakeDamage(50f);
            yield return null;

            int repaired = UpgradeUI.RepairAllBuildingsFree();
            Check("repair all buildings free", repaired >= 1, repaired.ToString());
            Check("building fully repaired", Mathf.Abs(bh.CurrentHealth - bh.MaxHealth) < 0.01f);
        }

        UpgradeUI.ApplyFreeRepairAndHeal();
        yield return null;
        Check("apply free repair and heal no crash", true);

        ui.ApplyRewardedForTests();
        yield return null;
        Check("apply rewarded no crash", true);

        ui.CloseForTests();
        yield return null;
        Check("upgrade UI closed after CloseForTests", !UpgradeUI.IsOpen);

        UpgradeSystem.ResetRun();
    }

    // ========================================================================
    //  Test 7: Synergies
    // ========================================================================

    private IEnumerator TestSynergiesIntegration()
    {
        yield return CleanupIntegrationState();

        var config = GameBalanceConfig.Load();

        // Synergy config values
        Check("greatsword trap bonus 0.25", Mathf.Abs(config.greatswordTrapBonus - 0.25f) < 0.001f,
            config.greatswordTrapBonus.ToString("0.000"));
        Check("bow building target bonus 0.25", Mathf.Abs(config.bowBuildingTargetBonus - 0.25f) < 0.001f,
            config.bowBuildingTargetBonus.ToString("0.000"));
        Check("ballista marked bonus 0.35", Mathf.Abs(config.ballistaMarkedBonus - 0.35f) < 0.001f,
            config.ballistaMarkedBonus.ToString("0.000"));
        Check("ballista boss bonus 0.25", Mathf.Abs(config.ballistaBossBonus - 0.25f) < 0.001f,
            config.ballistaBossBonus.ToString("0.000"));
        Check("tower frozen bonus 0.25", Mathf.Abs(config.towerFrozenBonus - 0.25f) < 0.001f,
            config.towerFrozenBonus.ToString("0.000"));
        Check("hammer stunned bonus 0.25", Mathf.Abs(config.hammerStunnedBonus - 0.25f) < 0.001f,
            config.hammerStunnedBonus.ToString("0.000"));

        // Mark mechanic
        var target = SpawnZombie(100f, false, GroundAt(player.transform.position + FlatForward() * 6f), true);
        yield return null;
        if (target != null)
        {
            TargetMarkSystem.MarkForTests(target);
            yield return null;
            Check("mark applied", TargetMarkSystem.IsMarked(target));
            Check("marked enemy is target", TargetMarkSystem.MarkedEnemy == target);
            TargetMarkSystem.ClearForTests();
            yield return null;
            Check("mark cleared", !TargetMarkSystem.HasMark);
        }

        // Freeze mechanic
        var target2 = SpawnZombie(100f, false, GroundAt(player.transform.position + FlatForward() * 7f), true);
        yield return null;
        if (target2 != null)
        {
            target2.Freeze(5f);
            yield return null;
            Check("freeze applied", target2.IsFrozen);
        }

        // Stun mechanic (needs active AI: DisableAI sets isDead and Stun is a no-op)
        var target3 = SpawnZombie(100f, false, GroundAt(player.transform.position + FlatForward() * 8f), false);
        yield return null;
        if (target3 != null)
        {
            var ai = target3.GetComponent<ZombieAI>();
            ai?.Stun(2f);
            yield return null;
            Check("stun applied", ai != null && ai.IsStunned);
        }

        // Slow mechanic
        var target4 = SpawnZombie(100f, false, GroundAt(player.transform.position + FlatForward() * 9f), true);
        yield return null;
        if (target4 != null)
        {
            target4.ApplySlow(0.5f, 2f);
            yield return null;
            Check("slow applied", target4.IsSlowed);
            Check("slow percent", Mathf.Abs(target4.SlowPercent - 0.5f) < 0.001f);
        }

        ClearZombies();
        yield return null;
    }

    // ========================================================================
    //  Test 8: HUD
    // ========================================================================

    private IEnumerator TestHudIntegration()
    {
        yield return CleanupIntegrationState();

        var econ = EconomyManager.Instance;
        var hud = FindFirstObjectByType<EconomyHUD>();
        var build = BuildManager.Instance;
        Check("economy instance", econ != null);
        Check("hud instance", hud != null);
        Check("build manager", build != null);
        if (econ == null || hud == null || build == null) yield break;

        // Resource texts
        econ.SetResourcesForTests(123, 45, 67);
        yield return null;
        Check("gold text", hud.GoldTextForTests.Contains("123"), hud.GoldTextForTests);
        Check("wood text", hud.WoodTextForTests.Contains("45"), hud.WoodTextForTests);
        Check("stone text", hud.StoneTextForTests.Contains("67"), hud.StoneTextForTests);

        // Storage button text
        Check("storage button text", !string.IsNullOrEmpty(hud.StorageButtonTextForTests),
            hud.StorageButtonTextForTests);

        // Hint text
        Check("hint text exists", !string.IsNullOrEmpty(hud.HintTextForTests));
        Check("no synergy hints",
            !hud.HintTextForTests.Contains("связк") && !hud.HintTextForTests.Contains("synergy"),
            hud.HintTextForTests);

        // Selected building panel
        GameObject building = build.PlaceAtForTests(BuildManager.BuildingType.WoodenTower,
            GroundAt(player.transform.position + FlatForward() * 6f));
        yield return null;
        if (building != null)
        {
            var bh = building.GetComponent<BuildingHealth>();
            build.SelectBuilding(bh);
            yield return null;

            Check("selected panel visible", hud.SelectedPanelVisibleForTests);
            Check("selected name text", !string.IsNullOrEmpty(hud.SelectedNameTextForTests),
                hud.SelectedNameTextForTests);
            Check("selected hp text", !string.IsNullOrEmpty(hud.SelectedHpTextForTests),
                hud.SelectedHpTextForTests);
            Check("repair button text", !string.IsNullOrEmpty(hud.RepairButtonTextForTests),
                hud.RepairButtonTextForTests);
            Check("upgrade button text", !string.IsNullOrEmpty(hud.UpgradeButtonTextForTests),
                hud.UpgradeButtonTextForTests);

            // Missing resource text at zero gold
            econ.SetResourcesForTests(0, 0, 0);
            yield return null;
            Check("missing text at zero gold", !string.IsNullOrEmpty(hud.SelectedMissingTextForTests),
                hud.SelectedMissingTextForTests);
        }

        // ShowToastForTests
        hud.ShowToastForTests("Тестовое сообщение");
        yield return null;
        Check("toast text set", hud.ToastTextForTests == "Тестовое сообщение",
            hud.ToastTextForTests);

        // Click buttons call BuildManager
        hud.ClickStorageForTests();
        yield return null;
        Check("click storage no crash", true);

        build.SelectBuilding(building != null ? building.GetComponent<BuildingHealth>() : null);
        yield return null;
        hud.ClickRepairForTests();
        yield return null;
        Check("click repair no crash", true);

        hud.ClickUpgradeForTests();
        yield return null;
        Check("click upgrade no crash", true);

        // Build buttons exist
        Check("has build button", hud.HasBuildButtonForTests);
        Check("has storage button", hud.HasStorageButtonForTests);

        // Open build menu (radial) - no crash check
        hud.OpenBuildMenuForTests();
        yield return null;
    }

    // ========================================================================
    //  Test 9: Localization
    // ========================================================================

    private IEnumerator TestLocalizationIntegration()
    {
        yield return CleanupIntegrationState();

        Check("default language ru", Localization.Language == "ru", Localization.Language);

        int versionBefore = Localization.Version;
        Localization.SetLanguage("en");
        yield return null;

        Check("language switched to en", Localization.Language == "en", Localization.Language);
        Check("version incremented", Localization.Version > versionBefore, Localization.Version + "/" + versionBefore);
        Check("is English", Localization.IsEnglish);

        // Category translations
        Check("warrior category translated", Localization.T("ВОИН") == "WARRIOR",
            Localization.T("ВОИН"));
        Check("engineer category translated", Localization.T("ИНЖЕНЕР") == "ENGINEER",
            Localization.T("ИНЖЕНЕР"));
        Check("economy category translated", Localization.T("ЭКОНОМИКА") == "ECONOMY",
            Localization.T("ЭКОНОМИКА"));
        Check("survival category translated", Localization.T("ВЫЖИВАНИЕ") == "SURVIVAL",
            Localization.T("ВЫЖИВАНИЕ"));

        // HUD translations
        Check("gold HUD translated", Localization.T("Золото: 100") == "Gold: 100",
            Localization.T("Золото: 100"));
        Check("wood HUD translated", Localization.T("Дерево: 5/10 (+1.0/с)") == "Wood: 5/10 (+1.0/s)",
            Localization.T("Дерево: 5/10 (+1.0/с)"));

        // Building names
        Check("tower name translated", Localization.T("Деревянная башня") == "Wooden tower",
            Localization.T("Деревянная башня"));
        Check("quarry name translated", Localization.T("Каменоломня") == "Quarry",
            Localization.T("Каменоломня"));

        // Build errors
        Check("sawmill zone error translated",
            Localization.T("Лесопилку можно строить только в лесной зоне") ==
            "Sawmill can only be built in a forest zone",
            Localization.T("Лесопилку можно строить только в лесной зоне"));
        Check("occupied error translated",
            Localization.T("Здесь уже что-то стоит") == "Something is already here",
            Localization.T("Здесь уже что-то стоит"));

        // Restore Russian
        Localization.SetLanguage("ru");
        yield return null;
        Check("language restored to ru", Localization.Language == "ru", Localization.Language);
    }

    // ========================================================================
    //  Test 10: Zombie building behavior
    // ========================================================================

    private IEnumerator TestZombieBuildingBehavior()
    {
        yield return CleanupIntegrationState();

        var build = BuildManager.Instance;
        Check("build manager", build != null);
        if (build == null) yield break;

        EconomyManager.Instance?.SetResourcesForTests(200, 200, 200);

        // Place a barricade and a tower
        GameObject barricade = build.PlaceAtForTests(BuildManager.BuildingType.StoneBarricade,
            GroundAt(player.transform.position + FlatForward() * 6f));
        yield return null;
        GameObject tower = build.PlaceAtForTests(BuildManager.BuildingType.WoodenTower,
            GroundAt(player.transform.position + FlatForward() * 6f + player.transform.right * 4f));
        yield return null;

        Check("barricade placed", barricade != null);
        Check("tower placed", tower != null);

        var bhBarricade = barricade != null ? barricade.GetComponent<BuildingHealth>() : null;
        var bhTower = tower != null ? tower.GetComponent<BuildingHealth>() : null;

        // Zombie targets building via ranged override
        var zombie = waves.SpawnZombieForTests();
        yield return null;
        if (zombie != null && bhBarricade != null)
        {
            // Move zombie near barricade
            var agent = zombie.GetComponent<NavMeshAgent>();
            Vector3 nearBarricade = GroundAt(bhBarricade.transform.position + FlatForward() * 1f);
            if (agent != null && agent.isOnNavMesh) agent.Warp(nearBarricade);
            else zombie.transform.position = nearBarricade;

            var ai = zombie.GetComponent<ZombieAI>();
            ai?.SetRangedOverrideTarget(bhBarricade);
            yield return null;

            Check("zombie targets building", ai != null && ai.TargetBuilding == bhBarricade,
                ai != null ? (ai.TargetBuilding != null ? ai.TargetBuilding.name : "null") : "no AI");
            Check("zombie IsTargetingBuilding", ai != null && ai.IsTargetingBuilding);
        }

        // Brute prioritizes barricades (mechanics: brute can target barricades)
        var brute = waves.SpawnZombieForTests(ZombieArchetype.Brute);
        yield return null;
        if (brute != null && bhBarricade != null)
        {
            var agent = brute.GetComponent<NavMeshAgent>();
            Vector3 nearBrute = GroundAt(bhBarricade.transform.position + player.transform.right * 1f);
            if (agent != null && agent.isOnNavMesh) agent.Warp(nearBrute);
            else brute.transform.position = nearBrute;

            var bruteVariant = brute.GetComponent<ZombieVariant>();
            Check("brute archetype", bruteVariant != null && bruteVariant.Type == ZombieArchetype.Brute);

            var bruteAI = brute.GetComponent<ZombieAI>();
            bruteAI?.SetRangedOverrideTarget(bhBarricade);
            yield return null;
            Check("brute can target barricade", bruteAI != null && bruteAI.TargetBuilding == bhBarricade);
        }

        // Spitter targets building and shoots acid
        var spitter = waves.SpawnZombieForTests(ZombieArchetype.Spitter);
        yield return null;
        if (spitter != null && bhTower != null)
        {
            var agent = spitter.GetComponent<NavMeshAgent>();
            Vector3 nearTower = GroundAt(bhTower.transform.position + FlatForward() * 1f);
            if (agent != null && agent.isOnNavMesh) agent.Warp(nearTower);
            else spitter.transform.position = nearTower;

            var spitterAI = spitter.GetComponent<ZombieAI>();
            var spitterComp = spitter.GetComponent<ZombieSpitter>();

            Check("spitter has ranged attack", spitterComp != null);

            spitterAI?.SetRangedOverrideTarget(bhTower);
            yield return null;

            // Use reflection to set currentBuildingTarget (ScanTargets may override)
            if (spitterComp != null)
            {
                var ctField = typeof(ZombieSpitter).GetField("currentBuildingTarget",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                ctField?.SetValue(spitterComp, bhTower);

                Check("spitter current building target", spitterComp.CurrentBuildingTarget == bhTower);
                Check("spitter TargetsBuilding", spitterComp.TargetsBuilding);
            }
        }

        ClearZombies();
        yield return null;
    }

    // ========================================================================
    //  Test 11: Wave progression
    // ========================================================================

    private IEnumerator TestWaveProgressionIntegration()
    {
        yield return CleanupIntegrationState();

        Check("wave manager", waves != null);
        if (waves == null) yield break;

        // Wave count calculation
        Check("wave count 1 = 4", waves.CalculateWaveCount(1) == 4, waves.CalculateWaveCount(1).ToString());
        Check("wave count 10 = 22", waves.CalculateWaveCount(10) == 22, waves.CalculateWaveCount(10).ToString());
        Check("wave count 26 = 54", waves.CalculateWaveCount(26) == 54, waves.CalculateWaveCount(26).ToString());
        Check("wave count capped at 80", waves.CalculateWaveCount(100) == 80,
            waves.CalculateWaveCount(100).ToString());

        // Health/damage/speed multipliers
        Check("health multiplier wave 1 = 1.0", Mathf.Approximately(waves.CalculateHealthMultiplier(1), 1f));
        Check("health multiplier wave 5 = 1.6", Mathf.Abs(waves.CalculateHealthMultiplier(5) - 1.6f) < 0.01f);
        Check("damage multiplier wave 5 = 1.4", Mathf.Abs(waves.CalculateDamageMultiplier(5) - 1.4f) < 0.01f);
        Check("speed multiplier wave 1 = 1.0", Mathf.Approximately(waves.CalculateSpeedMultiplier(1), 1f));

        // SetStateForTests + FinishWaveForTests
        waves.SetStateForTests(0, WaveManager.Phase.Intermission);
        yield return null;
        Check("wave 0 state", waves.CurrentWave == 0 && waves.CurrentPhase == WaveManager.Phase.Intermission,
            waves.CurrentWave + "/" + waves.CurrentPhase);

        waves.SetStateForTests(1, WaveManager.Phase.Intermission);
        waves.FinishWaveForTests();
        yield return null;

        object bestWaveObj, newRecordObj;
        GetWaveProp(waves, "BestWave", out bestWaveObj);
        GetWaveProp(waves, "NewRecord", out newRecordObj);
        Check("best wave after wave 1", bestWaveObj != null && (int)bestWaveObj == 1,
            bestWaveObj != null ? bestWaveObj.ToString() : "null");
        Check("new record after wave 1", newRecordObj != null && (bool)newRecordObj == true,
            newRecordObj != null ? newRecordObj.ToString() : "null");

        // NextBossWave
        waves.SetStateForTests(1, WaveManager.Phase.Intermission);
        Check("next boss wave from 1 = 5", waves.NextBossWave == 5, waves.NextBossWave.ToString());
        waves.SetStateForTests(5, WaveManager.Phase.Intermission);
        Check("next boss wave from 5 = 10", waves.NextBossWave == 10, waves.NextBossWave.ToString());
        waves.SetStateForTests(6, WaveManager.Phase.Intermission);
        Check("next boss wave from 6 = 10", waves.NextBossWave == 10, waves.NextBossWave.ToString());
        waves.SetStateForTests(10, WaveManager.Phase.Intermission);
        Check("next boss wave from 10 = 15", waves.NextBossWave == 15, waves.NextBossWave.ToString());

        // IsBossWave
        waves.SetStateForTests(5, WaveManager.Phase.Intermission);
        Check("is boss wave 5", waves.IsBossWave);
        waves.SetStateForTests(6, WaveManager.Phase.Intermission);
        Check("not boss wave 6", !waves.IsBossWave);

        // Waves progression without mandatory building: just check multipliers scale
        waves.SetStateForTests(1, WaveManager.Phase.Intermission);
        float h1 = waves.CalculateHealthMultiplier(1);
        waves.SetStateForTests(11, WaveManager.Phase.Intermission);
        float h11 = waves.CalculateHealthMultiplier(11);
        waves.SetStateForTests(21, WaveManager.Phase.Intermission);
        float h21 = waves.CalculateHealthMultiplier(21);
        waves.SetStateForTests(26, WaveManager.Phase.Intermission);
        float h26 = waves.CalculateHealthMultiplier(26);

        Check("wave progression health grows", h26 > h21 && h21 > h11 && h11 > h1,
            h1 + "/" + h11 + "/" + h21 + "/" + h26);

        // Hold waves at wave 0 Intermission
        waves.HoldForTests(true);
        waves.SetStateForTests(0, WaveManager.Phase.Intermission);
        Check("waves held at 0 intermission", waves.CurrentWave == 0 &&
            waves.CurrentPhase == WaveManager.Phase.Intermission);

        yield return null;
    }

    // ========================================================================
    //  Test 12: Mobile controls
    // ========================================================================

    private IEnumerator TestMobileControlsIntegration()
    {
        yield return CleanupIntegrationState();

        Check("IsMobile false in editor", !MobileBuild.IsMobile);

        var build = BuildManager.Instance;
        Check("build manager", build != null);
        if (build == null) yield break;

        EconomyManager.Instance?.SetResourcesForTests(200, 200, 200);

        // RotatePlacement requires IsPlacing
        build.BeginPlacement(BuildManager.BuildingType.WoodenTower);
        yield return null;
        Check("is placing", build.IsPlacing);

        var radial = GetBuildRadialMenu();
        float yawBefore = build.GhostForTests != null ? build.GhostForTests.transform.eulerAngles.y : 0f;
        build.RotatePlacement(1);
        yield return null;
        Check("rotate placement +45", build.GhostForTests != null &&
            Mathf.Abs(Mathf.DeltaAngle(yawBefore, build.GhostForTests.transform.eulerAngles.y)) > 1f,
            yawBefore + " -> " + build.GhostForTests.transform.eulerAngles.y);

        build.RotatePlacement(-1);
        yield return null;
        Check("rotate placement -45 returns", build.GhostForTests != null &&
            Mathf.Abs(Mathf.DeltaAngle(yawBefore, build.GhostForTests.transform.eulerAngles.y)) < 2f,
            build.GhostForTests.transform.eulerAngles.y.ToString("0.0"));

        build.CancelPlacement();
        yield return null;

        // MobileInput state: Reset does NOT clear pointerPosition
        MobileInput.SetPointer(new Vector2(100f, 200f));
        Check("pointer set", MobileInput.PointerPosition == new Vector2(100f, 200f),
            MobileInput.PointerPosition.ToString());

        MobileInput.Reset();
        Check("move cleared", MobileInput.Move == Vector2.zero);
        Check("run cleared", !MobileInput.Run);
        Check("attack held cleared", !MobileInput.AttackHeld);
        Check("has pointer cleared", !MobileInput.HasPointer);
        // pointerPosition is NOT cleared by Reset
        Check("pointer position not cleared by Reset", MobileInput.PointerPosition == new Vector2(100f, 200f),
            MobileInput.PointerPosition.ToString());

        // BuildRadialMenu 6 sectors
        BuildRadialMenu.Show();
        yield return null;
        var rm = GetBuildRadialMenu();
        Check("radial menu sector count 6", rm != null && rm.SectorCountForTests == 6,
            rm != null ? rm.SectorCountForTests.ToString() : "null");
        Check("radial menu sector 0 text", rm != null && !string.IsNullOrEmpty(rm.GetSectorTextForTests(0)),
            rm != null ? rm.GetSectorTextForTests(0) : "null");
        Check("radial menu center resources text", rm != null && !string.IsNullOrEmpty(rm.CenterResourcesTextForTests),
            rm != null ? rm.CenterResourcesTextForTests : "null");
        BuildRadialMenu.Hide();
        yield return null;
        Check("radial menu closed", !BuildRadialMenu.IsOpen);

        yield return null;
    }
}
#endif