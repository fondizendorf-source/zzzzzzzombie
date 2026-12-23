#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Play Mode автотест боевой прогрессии. Запускается из редактора через
/// CombatSelfTestLauncher, пишет отчёт в Logs/combat_selftest.txt и завершает batch.
/// </summary>
public partial class CombatSelfTestRunner : MonoBehaviour
{
    public static int PassCount { get; private set; }
    public static int FailCount { get; private set; }
    public static string ResultPath { get; private set; }

    private readonly List<string> results = new List<string>();

    private WaveManager waves;
    private WeaponSystem weapons;
    private PlayerAnimation animation;
    private MeleeWeapon melee;
    private ThrowingKnifeSystem knives;
    private KnifeDropSystem knifeDrops;
    private PlayerHealth playerHealth;
    private GameObject player;
    private Animator animator;

    private static readonly string ProjectRoot =
        Directory.GetParent(Application.dataPath).FullName;

    private static readonly string ScreensDir =
        Path.Combine(ProjectRoot, "Logs", "Screens");

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
    }

    private IEnumerator Start()
    {
        yield return Run();
    }

    private IEnumerator Run()
    {
        ResultPath = Path.Combine(ProjectRoot, "Logs", "combat_selftest.txt");

        yield return new WaitForSecondsRealtime(1.0f);

        if (!ResolveReferences())
        {
            Check("scene references", false, "player/weapon system/animation not found");
            Finish();
            yield break;
        }

        GameTime.ClearPauses();
        Time.timeScale = 1f;

        if (waves != null)
        {
            waves.HoldForTests(true);
            waves.SetStateForTests(0, WaveManager.Phase.Intermission);
        }

        CheckWeaponDefinitions();
        CheckAnimatorParameters();
        CheckKnightVisual();
        CheckPauseMenuQuitButton();

        yield return TestDamageTypes();
        yield return TestMeleeTargetLimits();
        yield return TestCombos();
        yield return TestComboDamage();
        yield return TestZombieArchetypes();
        yield return TestAnimatorStates();
        yield return TestAttackEvents();
        yield return TestThrowingKnives();
        yield return TestKnifeDrops();
        yield return TestBow();
        yield return TestBuffs();
        yield return TestDualWieldBowAndVisuals();
        yield return TestBuildingPlacement();
        yield return CaptureCombatScreenshots();
        yield return TestHudAfterReload();

        BeginIntegrationSuite();
        yield return TestEconomyIntegration();
        yield return TestStorageIntegration();
        yield return TestProductionIntegration();
        yield return TestBuildingsIntegration();
        yield return TestTurretsIntegration();
        yield return TestUpgradeCardsIntegration();
        yield return TestSynergiesIntegration();
        yield return TestHudIntegration();
        yield return TestLocalizationIntegration();
        yield return TestZombieBuildingBehavior();
        yield return TestWaveProgressionIntegration();
        yield return TestMobileControlsIntegration();
        yield return EndIntegrationSuite();

        Finish();
    }

    // ---------------------------------------------------------------
    //  Проверки конфигурации
    // ---------------------------------------------------------------

    private bool ResolveReferences()
    {
        player = GameObject.FindWithTag("Player");
        if (player == null) return false;

        weapons = player.GetComponent<WeaponSystem>();
        animation = player.GetComponent<PlayerAnimation>();
        knives = player.GetComponent<ThrowingKnifeSystem>();
        knifeDrops = player.GetComponent<KnifeDropSystem>();
        playerHealth = player.GetComponent<PlayerHealth>();
        animator = player.GetComponentInChildren<Animator>(true);
        waves = WaveManager.Instance;

        PlayerController controller = player.GetComponent<PlayerController>();
        melee = controller != null ? controller.meleeWeapon : null;

        return weapons != null && animation != null && knives != null &&
               playerHealth != null && animator != null && melee != null && waves != null;
    }

    private void CheckWeaponDefinitions()
    {
        WeaponSystem.WeaponDefinition[] defs = weapons.Weapons;

        Check("five weapons", defs != null && defs.Length == 5,
            "count=" + (defs != null ? defs.Length : 0));

        if (defs == null || defs.Length < 5) return;

        Check("sword: slashing, 3 targets",
            defs[0].damageType == DamageType.Slashing && defs[0].maxTargets == 3,
            $"{DamageTypeInfo.Name(defs[0].damageType)}, targets={defs[0].maxTargets}");

        Check("greatsword: slashing, 5 targets",
            defs[1].damageType == DamageType.Slashing && defs[1].maxTargets == 5,
            $"{DamageTypeInfo.Name(defs[1].damageType)}, targets={defs[1].maxTargets}");

        Check("spear: piercing, 1 target, high damage",
            defs[2].damageType == DamageType.Piercing && defs[2].maxTargets == 1 && defs[2].damage >= 140f,
            $"{DamageTypeInfo.Name(defs[2].damageType)}, targets={defs[2].maxTargets}, damage={defs[2].damage}");

        Check("hammer: blunt, all targets, spin",
            defs[3].damageType == DamageType.Blunt && defs[3].maxTargets == 0 &&
            defs[3].spinAttack && defs[3].attackArc >= 359f,
            $"{DamageTypeInfo.Name(defs[3].damageType)}, targets={defs[3].maxTargets}, spin={defs[3].spinAttack}");

        Check("hammer model enlarged",
            defs[3].gripLocalScale.x >= 1.5f && defs[3].gripLocalScale.z >= 1.5f,
            defs[3].gripLocalScale.ToString());

        Check("bow: procedural ranged piercing weapon",
            defs[4].modelKind == WeaponSystem.WeaponModelKind.ProceduralBow &&
            defs[4].ranged && defs[4].damageType == DamageType.Piercing &&
            defs[4].projectilesPerShot >= 1,
            $"kind={defs[4].modelKind}, ranged={defs[4].ranged}, " +
            $"type={DamageTypeInfo.Name(defs[4].damageType)}, shots={defs[4].projectilesPerShot}");

        Check("bow uses dedicated attack style",
            defs[4].attackStyle == PlayerAnimation.AttackStyle.Bow,
            defs[4].attackStyle.ToString());

        Check("weapon can be selected before first wave", weapons.CanSelectWeapon);

        // Данные комбо: ровно три шага, свои триггеры и усиленный финишер.
        bool combosValid = true;
        bool rolesValid = true;
        List<string> roleNames = new List<string>();

        foreach (WeaponSystem.WeaponDefinition definition in defs)
        {
            if (definition.combo == null || definition.combo.Length != 3) combosValid = false;
            else
            {
                for (int i = 0; i < 3; i++)
                {
                    if (definition.combo[i] == null) combosValid = false;
                    else if (definition.combo[i].animationTrigger != "Combo" + (i + 1)) combosValid = false;
                }
            }

            if (definition.finisherDamageMultiplier <= 1f) combosValid = false;
            if (string.IsNullOrEmpty(definition.roleName)) rolesValid = false;
            else roleNames.Add(definition.roleName);
        }

        Check("all weapons have 3-step combos", combosValid);
        Check("all weapons have unique roles", rolesValid && roleNames.Count == 5 &&
            new HashSet<string>(roleNames).Count == 5,
            string.Join(", ", roleNames));

        Check("greatsword pierces armor", defs[1].armorPierce >= 0.5f,
            defs[1].armorPierce.ToString("0.00"));
        Check("spear pierces shields", defs[2].shieldPierce >= 0.99f,
            defs[2].shieldPierce.ToString("0.00"));
        Check("hammer spins only on finisher", defs[3].spinOnFinisher);
        Check("hammer finisher is 360", weapons.GetComboStep(2).arcMultiplier >= 0.99f &&
            defs[3].attackArc * weapons.GetComboStep(2).arcMultiplier >= 359f,
            (defs[3].attackArc * weapons.GetComboStep(2).arcMultiplier).ToString("0"));
    }

    private void CheckAnimatorParameters()
    {
        Check("animator has AttackUAL", HasParameter("AttackUAL"));
        Check("animator has AttackSpin", HasParameter("AttackSpin"));
        Check("animator has Combo1/2/3",
            HasParameter("Combo1") && HasParameter("Combo2") && HasParameter("Combo3"));
        Check("animator has original attacks",
            HasParameter("Attack") && HasParameter("AttackLeft") &&
            HasParameter("AttackHeavy") && HasParameter("AttackPolearm"));
    }

    private void CheckKnightVisual()
    {
        PlayerKnightVisual knight = player.GetComponent<PlayerKnightVisual>();
        Check("knight visual attached", knight != null);
        Check("knight armor assembled",
            knight != null && knight.ArmorPieceCount >= 30,
            knight != null ? knight.ArmorPieceCount + " pieces" : "null");
    }

    private void CheckPauseMenuQuitButton()
    {
        PauseMenuUI pause = FindFirstObjectByType<PauseMenuUI>();
        Check("pause menu exists", pause != null);
        Check("pause menu has quit button",
            pause != null && pause.HasQuitButtonForTests());
    }

    private bool HasParameter(string name)
    {
        if (animator == null) return false;

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.name == name) return true;
        }

        return false;
    }

    // ---------------------------------------------------------------
    //  Типы урона
    // ---------------------------------------------------------------

    private IEnumerator TestDamageTypes()
    {
        Vector3 far = GroundAt(player.transform.position + player.transform.forward * 9f);
        EnemyHealth bleedTarget = SpawnZombie(1000f, false, far, true);
        yield return null;

        if (bleedTarget != null)
        {
            bleedTarget.TakeDamage(new DamageInfo
            {
                amount = 20f,
                type = DamageType.Slashing,
                point = bleedTarget.AimPoint,
                direction = Vector3.up
            });

            Check("slashing damage type applied", bleedTarget.LastDamageType == DamageType.Slashing);
            float healthAfterHit = bleedTarget.CurrentHealth;

            yield return new WaitForSecondsRealtime(3.3f);

            float bleedDamage = healthAfterHit - bleedTarget.CurrentHealth;
            Check("slashing causes bleed", bleedDamage >= 4.5f, bleedDamage.ToString("0.0"));
            Destroy(bleedTarget.gameObject);
        }
        else
        {
            Check("slashing test zombie", false, "spawn failed");
        }

        yield return null;

        Vector3 near = GroundAt(player.transform.position + player.transform.forward * 8f);
        EnemyHealth stunTarget = SpawnZombie(1000f, false, near, false);
        yield return null;

        if (stunTarget != null)
        {
            stunTarget.TakeDamage(new DamageInfo
            {
                amount = 10f,
                type = DamageType.Blunt,
                point = stunTarget.AimPoint,
                direction = Vector3.down
            });

            Check("blunt damage type applied", stunTarget.LastDamageType == DamageType.Blunt);
            Check("blunt stuns longer", stunTarget.LastStunDuration >= 0.6f,
                stunTarget.LastStunDuration.ToString("0.00"));

            ZombieAI ai = stunTarget.GetComponent<ZombieAI>();
            Check("blunt stuns zombie AI", ai != null && ai.IsStunned);

            Destroy(stunTarget.gameObject);
        }
        else
        {
            Check("blunt test zombie", false, "spawn failed");
        }

        yield return null;

        EnemyHealth boss = SpawnZombie(1000f, true, far, true);
        EnemyHealth normal = SpawnZombie(1000f, false, near, true);
        yield return null;

        if (boss != null && normal != null)
        {
            boss.TakeDamage(100f, DamageType.Piercing);
            normal.TakeDamage(100f, DamageType.Piercing);

            float bossDamage = 1000f - boss.CurrentHealth;
            float normalDamage = 1000f - normal.CurrentHealth;

            Check("piercing bonus vs boss", Mathf.Abs(bossDamage - 125f) < 0.1f,
                "boss=" + bossDamage.ToString("0.0"));
            Check("piercing normal damage", Mathf.Abs(normalDamage - 100f) < 0.1f,
                "normal=" + normalDamage.ToString("0.0"));

            Destroy(boss.gameObject);
            Destroy(normal.gameObject);
        }
        else
        {
            Check("piercing test zombies", false, "spawn failed");
        }

        yield return null;
        ClearZombies();
    }

    // ---------------------------------------------------------------
    //  Лимиты целей
    // ---------------------------------------------------------------

    private IEnumerator TestMeleeTargetLimits()
    {
        yield return TestOneWeaponLimit(0, "sword", 6, 1.35f, 140f, 3);
        yield return TestOneWeaponLimit(1, "greatsword", 6, 1.55f, 160f, 5);
        yield return TestOneWeaponLimit(2, "spear", 6, 2.0f, 30f, 1);
        yield return TestOneWeaponLimit(3, "hammer", 6, 2.2f, 360f, 6);
    }

    private IEnumerator TestOneWeaponLimit(int index, string name, int count, float radius,
        float arcWidth, int expected)
    {
        EnsureWeapon(index);
        yield return null;

        ClearZombies();
        yield return null;

        List<EnemyHealth> spawned = SpawnArc(count, radius, arcWidth, 1000f);
        yield return null;

        if (spawned.Count < count)
        {
            Check(name + " test zombies", false,
                $"spawned {spawned.Count}/{count}");
        }

        melee.StartAttackWindow();
        melee.EndAttackWindow();
        yield return null;

        Check(name + " target limit", melee.LastHitCount == expected,
            $"hit={melee.LastHitCount}, expected={expected}");

        DamageType expectedType = weapons.CurrentDamageType;
        bool typeOk = true;
        foreach (EnemyHealth enemy in melee.LastHitEnemies)
        {
            if (enemy == null || enemy.LastDamageType != expectedType) typeOk = false;
        }

        Check(name + " applies " + DamageTypeInfo.Name(expectedType), typeOk);

        ClearZombies();
        yield return null;
    }

    // ---------------------------------------------------------------
    //  Комбо
    // ---------------------------------------------------------------

    private IEnumerator TestCombos()
    {
        ClearZombies();
        yield return null;

        Check("combo length is always three", weapons.ComboLength == 3,
            weapons.ComboLength.ToString());
        Check("finisher is third step", weapons.IsFinisherStep(2) && !weapons.IsFinisherStep(1));
        Check("hammer spins only on third step",
            weapons.GetComboStep(2).damageMultiplier > weapons.GetComboStep(0).damageMultiplier);

        for (int weaponIndex = 0; weaponIndex < 4; weaponIndex++)
        {
            EnsureWeapon(weaponIndex);
            yield return null;

            PlayerAnimation.AttackStyle style = weapons.AttackStyle;

            for (int step = 0; step < 3; step++)
            {
                animation.ResetForRevive();
                yield return null;

                animation.TriggerCombo(style, step, false, 0.65f);
                yield return new WaitForSecondsRealtime(0.16f);

                string expected = "Combo" + (step + 1);
                string actual = CurrentStateName();
                Check("weapon " + weaponIndex + " combo step " + (step + 1),
                    actual == expected, actual);

                animation.ResetForRevive();
                yield return null;
            }
        }

        // Молот: обычные удары без вихря, третий — с пируэтом.
        EnsureWeapon(3);
        yield return null;

        Check("hammer first step does not spin", !weapons.ShouldSpin(0));
        Check("hammer third step spins", weapons.ShouldSpin(2));

        animation.ResetForRevive();
        yield return null;

        animation.TriggerCombo(PlayerAnimation.AttackStyle.TwoHanded, 2, true, 0.65f);
        yield return new WaitForSecondsRealtime(0.26f);

        Check("hammer finisher state", CurrentStateName() == "Combo3", CurrentStateName());
        Check("hammer finisher spin active", animation.IsSpinning);

        yield return new WaitForSecondsRealtime(0.7f);
        Check("hammer finisher spin ends", !animation.IsSpinning);

        animation.ResetForRevive();
        yield return null;
    }

    private IEnumerator TestComboDamage()
    {
        ClearZombies();
        yield return null;

        EnsureWeapon(0);
        yield return null;

        EnemyHealth target = SpawnZombie(1000f, false,
            GroundAt(player.transform.position + player.transform.forward * 1.35f), true);
        yield return null;

        if (target != null)
        {
            WeaponComboStep finisher = weapons.GetComboStep(2);
            float baseDamage = melee.damage;

            melee.PrepareAttack(finisher, 2, true,
                weapons.CurrentFinisherDamageMultiplier,
                weapons.CurrentArmorPierce,
                weapons.CurrentShieldPierce);

            melee.StartAttackWindow();
            yield return null;
            melee.EndAttackWindow();

            Check("combo damage step index", melee.LastComboStepIndex == 2,
                melee.LastComboStepIndex.ToString());
            Check("combo damage marks finisher", melee.LastAttackWasFinisher);
            Check("combo damage uses finisher multiplier",
                melee.LastHitCount >= 1 &&
                baseDamage * finisher.damageMultiplier * weapons.CurrentFinisherDamageMultiplier >=
                baseDamage * finisher.damageMultiplier * 1.2f,
                "hits=" + melee.LastHitCount);
            Check("combo damage radius applied",
                Mathf.Abs(melee.LastAttackRadius - melee.hitRadius * finisher.radiusMultiplier) < 0.01f,
                melee.LastAttackRadius.ToString("0.00"));
            Check("combo damage arc applied",
                Mathf.Abs(melee.LastAttackArc -
                          Mathf.Clamp(melee.attackArc * finisher.arcMultiplier, 30f, 360f)) < 0.01f,
                melee.LastAttackArc.ToString("0.0"));
        }
        else
        {
            Check("combo damage target", false, "spawn failed");
        }

        ClearZombies();
        yield return null;
        animation.ResetForRevive();
        yield return null;
    }

    // ---------------------------------------------------------------
    //  Архетипы зомби
    // ---------------------------------------------------------------

    private IEnumerator TestZombieArchetypes()
    {
        ClearZombies();
        yield return null;

        Vector3 forward = player.transform.forward;
        Vector3 right = player.transform.right;

        EnemyHealth walker = SpawnArchetype(ZombieArchetype.Walker,
            GroundAt(player.transform.position + forward * 6f));
        EnemyHealth runner = SpawnArchetype(ZombieArchetype.Runner,
            GroundAt(player.transform.position + right * 7f + forward * 2f));
        EnemyHealth shieldbearer = SpawnArchetype(ZombieArchetype.Shieldbearer,
            GroundAt(player.transform.position - forward * 7f));
        EnemyHealth armored = SpawnArchetype(ZombieArchetype.Armored,
            GroundAt(player.transform.position - right * 7f + forward * 2f));
        EnemyHealth brute = SpawnArchetype(ZombieArchetype.Brute,
            GroundAt(player.transform.position + forward * 9f + right * 4f));
        EnemyHealth spitter = SpawnArchetype(ZombieArchetype.Spitter,
            GroundAt(player.transform.position + forward * 9f - right * 4f));
        yield return null;

        Check("archetype walker", walker != null && HasArchetype(walker, ZombieArchetype.Walker));
        Check("archetype runner", runner != null && HasArchetype(runner, ZombieArchetype.Runner));
        Check("archetype shieldbearer",
            shieldbearer != null && HasArchetype(shieldbearer, ZombieArchetype.Shieldbearer));
        Check("archetype armored",
            armored != null && HasArchetype(armored, ZombieArchetype.Armored));
        Check("archetype brute", brute != null && HasArchetype(brute, ZombieArchetype.Brute));
        Check("archetype spitter", spitter != null && HasArchetype(spitter, ZombieArchetype.Spitter));

        if (runner != null && walker != null)
        {
            NavMeshAgent walkerAgent = walker.GetComponent<NavMeshAgent>();
            NavMeshAgent runnerAgent = runner.GetComponent<NavMeshAgent>();
            float walkerSpeed = walkerAgent != null ? walkerAgent.speed : 1f;
            float runnerSpeed = runnerAgent != null ? runnerAgent.speed : 1f;
            Check("runner is faster than walker", runnerSpeed > walkerSpeed * 1.2f,
                $"{walkerSpeed:0.0} -> {runnerSpeed:0.0}");
        }

        if (shieldbearer != null)
        {
            ZombieShield shield = shieldbearer.GetComponent<ZombieShield>();
            Check("shieldbearer has shield", shield != null && shield.MaxShieldHealth > 0f,
                shield != null ? shield.MaxShieldHealth.ToString("0") : "null");

            shieldbearer.transform.rotation = Quaternion.LookRotation(
                (player.transform.position - shieldbearer.transform.position).normalized);

            float beforeBlock = shieldbearer.CurrentHealth;
            Vector3 frontPoint = shieldbearer.transform.position +
                                 shieldbearer.transform.forward * 0.55f + Vector3.up * 1.1f;

            shieldbearer.TakeDamage(new DamageInfo
            {
                amount = 100f,
                type = DamageType.Slashing,
                point = frontPoint,
                direction = shieldbearer.transform.forward,
                shieldPierce = 0f
            });

            float blockedDamage = beforeBlock - shieldbearer.CurrentHealth;
            Check("shield blocks frontal hit", blockedDamage > 5f && blockedDamage < 40f,
                blockedDamage.ToString("0.0"));

            float beforePierce = shieldbearer.CurrentHealth;
            shieldbearer.TakeDamage(new DamageInfo
            {
                amount = 100f,
                type = DamageType.Piercing,
                point = frontPoint,
                direction = shieldbearer.transform.forward,
                shieldPierce = 1f
            });

            float piercedDamage = beforePierce - shieldbearer.CurrentHealth;
            Check("spear pierces shield", piercedDamage > 70f,
                piercedDamage.ToString("0.0"));
        }
        else
        {
            Check("shieldbearer test", false, "spawn failed");
        }

        if (armored != null)
        {
            Check("armored has resistance", armored.DamageResistance >= 0.4f,
                armored.DamageResistance.ToString("0.00"));

            float beforeSlash = armored.CurrentHealth;
            armored.TakeDamage(new DamageInfo
            {
                amount = 100f,
                type = DamageType.Slashing,
                point = armored.AimPoint,
                direction = Vector3.forward
            });
            float slashLoss = armored.LastAppliedDamage;

            float beforeBlunt = armored.CurrentHealth;
            armored.TakeDamage(new DamageInfo
            {
                amount = 100f,
                type = DamageType.Blunt,
                point = armored.AimPoint,
                direction = Vector3.forward
            });
            float bluntLoss = armored.LastAppliedDamage;

            Check("armor reduces slashing", slashLoss < 60f, slashLoss.ToString("0.0"));
            Check("blunt pierces half armor", bluntLoss > slashLoss + 10f,
                $"{slashLoss:0.0} vs {bluntLoss:0.0} (hp {beforeSlash:0}->{beforeBlunt:0})");
        }
        else
        {
            Check("armored test", false, "spawn failed");
        }

        if (brute != null)
        {
            Check("brute has more health", brute.MaxHealth >= 300f,
                brute.MaxHealth.ToString("0"));
        }

        if (spitter != null)
        {
            Check("spitter has ranged attack", spitter.GetComponent<ZombieSpitter>() != null);
        }

        // Бомбер взрывается после смерти — проверяем отдельно, чтобы взрыв
        // не задел остальных тестовых зомби.
        ClearZombies();
        yield return null;

        EnemyHealth bomber = SpawnArchetype(ZombieArchetype.Bomber,
            GroundAt(player.transform.position + forward * 8f));
        yield return null;

        Check("archetype bomber", bomber != null && HasArchetype(bomber, ZombieArchetype.Bomber));

        if (bomber != null)
        {
            ZombieBomber bomb = bomber.GetComponent<ZombieBomber>();
            Check("bomber has explosive", bomb != null);

            bomber.TakeDamage(new DamageInfo
            {
                amount = 1000f,
                type = DamageType.Blunt,
                point = bomber.AimPoint,
                direction = Vector3.forward
            });

            yield return null;
            Check("bomber arms on death", bomb != null && bomb.IsArmed);

            yield return new WaitForSecondsRealtime(0.75f);
            Check("bomber explodes after fuse", bomb != null && bomb.HasExploded);
        }

        ClearZombies();
        yield return null;
    }

    private bool HasArchetype(EnemyHealth enemy, ZombieArchetype type)
    {
        ZombieVariant variant = enemy.GetComponent<ZombieVariant>();
        return variant != null && variant.Type == type;
    }

    private EnemyHealth SpawnArchetype(ZombieArchetype type, Vector3 position)
    {
        if (waves == null) return null;

        EnemyHealth enemy = waves.SpawnZombieForTests(type);
        if (enemy == null) return null;

        PlaceZombieOnGround(enemy, position);
        enemy.transform.rotation = Quaternion.identity;

        ZombieAI ai = enemy.GetComponent<ZombieAI>();
        if (ai != null) ai.DisableAI();

        NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        return enemy;
    }

    // ---------------------------------------------------------------
    //  Анимации
    // ---------------------------------------------------------------

    private IEnumerator TestAnimatorStates()
    {
        ClearZombies();
        yield return null;

        EnsureWeapon(0);
        animation.ResetForRevive();
        yield return null;

        animation.TriggerAttack(PlayerAnimation.AttackStyle.OneHanded, false, 0.65f);
        yield return new WaitForSecondsRealtime(0.22f);
        string first = CurrentStateName();
        Check("sword first strike", first == "AttackLeft" || first == "AttackRight", first);
        animation.ResetForRevive();
        yield return null;

        animation.TriggerAttack(PlayerAnimation.AttackStyle.OneHanded, false, 0.65f);
        yield return new WaitForSecondsRealtime(0.22f);
        string second = CurrentStateName();
        Check("sword second strike", second == "AttackLeft" || second == "AttackRight", second);
        animation.ResetForRevive();
        yield return null;

        animation.TriggerAttack(PlayerAnimation.AttackStyle.OneHanded, false, 0.65f);
        yield return new WaitForSecondsRealtime(0.22f);
        string third = CurrentStateName();
        Check("sword third strike uses UAL", third == "AttackUAL", third);
        animation.ResetForRevive();
        yield return null;

        animation.TriggerAttack(PlayerAnimation.AttackStyle.TwoHanded, false, 0.65f);
        yield return new WaitForSecondsRealtime(0.22f);
        Check("greatsword attack state", CurrentStateName() == "AttackHeavy", CurrentStateName());
        animation.ResetForRevive();
        yield return null;

        animation.TriggerAttack(PlayerAnimation.AttackStyle.Polearm, false, 0.65f);
        yield return new WaitForSecondsRealtime(0.22f);
        Check("spear attack state", CurrentStateName() == "AttackPolearm", CurrentStateName());
        animation.ResetForRevive();
        yield return null;

        animation.TriggerAttack(PlayerAnimation.AttackStyle.TwoHanded, true, 0.65f);
        yield return new WaitForSecondsRealtime(0.26f);

        Check("hammer spin state", CurrentStateName() == "AttackSpin", CurrentStateName());
        Check("hammer spin active", animation.IsSpinning);

        float angle = Mathf.Repeat(animator.transform.localEulerAngles.y, 360f);
        Check("hammer body rotates", angle > 8f && angle < 352f, angle.ToString("0.0"));

        yield return new WaitForSecondsRealtime(0.6f);
        Check("hammer spin ends", !animation.IsSpinning);
        Check("hammer spin returns to base rotation",
            Quaternion.Angle(animator.transform.localRotation, Quaternion.identity) < 5f,
            Quaternion.Angle(animator.transform.localRotation, Quaternion.identity).ToString("0.0"));

        animation.ResetForRevive();
        yield return null;
    }

    private string CurrentStateName()
    {
        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);

        if (info.IsName("AttackRight")) return "AttackRight";
        if (info.IsName("AttackLeft")) return "AttackLeft";
        if (info.IsName("AttackHeavy")) return "AttackHeavy";
        if (info.IsName("AttackPolearm")) return "AttackPolearm";
        if (info.IsName("AttackUAL")) return "AttackUAL";
        if (info.IsName("AttackSpin")) return "AttackSpin";
        if (info.IsName("Combo1")) return "Combo1";
        if (info.IsName("Combo2")) return "Combo2";
        if (info.IsName("Combo3")) return "Combo3";
        if (info.IsName("Idle")) return "Idle";
        if (info.IsName("Walk")) return "Walk";
        if (info.IsName("Run")) return "Run";

        return "other";
    }

    private IEnumerator TestAttackEvents()
    {
        ClearZombies();
        yield return null;

        EnsureWeapon(0);
        yield return null;

        EnemyHealth target = SpawnZombie(1000f, false,
            GroundAt(player.transform.position + player.transform.forward * 1.35f), true);
        yield return null;

        if (target != null)
        {
            animation.TriggerAttack(PlayerAnimation.AttackStyle.OneHanded, false, 0.65f);
            yield return new WaitForSecondsRealtime(0.62f);

            Check("melee animation event deals damage", melee.LastHitCount >= 1,
                "hits=" + melee.LastHitCount);
            Check("melee event keeps slashing type", target.LastDamageType == DamageType.Slashing,
                target.LastDamageType.ToString());

            yield return new WaitForSecondsRealtime(0.45f);
            animation.ResetForRevive();
        }
        else
        {
            Check("attack event test zombie", false, "spawn failed");
        }

        ClearZombies();
        yield return null;

        // Новый UAL-клип должен иметь собственные события атаки.
        EnemyHealth ualTarget = SpawnZombie(1000f, false,
            GroundAt(player.transform.position + player.transform.forward * 1.35f), true);
        yield return null;

        if (ualTarget != null)
        {
            animator.SetTrigger("AttackUAL");
            yield return new WaitForSecondsRealtime(0.55f);

            Check("UAL clip event deals damage", melee.LastHitCount >= 1,
                "hits=" + melee.LastHitCount);
            Check("UAL clip keeps slashing type", ualTarget.LastDamageType == DamageType.Slashing,
                ualTarget.LastDamageType.ToString());

            animation.ResetForRevive();
        }
        else
        {
            Check("UAL event test zombie", false, "spawn failed");
        }

        ClearZombies();
        yield return null;
    }

    // ---------------------------------------------------------------
    //  Метательные ножи
    // ---------------------------------------------------------------

    private IEnumerator TestThrowingKnives()
    {
        ClearZombies();
        yield return null;

        knives.ResetAmmo();
        yield return null;
        yield return new WaitForSecondsRealtime(0.15f);

        Check("knives start at 6", knives.Knives == 6 && knives.MaxKnives == 10,
            knives.Knives + "/" + knives.MaxKnives);

        ThrowingKnifeHUD hud = FindFirstObjectByType<ThrowingKnifeHUD>();
        Check("knife HUD exists", hud != null);
        Check("knife HUD initial text", hud != null && hud.CountText == "6 / 10",
            hud != null ? hud.CountText : "null");

        bool thrown = knives.Throw();
        yield return null;
        yield return new WaitForSecondsRealtime(0.45f);

        Check("throw consumes knife", thrown && knives.Knives == 5 && knives.ThrownCount == 1,
            $"returned={thrown}, knives={knives.Knives}, thrown={knives.ThrownCount}");
        Check("knife HUD updates", hud != null && hud.CountText == "5 / 10",
            hud != null ? hud.CountText : "null");

        // Реальное попадание снаряда: колющий урон.
        yield return new WaitForSecondsRealtime(0.2f);
        Vector3 targetPoint = GroundAt(player.transform.position + player.transform.forward * 4.5f);
        EnemyHealth target = SpawnZombie(1000f, false, targetPoint, true);
        yield return null;

        GameObject prefab = Resources.Load<GameObject>("ThrowingKnife");
        Check("throwing knife prefab in Resources", prefab != null);

        if (prefab != null && target != null)
        {
            Vector3 origin = player.transform.position + Vector3.up * 0.15f + player.transform.forward * 0.5f;
            Vector3 direction = (target.AimPoint - origin).normalized;

            GameObject knifeObject = Instantiate(prefab, origin, Quaternion.LookRotation(direction));
            ThrowingKnife knife = knifeObject.GetComponent<ThrowingKnife>();
            Check("throwing knife component", knife != null);

            if (knife != null)
            {
                knife.Launch(origin, direction, 30f, 90f, 5f);
                yield return new WaitForSecondsRealtime(0.6f);

                Check("knife hits with piercing", target.LastDamageType == DamageType.Piercing,
                    target.LastDamageType.ToString());
                Check("knife deals piercing damage", 1000f - target.CurrentHealth >= 85f,
                    (1000f - target.CurrentHealth).ToString("0.0"));
            }
        }
        else
        {
            Check("knife projectile test setup", false, "prefab или цель не созданы");
        }

        Destroy(target != null ? target.gameObject : null);
        ClearZombies();
        yield return null;

        // Пополнение за убийства: 3 убийства = +1 нож.
        knives.ResetAmmo();
        yield return null;
        knives.Throw();
        yield return new WaitForSecondsRealtime(0.45f);
        int beforeKills = knives.Knives;

        for (int i = 0; i < 3; i++)
        {
            Vector3 point = GroundAt(player.transform.position +
                                     Quaternion.Euler(0f, 90f + i * 40f, 0f) * player.transform.forward * 6f);
            EnemyHealth victim = SpawnZombie(10f, false, point, true);
            if (victim != null) victim.TakeDamage(100f, DamageType.Blunt);
        }

        yield return new WaitForSecondsRealtime(0.25f);
        Check("three kills add one knife", knives.Knives == beforeKills + 1,
            $"{beforeKills} -> {knives.Knives}");

        // Пополнение за волну: +2 ножа.
        knives.ResetAmmo();
        yield return null;
        if (waves != null)
        {
            waves.SetStateForTests(0, WaveManager.Phase.Intermission);
            waves.FinishWaveForTests();
        }
        yield return null;

        Check("wave completion adds two knives", knives.Knives == 8,
            knives.Knives.ToString());

        knives.ResetAmmo();
        ClearZombies();
        yield return null;
    }

    private IEnumerator TestKnifeDrops()
    {
        ClearZombies();
        DestroyPickups();
        yield return null;

        Check("knife drop system on player", knifeDrops != null);

        GameObject prefab = Resources.Load<GameObject>("KnifePickup");
        Check("knife pickup prefab in Resources", prefab != null);

        knives.ResetAmmo();
        yield return null;

        EnemyHealth victim = SpawnZombie(10f, false,
            GroundAt(player.transform.position + player.transform.forward * 2.4f), true);
        yield return null;

        KnifePickup pickup = null;
        if (knifeDrops != null && victim != null)
        {
            pickup = knifeDrops.DropFrom(victim, true);
            yield return null;
        }

        Check("killed zombie drops knife", pickup != null);

        if (pickup != null && victim != null)
        {
            float distance = Vector3.Distance(pickup.transform.position, victim.transform.position);
            Check("knife drop lands at zombie", distance < 1.5f, distance.ToString("0.00"));

            int before = knives.Knives;
            bool collected = pickup.Collect();
            yield return null;

            Check("knife pickup refills ammo",
                collected && knives.Knives == before + 1,
                $"collected={collected}, {before} -> {knives.Knives}");
        }

        DestroyPickups();
        if (victim != null) Destroy(victim.gameObject);
        ClearZombies();
        yield return null;

        // Гарантированный дроп после серии убийств без выпавшего ножа.
        if (knifeDrops != null)
        {
            knives.ResetAmmo();
            float originalChance = knifeDrops.dropChance;
            knifeDrops.dropChance = 0f;

            int requiredKills = Mathf.Max(1, knifeDrops.pityKills);
            for (int i = 0; i < requiredKills; i++)
            {
                Vector3 point = GroundAt(player.transform.position +
                    Quaternion.Euler(0f, i * 60f, 0f) * player.transform.forward * 7f);
                EnemyHealth enemy = SpawnZombie(10f, false, point, true);
                if (enemy != null) enemy.TakeDamage(100f, DamageType.Blunt);
                yield return null;
            }

            yield return null;
            KnifePickup[] pickups = FindObjectsByType<KnifePickup>(FindObjectsSortMode.None);
            Check("pity drops knife after kills",
                pickups != null && pickups.Length >= 1,
                pickups != null ? pickups.Length.ToString() : "0");

            // Магнит: нож в трёх метрах сам подтягивается к игроку.
            if (pickups != null && pickups.Length > 0 && pickups[0] != null)
            {
                KnifePickup magnetPickup = pickups[0];
                Vector3 point = GroundAt(player.transform.position +
                                          player.transform.forward * 3f);
                magnetPickup.transform.position = point + Vector3.up * 0.2f;
                yield return null;

                float beforeDistance = Vector3.Distance(
                    magnetPickup.transform.position, player.transform.position);

                yield return new WaitForSecondsRealtime(0.35f);

                bool magnetWorked = magnetPickup == null ||
                    Vector3.Distance(magnetPickup.transform.position,
                        player.transform.position) < beforeDistance;

                Check("knife magnet pulls to player", magnetWorked,
                    magnetPickup != null
                        ? Vector3.Distance(magnetPickup.transform.position,
                            player.transform.position).ToString("0.00")
                        : "collected");
            }

            knifeDrops.dropChance = originalChance;
        }

        DestroyPickups();
        knives.ResetAmmo();
        ClearZombies();
        yield return null;
    }

    private void DestroyPickups()
    {
        KnifePickup[] pickups = FindObjectsByType<KnifePickup>(FindObjectsSortMode.None);
        foreach (KnifePickup pickup in pickups)
        {
            if (pickup != null) Destroy(pickup.gameObject);
        }
    }

    // ---------------------------------------------------------------
    //  Лук и стрелы
    // ---------------------------------------------------------------

    private IEnumerator TestBow()
    {
        PlayerBuffs buffs = PlayerBuffs.Instance;
        if (buffs != null) buffs.ClearBuff();

        DestroyArrows();
        yield return null;

        EnsureWeapon(4);
        yield return null;

        Check("bow can be selected", weapons.CurrentIndex == 4,
            "index=" + weapons.CurrentIndex);

        GameObject model = weapons.CurrentModel;
        GameObject quiver = weapons.CurrentQuiver;

        Check("bow model built procedurally",
            model != null &&
            model.name.StartsWith("Weapon_", StringComparison.Ordinal) &&
            model.GetComponent<ProceduralBowAim>() != null,
            model != null ? model.name : "null");

        Check("bow has a muzzle",
            model != null && model.transform.Find("Muzzle") != null && melee.muzzle != null,
            melee.muzzle != null ? melee.muzzle.name : "null");

        Check("quiver attached to back",
            quiver != null && quiver.GetComponent<QuiverAttachment>() != null,
            quiver != null ? quiver.name : "null");

        Check("bow is ranged and piercing",
            melee.ranged && melee.projectilesPerShot == 1 &&
            melee.EffectiveDamageType == DamageType.Piercing,
            $"ranged={melee.ranged}, shots={melee.projectilesPerShot}, " +
            $"type={DamageTypeInfo.Name(melee.EffectiveDamageType)}");

        int arrowsBefore = CountArrows();

        melee.PrepareAttack(null, 0, false, 1f,
            weapons.CurrentArmorPierce, weapons.CurrentShieldPierce);
        melee.StartAttackWindow();
        yield return null;

        PlayerArrow[] arrows = FindObjectsByType<PlayerArrow>(FindObjectsSortMode.None);
        PlayerArrow fired = arrows != null && arrows.Length > 0 ? arrows[0] : null;

        Check("bow fires an arrow", CountArrows() > arrowsBefore,
            "arrows=" + CountArrows());

        Check("arrow carries bow stats",
            fired != null && fired.Damage >= 80f &&
            fired.ArrowDamageType == DamageType.Piercing &&
            fired.ArmorPierce >= 0.24f && fired.ShieldPierce >= 0.49f,
            fired != null
                ? $"damage={fired.Damage:0.0}, type={DamageTypeInfo.Name(fired.ArrowDamageType)}, " +
                  $"armor={fired.ArmorPierce:0.00}, shield={fired.ShieldPierce:0.00}"
                : "null");

        melee.EndAttackWindow();
        DestroyArrows();
        yield return null;

        // Нажатие только натягивает лук: стрела не должна вылетать до отпускания.
        int heldArrowsBefore = CountArrows();
        melee.PrepareAttack(null, 0, false, 1f,
            weapons.CurrentArmorPierce, weapons.CurrentShieldPierce);
        melee.BeginRangedAttack();
        yield return new WaitForSecondsRealtime(0.65f);

        Check("bow holds arrow until release", CountArrows() == heldArrowsBefore,
            "arrows=" + CountArrows());

        melee.ReleaseRangedAttack();
        yield return null;

        Check("bow fires on release", CountArrows() > heldArrowsBefore,
            "arrows=" + CountArrows());

        melee.CancelRangedAttack();
        DestroyArrows();
        yield return null;

        // Стрела должна реально попасть по зомби и нанести урон.
        EnemyHealth target = SpawnZombie(500f, false,
            GroundAt(player.transform.position + FlatForward() * 6f), true);
        yield return null;

        if (target != null)
        {
            float healthBefore = target.CurrentHealth;
            Vector3 origin = player.transform.position + Vector3.up * 1.4f;
            Vector3 direction = (target.AimPoint - origin).normalized;

            PlayerArrow.Spawn(origin, direction, 100f, DamageType.Piercing, 60f, 4f, 0f,
                false, false, 0f, 0.25f, 0.5f);

            yield return new WaitForSecondsRealtime(0.35f);

            Check("arrow hits a zombie",
                target != null && target.CurrentHealth < healthBefore,
                target != null
                    ? $"hp={target.CurrentHealth:0.0}/{healthBefore:0.0}"
                    : "target lost");
        }
        else
        {
            Check("arrow hits a zombie", false, "zombie not spawned");
        }

        DestroyArrows();
        ClearZombies();
        yield return null;
    }

    private static int CountArrows()
    {
        PlayerArrow[] arrows = FindObjectsByType<PlayerArrow>(FindObjectsSortMode.None);
        return arrows != null ? arrows.Length : 0;
    }

    private static void DestroyArrows()
    {
        PlayerArrow[] arrows = FindObjectsByType<PlayerArrow>(FindObjectsSortMode.None);
        foreach (PlayerArrow arrow in arrows)
        {
            if (arrow != null) Destroy(arrow.gameObject);
        }
    }

    // ---------------------------------------------------------------
    //  Баффы
    // ---------------------------------------------------------------

    private IEnumerator TestBuffs()
    {
        PlayerBuffs buffs = PlayerBuffs.Instance;
        if (buffs == null)
        {
            player.AddComponent<PlayerBuffs>();
            yield return null;
            buffs = PlayerBuffs.Instance;
        }

        Check("player buffs attached",
            buffs != null && buffs == player.GetComponent<PlayerBuffs>());

        if (buffs == null) yield break;

        buffs.ClearBuff();
        playerHealth.Heal(999);
        EnsureWeapon(0);
        yield return null;

        float baseCooldown = weapons.CurrentAttackCooldown;
        float baseDamage = melee.damage;
        int baseTargets = melee.maxTargets;

        buffs.ApplyBuff(BuffType.DualWield);
        yield return null;

        BuffHUD hud = FindFirstObjectByType<BuffHUD>();

        Check("dual wield activates", buffs.DualWieldActive && buffs.HasBuff,
            $"type={buffs.ActiveType}, time={buffs.RemainingTime:0.0}");
        Check("dual wield speeds up attacks",
            weapons.CurrentAttackCooldown < baseCooldown * 0.8f,
            $"{baseCooldown:0.000} -> {weapons.CurrentAttackCooldown:0.000}");
        Check("dual wield keeps base hit damage",
            Mathf.Abs(melee.damage - baseDamage) < 0.01f,
            $"{baseDamage:0.0} -> {melee.damage:0.0}");
        Check("dual wield doubles total damage",
            Mathf.Abs(weapons.GetEffectiveDamage(weapons.CurrentIndex) - baseDamage * 2f) < 0.1f,
            $"HUD={weapons.GetEffectiveDamage(weapons.CurrentIndex):0.0}, " +
            $"expected={baseDamage * 2f:0.0}");
        Check("dual wield adds targets", melee.maxTargets == baseTargets + 2,
            $"{baseTargets} -> {melee.maxTargets}");
        Check("dual wield shows second blade",
            player.GetComponentInChildren<DualWieldVisual>(true) != null);

        MeleeWeapon offhand = weapons.OffhandMeleeWeapon;
        Check("dual wield creates second damage zone",
            offhand != null && offhand != melee && offhand.secondaryZone &&
            Mathf.Abs(offhand.damage - melee.damage) < 0.01f,
            offhand != null ? $"damage={offhand.damage:0.0}" : "no zone");
        Check("dual wield uses dedicated animation",
            weapons.IsUsingDualWieldAnimation,
            "controller=" + (weapons.IsUsingDualWieldAnimation ? "dual" : "fallback"));

        // Обе зоны должны реально ударить цель: суммарно ровно x2 урона.
        ClearZombies();
        yield return null;

        EnemyHealth dualTarget = SpawnZombie(1000f, false,
            GroundAt(player.transform.position + FlatForward() * 1.35f), true);
        yield return null;

        float dualHealthBefore = dualTarget != null ? dualTarget.CurrentHealth : 0f;

        if (dualTarget != null && offhand != null)
        {
            melee.PrepareAttack(null, 0, false, 1f, 0f, 0f);
            offhand.PrepareAttack(null, 0, false, 1f, 0f, 0f);
            melee.StartAttackWindow();
            offhand.StartAttackWindow();
            yield return null;
            melee.EndAttackWindow();
            offhand.EndAttackWindow();
        }

        float dualDealt = dualTarget != null ? dualHealthBefore - dualTarget.CurrentHealth : 0f;
        Check("dual wield two zones deal double damage",
            dualTarget != null && dualDealt >= melee.damage * 1.9f,
            $"{dualDealt:0.0} / {melee.damage * 2f:0.0}");

        ClearZombies();
        yield return null;

        Check("buff spawns aura",
            player.GetComponentInChildren<BuffAuraVisual>(true) != null);
        Check("buff HUD shows active buff",
            hud != null && hud.IsPanelVisible,
            hud != null ? "visible=" + hud.IsPanelVisible : "no HUD");

        buffs.ClearBuff();
        yield return null;

        Check("buff clear restores weapon",
            Mathf.Abs(melee.damage - baseDamage) < 0.01f &&
            Mathf.Abs(weapons.CurrentAttackCooldown - baseCooldown) < 0.001f &&
            melee.maxTargets == baseTargets,
            $"damage={melee.damage:0.0}, cooldown={weapons.CurrentAttackCooldown:0.000}, " +
            $"targets={melee.maxTargets}");
        Check("buff clear removes aura",
            player.GetComponentInChildren<BuffAuraVisual>(true) == null);
        Check("buff HUD hides after clear", hud == null || !hud.IsPanelVisible);

        // Бессмертие: урон не проходит, пока бафф активен.
        if (playerHealth.IsInvulnerable)
        {
            yield return new WaitForSecondsRealtime(3.2f);
        }

        int healthBefore = playerHealth.CurrentHealth;
        buffs.ApplyBuff(BuffType.Immortality);
        yield return null;
        playerHealth.TakeDamage(25);
        yield return null;

        Check("immortality blocks damage",
            playerHealth.CurrentHealth == healthBefore && !playerHealth.IsDead,
            $"{healthBefore} -> {playerHealth.CurrentHealth}, " +
            $"invuln={playerHealth.IsInvulnerable}");

        buffs.ClearBuff();
        yield return null;

        // Огненное оружие: удар поджигает цель и светится.
        EnemyHealth fireTarget = SpawnZombie(1000f, false,
            GroundAt(player.transform.position + FlatForward() * 1.6f), true);
        yield return null;

        buffs.ApplyBuff(BuffType.Fire);
        yield return null;

        Check("fire buff changes damage type to fire",
            melee.EffectiveDamageType == DamageType.Fire,
            DamageTypeInfo.Name(melee.EffectiveDamageType));
        Check("fire buff lights up the weapon",
            player.GetComponentInChildren<WeaponBuffVisual>(true) != null);

        melee.PrepareAttack(null, 0, false, 1f, 0f, 0f);
        melee.StartAttackWindow();
        yield return null;
        melee.EndAttackWindow();

        Check("fire weapon burns the zombie",
            fireTarget != null && fireTarget.IsBurning,
            fireTarget != null ? "burning=" + fireTarget.IsBurning : "target lost");

        buffs.ClearBuff();
        ClearZombies();
        yield return null;

        // Заморозка: все зомби замирают, попадание продлевает лёд.
        EnemyHealth frostTarget = SpawnZombie(1000f, false,
            GroundAt(player.transform.position + FlatForward() * 2.2f), true);
        yield return null;

        buffs.ApplyBuff(BuffType.Frost);
        yield return null;

        Check("frost buff freezes enemies",
            frostTarget != null && frostTarget.IsFrozen,
            frostTarget != null ? "frozen=" + frostTarget.IsFrozen : "target lost");
        Check("frost buff lights up the weapon",
            player.GetComponentInChildren<WeaponBuffVisual>(true) != null);

        buffs.ClearBuff();
        ClearZombies();
        yield return null;

        // Подбор баффа: вращающееся пламя с источником света.
        Vector3 pickupPoint = GroundAt(player.transform.position + FlatForward() * 10f);
        BuffPickup pickup = BuffPickup.Spawn(pickupPoint, BuffType.Immortality);
        yield return null;

        Check("buff pickup spawns as glowing flame",
            pickup != null && pickup.Type == BuffType.Immortality &&
            pickup.GetComponentInChildren<Light>(true) != null,
            pickup != null ? pickup.Type.ToString() : "null");

        Transform visual = pickup != null ? pickup.transform.Find("Visual") : null;
        float spinBefore = visual != null ? visual.eulerAngles.y : 0f;

        yield return new WaitForSecondsRealtime(0.25f);

        Check("buff pickup rotates",
            visual != null &&
            Mathf.Abs(Mathf.DeltaAngle(spinBefore, visual.eulerAngles.y)) > 1f,
            visual != null ? "y=" + visual.eulerAngles.y.ToString("0.0") : "no visual");

        bool collected = pickup != null && pickup.Collect();
        yield return null;

        Check("buff pickup applies its buff",
            collected && buffs.ActiveType == BuffType.Immortality && buffs.IsImmortal,
            collected ? buffs.ActiveType.ToString() : "collect failed");

        buffs.ClearBuff();

        // Система выпадения: редкость, правила и принудительный дроп.
        BuffDropSystem drops = player.GetComponent<BuffDropSystem>();
        if (drops == null) drops = player.AddComponent<BuffDropSystem>();
        yield return null;

        Check("buff drop system attached", drops != null);
        Check("buff drops are rare",
            drops != null &&
            Mathf.Abs(drops.dropChance - 0.02f) < 0.0001f &&
            Mathf.Abs(drops.bossDropChance - 0.5f) < 0.0001f,
            drops != null
                ? $"normal={drops.dropChance:0.00}, boss={drops.bossDropChance:0.00}"
                : "null");
        Check("buff drop rules limit frequency",
            drops != null && drops.minWave >= 2 && drops.minWavesBetweenDrops >= 2 &&
            drops.pityWaves >= 4 && drops.maxPickups == 1,
            drops != null
                ? $"wave>={drops.minWave}, gap={drops.minWavesBetweenDrops}, " +
                  $"pity={drops.pityWaves}, max={drops.maxPickups}"
                : "null");

        HashSet<BuffType> rolled = new HashSet<BuffType>();
        for (int i = 0; i < 64; i++) rolled.Add(PlayerBuffs.RandomType());

        Check("buffs are random among four types",
            rolled.Count >= 3 && !rolled.Contains(BuffType.None),
            "types=" + rolled.Count);

        EnemyHealth dropTarget = SpawnZombie(1000f, false,
            GroundAt(player.transform.position + FlatForward() * 5f), true);
        yield return null;

        BuffPickup dropped = drops != null && dropTarget != null
            ? drops.DropFrom(dropTarget, BuffType.Fire)
            : null;

        Check("forced buff drop spawns pickup",
            dropped != null && dropped.Type == BuffType.Fire,
            dropped != null ? dropped.Type.ToString() : "null");

        if (dropped != null) Destroy(dropped.gameObject);
        ClearZombies();
        buffs.ClearBuff();
        yield return null;
    }

    // ---------------------------------------------------------------
    //  Двойное оружие: лук, длительность, визуал
    // ---------------------------------------------------------------

    private IEnumerator TestDualWieldBowAndVisuals()
    {
        PlayerBuffs buffs = PlayerBuffs.Instance;
        if (buffs == null)
        {
            player.AddComponent<PlayerBuffs>();
            yield return null;
            buffs = PlayerBuffs.Instance;
        }

        Check("dual wield buff component available", buffs != null);
        if (buffs == null) yield break;

        buffs.ClearBuff();
        ClearZombies();
        DestroyArrows();
        EnsureWeapon(0);
        yield return null;

        // Точные параметры баффа: 30 секунд, +35% скорости, x1 урон на руку.
        Check("dual wield lasts 30 seconds",
            Mathf.Abs(buffs.dualWieldDuration - 30f) < 0.001f &&
            Mathf.Abs(buffs.GetDuration(BuffType.DualWield) - 30f) < 0.001f,
            "duration=" + buffs.dualWieldDuration.ToString("0.0"));
        Check("dual wield attack speed is 1.35x",
            Mathf.Abs(buffs.dualWieldAttackSpeed - 1.35f) < 0.001f &&
            Mathf.Abs(buffs.AttackSpeedMultiplier - 1f) < 0.001f,
            "speed=" + buffs.dualWieldAttackSpeed.ToString("0.00"));
        Check("dual wield per-hand damage multiplier is 1",
            Mathf.Abs(buffs.dualWieldDamage - 1f) < 0.001f,
            "damage=" + buffs.dualWieldDamage.ToString("0.00"));

        float baseCooldown = weapons.CurrentAttackCooldown;
        float baseDamage = melee.damage;

        buffs.ApplyBuff(BuffType.DualWield);
        yield return null;

        Check("dual wield timer starts at 30 seconds",
            buffs.DualWieldActive &&
            Mathf.Abs(buffs.Duration - 30f) < 0.001f &&
            buffs.RemainingTime > 29.5f && buffs.RemainingTime <= 30f,
            $"duration={buffs.Duration:0.0}, remaining={buffs.RemainingTime:0.00}");
        Check("dual wield speeds attacks by exactly 35%",
            Mathf.Abs(buffs.AttackSpeedMultiplier - 1.35f) < 0.001f &&
            Mathf.Abs(weapons.CurrentAttackCooldown - baseCooldown / 1.35f) < 0.001f,
            $"mult={buffs.AttackSpeedMultiplier:0.00}, " +
            $"cooldown={weapons.CurrentAttackCooldown:0.000} (base {baseCooldown:0.000})");
        Check("dual wield keeps single-hand damage at 1x",
            Mathf.Abs(buffs.DamageMultiplier - 1f) < 0.001f &&
            Mathf.Abs(melee.damage - baseDamage) < 0.01f,
            $"mult={buffs.DamageMultiplier:0.00}, damage={melee.damage:0.0}");

        DualWieldPose pose = player.GetComponent<DualWieldPose>();
        DualWieldVisual swordVisual = player.GetComponentInChildren<DualWieldVisual>(true);
        Check("dual wield sword enables pose mirror",
            pose != null && pose.IsActive,
            pose != null ? "active=" + pose.IsActive : "no pose");
        Check("dual wield second sword mirrors the main one",
            swordVisual != null &&
            swordVisual.gameObject != weapons.CurrentModel &&
            swordVisual.mirrorWeapon &&
            swordVisual.rightWeapon == weapons.CurrentModel.transform &&
            swordVisual.hand != null,
            swordVisual != null
                ? $"name={swordVisual.name}, hand={(swordVisual.hand != null ? swordVisual.hand.name : "null")}"
                : "no visual");

        MeleeWeapon swordOffhand = weapons.OffhandMeleeWeapon;
        Check("dual wield offhand damage zone lives on second sword",
            swordOffhand != null && swordVisual != null &&
            swordOffhand.transform.IsChildOf(swordVisual.transform),
            swordOffhand != null ? swordOffhand.transform.parent.name : "no zone");

        // Лук под тем же баффом: +1 стрела, вторая рука — только визуал.
        EnsureWeapon(4);
        yield return null;
        yield return null;

        float baseBowCooldown = weapons.CurrentWeapon != null
            ? Mathf.Max(0.1f, weapons.CurrentWeapon.attackCooldown)
            : weapons.CurrentAttackCooldown;
        int baseBowShots = Mathf.Max(1, weapons.CurrentWeapon != null
            ? weapons.CurrentWeapon.projectilesPerShot
            : 1);

        Check("dual wield bow adds one arrow",
            weapons.CurrentIndex == 4 && melee.ranged &&
            baseBowShots == 1 && melee.projectilesPerShot == 2,
            $"base={baseBowShots}, shots={melee.projectilesPerShot}");
        Check("dual wield bow has no offhand damage zone",
            weapons.OffhandMeleeWeapon == null,
            weapons.OffhandMeleeWeapon != null ? "zone present" : "null");
        Check("dual wield bow keeps bow animation",
            !weapons.IsUsingDualWieldAnimation,
            "controller=" + (weapons.IsUsingDualWieldAnimation ? "dual" : "bow"));
        Check("dual wield bow disables melee pose mirror",
            pose == null || !pose.IsActive,
            pose != null ? "active=" + pose.IsActive : "no pose");
        Check("dual wield bow keeps attack speed bonus",
            Mathf.Abs(buffs.AttackSpeedMultiplier - 1.35f) < 0.001f &&
            Mathf.Abs(weapons.CurrentAttackCooldown -
                      baseBowCooldown / (UpgradeSystem.AttackSpeedMultiplier * 1.35f)) < 0.001f,
            $"cooldown={weapons.CurrentAttackCooldown:0.000}, base={baseBowCooldown:0.000}");

        DualWieldVisual bowVisual = player.GetComponentInChildren<DualWieldVisual>(true);
        float bowSeparation = bowVisual != null && weapons.CurrentModel != null
            ? Vector3.Distance(bowVisual.transform.position,
                weapons.CurrentModel.transform.position)
            : 0f;

        Check("dual wield second bow is visual only",
            bowVisual != null &&
            bowVisual.gameObject != weapons.CurrentModel &&
            bowVisual.gameObject.name.StartsWith("Offhand_", StringComparison.Ordinal) &&
            bowVisual.GetComponentInChildren<MeleeWeapon>(true) == null &&
            bowVisual.GetComponentInChildren<ProceduralBowAim>(true) == null &&
            !bowVisual.mirrorWeapon &&
            bowSeparation > 0.15f,
            bowVisual != null
                ? $"name={bowVisual.name}, gap={bowSeparation:0.00}"
                : "no visual");

        // Натяжение сохраняется, выстрел — по отпусканию, ровно 2 стрелы.
        DestroyArrows();
        yield return null;

        int heldBefore = CountArrows();
        float bowDamage = melee.damage;
        melee.PrepareAttack(null, 0, false, 1f,
            weapons.CurrentArmorPierce, weapons.CurrentShieldPierce);
        melee.BeginRangedAttack();
        yield return new WaitForSecondsRealtime(0.65f);

        Check("dual wield bow holds draw until release",
            melee.IsRangedDrawActive && CountArrows() == heldBefore,
            $"draw={melee.IsRangedDrawActive}, arrows={CountArrows()}");

        melee.ReleaseRangedAttack();
        yield return null;

        PlayerArrow[] arrows = FindObjectsByType<PlayerArrow>(FindObjectsSortMode.None);
        int fired = (arrows != null ? arrows.Length : 0) - heldBefore;

        Check("dual wield bow fires two arrows on release",
            fired == 2,
            "arrows=" + fired);

        bool singleHandArrows = arrows != null && arrows.Length == 2;
        if (singleHandArrows)
        {
            for (int i = 0; i < arrows.Length; i++)
            {
                if (arrows[i] == null ||
                    Mathf.Abs(arrows[i].Damage - bowDamage) > 1f)
                {
                    singleHandArrows = false;
                    break;
                }
            }
        }

        Check("dual wield bow arrows keep single-hand damage",
            singleHandArrows,
            arrows != null && arrows.Length > 0
                ? $"damage={arrows[0].Damage:0.0}, expected={bowDamage:0.0}"
                : "no arrows");

        melee.CancelRangedAttack();
        DestroyArrows();
        yield return null;

        // Скриншоты для визуальной проверки: покой, удар, лук.
        EnsureWeapon(0);
        animation.ResetForRevive();
        ClearCombatFx();
        yield return null;

        Vector3 center = GroundAt(player.transform.position);
        Vector3 face = FlatForward();
        Vector3 right = Vector3.Cross(Vector3.up, face).normalized;

        yield return CaptureFrom("dual_wield_idle",
            center + Vector3.up * 1.05f,
            center + face * 3.2f + Vector3.up * 1.55f,
            38f);

        SpawnArc(2, 1.35f, 70f, 1000f);
        yield return null;

        float hitStart = Time.time;
        animation.TriggerCombo(weapons.AttackStyle, 0, false, 0.65f);
        yield return WaitForMeleeHit(hitStart, 2f);
        yield return new WaitForSecondsRealtime(0.04f);

        yield return CaptureFrom("dual_wield_swing",
            center + Vector3.up * 0.9f + face * 0.65f,
            center + face * 0.4f + Vector3.up * 4.2f,
            45f);

        yield return new WaitForSecondsRealtime(0.35f);
        animation.ResetForRevive();
        ClearZombies();
        ClearCombatFx();
        yield return null;

        EnsureWeapon(4);
        yield return null;
        animation.ResetForRevive();
        ClearCombatFx();
        yield return null;
        yield return null;

        yield return CaptureFrom("dual_wield_bow",
            center + Vector3.up * 1.05f,
            center + face * 3.4f + Vector3.up * 1.55f,
            40f);

        // Возвращаем сцену в исходное состояние для следующих тестов.
        buffs.ClearBuff();
        DestroyArrows();
        ClearZombies();
        EnsureWeapon(0);
        animation.ResetForRevive();
        yield return null;
    }

    // ---------------------------------------------------------------
    //  Постройки
    // ---------------------------------------------------------------

    private IEnumerator TestBuildingPlacement()
    {
        BuildManager build = BuildManager.Instance;
        Check("build manager exists", build != null);

        if (build == null) yield break;

        GameObject prefab = build.GetPrefab(BuildManager.BuildingType.StoneBarricade);
        Check("stone barricade prefab assigned", prefab != null);

        if (prefab == null) yield break;

        // Свободная площадка в стороне от игрока, чтобы проверять только
        // пересечение тестового здания с его копиями.
        Vector3 point = GroundAt(player.transform.position +
                                 player.transform.forward * 18f +
                                 player.transform.right * 8f);

        GameObject testBuilding = Instantiate(prefab, point + Vector3.up * 0.02f,
            Quaternion.identity);
        testBuilding.name = "BuildPlacementTest";
        yield return null;

        BuildingHealth placedHealth = testBuilding.GetComponentInChildren<BuildingHealth>();
        Check("placed building carves navmesh",
            placedHealth != null && placedHealth.NavObstacle != null &&
            placedHealth.NavObstacle.enabled,
            placedHealth != null && placedHealth.NavObstacle != null
                ? "obstacle size=" + placedHealth.NavObstacle.size
                : "missing");

        Bounds buildingBounds = build.CalculateBoundsForTests(testBuilding);
        build.RegisterBuildingForTests(testBuilding);

        Bounds overlap = buildingBounds;
        Check("building overlap blocked",
            !build.IsPositionFreeForTests(overlap, overlap.center),
            $"size={buildingBounds.size}");

        Bounds roof = buildingBounds;
        roof.center = new Vector3(
            buildingBounds.center.x,
            buildingBounds.max.y + buildingBounds.extents.y + 0.05f,
            buildingBounds.center.z);

        Check("building on roof blocked",
            !build.IsPositionFreeForTests(roof, roof.center),
            $"roof center y={roof.center.y:0.00}");

        Bounds adjacent = buildingBounds;
        adjacent.center += Vector3.right * (buildingBounds.size.x + 3f);

        Check("building beside allowed",
            build.IsPositionFreeForTests(adjacent, adjacent.center),
            $"offset={buildingBounds.size.x + 3f:0.00}");

        build.UnregisterBuildingForTests(testBuilding);
        Destroy(testBuilding);
        yield return null;

        // Призрак не должен ни сталкиваться, ни влиять на навмеш до установки.
        build.BeginPlacement(BuildManager.BuildingType.StoneBarricade);
        yield return null;
        yield return null;

        GameObject ghost = build.GhostForTests;
        Check("ghost building created", ghost != null);

        if (ghost != null)
        {
            Collider[] ghostColliders = ghost.GetComponentsInChildren<Collider>(true);
            bool anyEnabledCollider = false;
            foreach (Collider collider in ghostColliders)
            {
                if (collider != null && collider.enabled) anyEnabledCollider = true;
            }

            Check("ghost has no active colliders", !anyEnabledCollider,
                "colliders=" + ghostColliders.Length);

            NavMeshObstacle[] ghostObstacles =
                ghost.GetComponentsInChildren<NavMeshObstacle>(true);
            Check("ghost has no navmesh obstacle", ghostObstacles.Length == 0,
                "obstacles=" + ghostObstacles.Length);

            Rigidbody[] ghostBodies = ghost.GetComponentsInChildren<Rigidbody>(true);
            bool anyDetection = false;
            foreach (Rigidbody body in ghostBodies)
            {
                if (body != null && body.detectCollisions) anyDetection = true;
            }

            Check("ghost rigidbodies ignore collisions",
                ghostBodies.Length == 0 || !anyDetection,
                "bodies=" + ghostBodies.Length);

            BuildingHealth[] ghostHealth =
                ghost.GetComponentsInChildren<BuildingHealth>(true);
            bool anyEnabledHealth = false;
            foreach (BuildingHealth health in ghostHealth)
            {
                if (health != null && health.enabled) anyEnabledHealth = true;
            }

            Check("ghost disables building logic",
                ghostHealth.Length == 0 || !anyEnabledHealth,
                "components=" + ghostHealth.Length);
        }

        build.CancelPlacement();
        yield return null;

        Check("ghost cancelled cleanly",
            build.GhostForTests == null && !build.IsPlacing);
    }

    // ---------------------------------------------------------------
    //  Скриншоты
    // ---------------------------------------------------------------

    private IEnumerator CaptureCombatScreenshots()
    {
        ClearZombies();
        yield return null;

        Directory.CreateDirectory(ScreensDir);

        // Корень игрока стоит на высоте капсулы (1.45 м), поэтому камеру
        // и точки интереса отсчитываем от земли, а не от transform.position.
        Vector3 center = GroundAt(player.transform.position);
        Vector3 face = FlatForward();
        Vector3 right = Vector3.Cross(Vector3.up, face).normalized;

        // Молот: пируэт и круговой удар.
        EnsureWeapon(3);
        yield return null;
        SpawnArc(6, 1.9f, 360f, 1000f);
        yield return null;

        float hitStart = Time.time;
        animation.TriggerAttack(PlayerAnimation.AttackStyle.TwoHanded, true, 0.65f);
        yield return WaitForMeleeHit(hitStart, 2f);
        yield return new WaitForSecondsRealtime(0.08f);

        yield return CaptureFrom("hammer_spin",
            center + Vector3.up * 1.0f + face * 0.9f,
            center + right * 3.8f + Vector3.up * 2.35f + face * 0.2f,
            50f);

        yield return new WaitForSecondsRealtime(0.4f);
        animation.ResetForRevive();
        ClearZombies();
        yield return null;

        // Меч: попадание и цифры урона в момент контакта.
        EnsureWeapon(0);
        yield return null;
        SpawnArc(3, 1.3f, 95f, 1000f);
        yield return null;

        hitStart = Time.time;
        animation.TriggerAttack(PlayerAnimation.AttackStyle.OneHanded, false, 0.65f);
        yield return WaitForMeleeHit(hitStart, 2f);

        yield return CaptureFrom("sword_hit",
            center + Vector3.up * 1.0f + face * 0.95f,
            center + right * 2.6f + Vector3.up * 1.8f - face * 0.5f,
            42f);

        yield return new WaitForSecondsRealtime(0.4f);
        animation.ResetForRevive();
        ClearZombies();
        yield return null;

        // Комбо: третий удар каждого оружия — разные роли и амплитуда.
        string[] comboNames = { "combo_sword", "combo_greatsword", "combo_spear", "combo_hammer" };
        bool[] comboSpins = { false, false, false, true };

        for (int weaponIndex = 0; weaponIndex < 4; weaponIndex++)
        {
            EnsureWeapon(weaponIndex);
            yield return null;

            animation.ResetForRevive();
            yield return null;

            SpawnArc(3, 1.9f, 110f, 1000f);
            yield return null;

            hitStart = Time.time;
            animation.TriggerCombo(weapons.AttackStyle, 2, comboSpins[weaponIndex], 0.65f);
            yield return WaitForMeleeHit(hitStart, 2f);
            yield return new WaitForSecondsRealtime(weaponIndex == 3 ? 0.1f : 0.03f);

            Vector3 focus = center + Vector3.up * 1.0f + face * 1.1f;
            Vector3 cameraPosition = weaponIndex == 3
                ? center + right * 3.8f + Vector3.up * 2.35f + face * 0.5f
                : center + right * 3.2f + Vector3.up * 1.9f + face * 0.4f;

            yield return CaptureFrom(comboNames[weaponIndex], focus, cameraPosition,
                weaponIndex == 3 ? 50f : 44f);

            yield return new WaitForSecondsRealtime(0.5f);
            animation.ResetForRevive();
            ClearZombies();
            yield return null;
        }

        // Нож: полёт снаряда.
        knives.ResetAmmo();
        face = FlatForward();
        right = Vector3.Cross(Vector3.up, face).normalized;

        EnemyHealth knifeTarget = SpawnZombie(1000f, false,
            GroundAt(center + face * 5.5f), true);
        yield return null;

        knives.Throw();
        yield return new WaitForSecondsRealtime(0.12f);

        yield return CaptureFrom("knife_throw",
            center + face * 2.7f + Vector3.up * 1.0f,
            center + right * 4.2f + Vector3.up * 1.8f - face * 0.8f,
            46f);

        yield return new WaitForSecondsRealtime(0.4f);
        ClearZombies();
        knives.ResetAmmo();
        yield return null;

        // Лежащий нож: магнит и подбор отключаем только на время фото.
        EnsureWeapon(0);
        yield return null;

        Vector3 pickupPoint = GroundAt(center + face * 2.2f);
        KnifePickup showcasePickup = knifeDrops != null
            ? knifeDrops.SpawnPickup(pickupPoint + Vector3.up * 0.25f)
            : null;

        if (showcasePickup != null)
        {
            showcasePickup.magnetRadius = 0f;
            showcasePickup.pickupRadius = 0f;
            showcasePickup.lifetime = 999f;
            showcasePickup.bobHeight = 0f;
        }

        yield return null;
        yield return CaptureFrom("knife_pickup",
            pickupPoint + Vector3.up * 0.16f,
            pickupPoint + right * 1.4f + Vector3.up * 0.95f - face * 1.0f,
            36f);

        DestroyPickups();
        yield return null;

        // Линейка архетипов: два ряда, все лицом к камере, игрок не мешает.
        face = FlatForward();
        right = Vector3.Cross(Vector3.up, face).normalized;
        SetPlayerVisible(false);
        ClearCombatFx();
        yield return null;

        float frontRow = 6.0f;
        float backRow = 7.4f;

        SpawnShowcaseArchetype(ZombieArchetype.Walker,
            GroundAt(center + face * frontRow + right * -2.4f), center);
        SpawnShowcaseArchetype(ZombieArchetype.Runner,
            GroundAt(center + face * frontRow + right * -0.8f), center);
        SpawnShowcaseArchetype(ZombieArchetype.Shieldbearer,
            GroundAt(center + face * frontRow + right * 0.8f), center);
        SpawnShowcaseArchetype(ZombieArchetype.Armored,
            GroundAt(center + face * frontRow + right * 2.4f), center);
        SpawnShowcaseArchetype(ZombieArchetype.Brute,
            GroundAt(center + face * backRow + right * -1.6f), center);
        SpawnShowcaseArchetype(ZombieArchetype.Spitter,
            GroundAt(center + face * backRow), center);
        SpawnShowcaseArchetype(ZombieArchetype.Bomber,
            GroundAt(center + face * backRow + right * 1.6f), center);

        yield return null;

        yield return CaptureFrom("archetypes_lineup",
            center + face * 6.3f + Vector3.up * 1.05f,
            center - face * 1.2f + Vector3.up * 2.4f,
            48f);

        SetPlayerVisible(true);
        ClearZombies();
        yield return null;

        // Портреты рыцаря: спереди и со спины, чтобы проверять броню, плащ и щит.
        EnsureWeapon(0);
        animation.ResetForRevive();
        yield return null;

        yield return CaptureFrom("knight_front",
            center + Vector3.up * 1.05f,
            center + face * 3.2f + Vector3.up * 1.55f,
            38f);

        yield return CaptureFrom("knight_back",
            center + Vector3.up * 1.05f,
            center - face * 3.2f + Vector3.up * 1.55f,
            38f);

        animation.ResetForRevive();
        yield return null;
    }

    private void SpawnShowcaseArchetype(ZombieArchetype type, Vector3 position, Vector3 lookAt)
    {
        EnemyHealth enemy = SpawnArchetype(type, position);
        if (enemy == null) return;

        Vector3 direction = lookAt - position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f)
        {
            enemy.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        }

        // На фото враги должны стоять на месте, а не идти в камеру.
        ZombieAI ai = enemy.GetComponent<ZombieAI>();
        if (ai != null) ai.enabled = false;

        UnityEngine.AI.NavMeshAgent agent = enemy.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agent != null) agent.enabled = false;

        // Особые атаки во время фото не нужны — только внешний вид.
        ZombieSpitter spitter = enemy.GetComponent<ZombieSpitter>();
        if (spitter != null) spitter.enabled = false;

        ZombieBomber bomber = enemy.GetComponent<ZombieBomber>();
        if (bomber != null) bomber.enabled = false;
    }

    private Vector3 FlatForward()
    {
        Vector3 forward = player.transform.forward;
        forward.y = 0f;
        return forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
    }

    private IEnumerator WaitForMeleeHit(float startTime, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;

        while (melee != null && melee.LastHitTime <= startTime &&
               Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }
    }

    private IEnumerator CaptureFrom(string name, Vector3 lookAt, Vector3 cameraPosition,
        float fieldOfView)
    {
        Camera activeCamera = Camera.main;
        CameraFollow follow = FindFirstObjectByType<CameraFollow>();

        if (activeCamera == null)
        {
            yield return Capture(name);
            yield break;
        }

        bool followWasEnabled = follow != null && follow.enabled;
        Vector3 previousPosition = activeCamera.transform.position;
        Quaternion previousRotation = activeCamera.transform.rotation;
        float previousFov = activeCamera.fieldOfView;

        if (follow != null) follow.enabled = false;

        activeCamera.transform.position = cameraPosition;
        Vector3 lookDirection = lookAt - cameraPosition;
        if (lookDirection.sqrMagnitude > 0.0001f)
        {
            activeCamera.transform.rotation =
                Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
        }

        activeCamera.fieldOfView = fieldOfView;
        SilenceWeaponTrails();

        yield return null;
        yield return Capture(name);

        activeCamera.fieldOfView = previousFov;
        activeCamera.transform.position = previousPosition;
        activeCamera.transform.rotation = previousRotation;

        if (follow != null)
        {
            follow.enabled = followWasEnabled;
            if (followWasEnabled) follow.SnapToTarget();
        }

        yield return null;
    }

    private void SilenceWeaponTrails()
    {
        WeaponTrailEffect[] trails =
            FindObjectsByType<WeaponTrailEffect>(FindObjectsSortMode.None);

        foreach (WeaponTrailEffect trail in trails)
        {
            if (trail != null) trail.SetActive(false);
        }
    }

    /// <summary>Убирает всплывающие цифры и искры перед чистыми кадрами.</summary>
    private void ClearCombatFx()
    {
        DamageNumberFx[] numbers =
            FindObjectsByType<DamageNumberFx>(FindObjectsSortMode.None);

        foreach (DamageNumberFx number in numbers)
        {
            if (number != null) Destroy(number.gameObject);
        }

        HitParticleFx[] particles =
            FindObjectsByType<HitParticleFx>(FindObjectsSortMode.None);

        foreach (HitParticleFx particle in particles)
        {
            if (particle != null) Destroy(particle.gameObject);
        }
    }

    private Renderer[] playerRenderers;
    private bool[] playerRendererStates;

    private void SetPlayerVisible(bool visible)
    {
        if (!visible)
        {
            playerRenderers = player.GetComponentsInChildren<Renderer>(true);
            playerRendererStates = new bool[playerRenderers.Length];

            for (int i = 0; i < playerRenderers.Length; i++)
            {
                playerRendererStates[i] = playerRenderers[i].enabled;
                playerRenderers[i].enabled = false;
            }

            return;
        }

        if (playerRenderers == null) return;

        for (int i = 0; i < playerRenderers.Length; i++)
        {
            if (playerRenderers[i] != null)
            {
                playerRenderers[i].enabled = playerRendererStates[i];
            }
        }

        playerRenderers = null;
        playerRendererStates = null;
    }

    private IEnumerator Capture(string name)
    {
        string path = Path.Combine(ScreensDir, name + ".png");

        if (File.Exists(path))
        {
            try { File.Delete(path); } catch { }
        }

        // В batch-режиме ScreenCapture пишет файл с задержкой, из-за чего кадр
        // не совпадает с моментом удара. Рендерим камеру сразу.
        if (Application.isBatchMode)
        {
            TryRenderCamera(path);
            yield return null;

            Debug.Log("[SELFTEST] Screenshot " + path + " exists=" + File.Exists(path));
            yield break;
        }

        ScreenCapture.CaptureScreenshot(path);

        float deadline = Time.realtimeSinceStartup + 2.5f;

        while (!File.Exists(path) && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }

        if (!File.Exists(path))
        {
            // Резервный путь: рендер камеры в RenderTexture. Работает даже там,
            // где ScreenCapture в batch-режиме не успевает записать файл.
            TryRenderCamera(path);
        }

        yield return null;

        Debug.Log("[SELFTEST] Screenshot " + path + " exists=" + File.Exists(path));
    }

    private void TryRenderCamera(string path)
    {
        Camera camera = Camera.main;
        if (camera == null) return;

        const int width = 1280;
        const int height = 720;

        RenderTexture target = RenderTexture.GetTemporary(width, height, 24,
            RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);

        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;

        try
        {
            camera.targetTexture = target;
            camera.Render();

            RenderTexture.active = target;

            Texture2D texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            texture.Apply();

            File.WriteAllBytes(path, texture.EncodeToPNG());
            Destroy(texture);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[SELFTEST] Не удалось отрисовать скриншот: " + exception.Message);
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
        }
    }

    // ---------------------------------------------------------------
    //  HUD после перезагрузки
    // ---------------------------------------------------------------

    private IEnumerator TestHudAfterReload()
    {
        knives.ResetAmmo();
        yield return null;

        int buildIndex = SceneManager.GetActiveScene().buildIndex;
        SceneManager.LoadScene(buildIndex);
        yield return null;
        yield return null;

        yield return new WaitForSecondsRealtime(1.2f);

        player = GameObject.FindWithTag("Player");
        weapons = player != null ? player.GetComponent<WeaponSystem>() : null;
        knives = player != null ? player.GetComponent<ThrowingKnifeSystem>() : null;
        playerHealth = player != null ? player.GetComponent<PlayerHealth>() : null;
        waves = WaveManager.Instance;

        ThrowingKnifeHUD knifeHud = FindFirstObjectByType<ThrowingKnifeHUD>();
        WeaponHUD weaponHud = FindFirstObjectByType<WeaponHUD>();
        PlayerHealthHUD healthHud = FindFirstObjectByType<PlayerHealthHUD>();
        BuffHUD buffHud = FindFirstObjectByType<BuffHUD>();
        PlayerBuffs reloadedBuffs = player != null ? player.GetComponent<PlayerBuffs>() : null;
        BuffDropSystem reloadedDrops = player != null ? player.GetComponent<BuffDropSystem>() : null;

        Check("player survives scene reload", player != null);
        Check("knife system survives scene reload", knives != null && knives.Knives == 6,
            knives != null ? knives.Knives + "/" + knives.MaxKnives : "null");
        Check("knife HUD survives scene reload",
            knifeHud != null && knifeHud.CountText == "6 / 10",
            knifeHud != null ? knifeHud.CountText : "null");
        Check("weapon HUD survives scene reload", weaponHud != null);
        Check("buff HUD survives scene reload", buffHud != null);
        Check("buff systems survive scene reload",
            reloadedBuffs != null && reloadedDrops != null,
            $"buffs={reloadedBuffs != null}, drops={reloadedDrops != null}");
        Check("weapons survive scene reload",
            weapons != null && weapons.Weapons != null && weapons.Weapons.Length == 5);

        string expectedHealth = playerHealth != null
            ? playerHealth.CurrentHealth + " / " + playerHealth.EffectiveMaxHealth
            : "null";

        Check("health HUD survives scene reload",
            healthHud != null && healthHud.IsVisible &&
            healthHud.HealthText == expectedHealth && healthHud.FillAmount > 0.99f,
            healthHud != null ? healthHud.HealthText + " | fill=" + healthHud.FillAmount.ToString("0.00") : "null");
        Check("health HUD bar can be filled", healthHud != null && healthHud.HasBarSprite);

        if (playerHealth != null && healthHud != null)
        {
            playerHealth.TakeDamage(25);
            yield return null;

            expectedHealth = playerHealth.CurrentHealth + " / " + playerHealth.EffectiveMaxHealth;

            Check("health HUD updates after damage",
                healthHud.HealthText == expectedHealth && healthHud.FillAmount < 0.99f,
                healthHud.HealthText + " | fill=" + healthHud.FillAmount.ToString("0.00"));
        }
        else
        {
            Check("health HUD updates after damage", false, "player health or HUD missing");
        }
    }

    // ---------------------------------------------------------------
    //  Вспомогательное
    // ---------------------------------------------------------------

    private void EnsureWeapon(int index)
    {
        if (weapons.CurrentIndex != index)
        {
            weapons.SelectWeapon(index);
        }
    }

    private List<EnemyHealth> SpawnArc(int count, float radius, float arcWidth, float health)
    {
        List<EnemyHealth> spawned = new List<EnemyHealth>();
        Vector3 forward = player.transform.forward;

        for (int i = 0; i < count; i++)
        {
            float angle;
            if (arcWidth >= 359f)
            {
                angle = i * 360f / count;
            }
            else if (count <= 1)
            {
                angle = 0f;
            }
            else
            {
                angle = Mathf.Lerp(-arcWidth * 0.5f, arcWidth * 0.5f, (float)i / (count - 1));
            }

            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * forward;
            Vector3 position = GroundAt(player.transform.position + direction * radius);

            EnemyHealth enemy = SpawnZombie(health, false, position, true);
            if (enemy != null) spawned.Add(enemy);
        }

        return spawned;
    }

    private EnemyHealth SpawnZombie(float health, bool boss, Vector3 position, bool disableAi)
    {
        if (waves == null) return null;

        EnemyHealth enemy = waves.SpawnZombieForTests();
        if (enemy == null) return null;

        enemy.Configure(health, 5f, boss ? 1.7f : 1f, boss, 1f);
        PlaceZombieOnGround(enemy, position);
        enemy.transform.rotation = Quaternion.identity;

        ZombieAI ai = enemy.GetComponent<ZombieAI>();
        if (disableAi && ai != null) ai.DisableAI();

        NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        return enemy;
    }

    /// <summary>
    /// Ставит корень зомби на землю с учётом того, что модель смещена вниз
    /// на 1 м (корень находится на высоте бёдер и масштабируется вместе с ним).
    /// </summary>
    private void PlaceZombieOnGround(EnemyHealth enemy, Vector3 groundPosition)
    {
        if (enemy == null) return;
        enemy.transform.position = groundPosition + Vector3.up * enemy.transform.localScale.y;
    }

    private Vector3 GroundAt(Vector3 position)
    {
        int playerLayer = LayerMask.NameToLayer("Player");
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        int mask = ~0;
        if (playerLayer >= 0) mask &= ~(1 << playerLayer);
        if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);

        Vector3 rayOrigin = new Vector3(position.x, position.y + 6f, position.z);
        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 20f, mask,
                QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        return new Vector3(position.x, 0.1f, position.z);
    }

    private void ClearZombies()
    {
        EnemyHealth[] all = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        foreach (EnemyHealth enemy in all)
        {
            if (enemy != null) Destroy(enemy.gameObject);
        }
    }

    private void Check(string name, bool passed, string detail = "")
    {
        string line = (passed ? "PASS" : "FAIL") + " | " + name +
                      (string.IsNullOrEmpty(detail) ? string.Empty : " | " + detail);

        results.Add(line);

        if (passed)
        {
            PassCount++;
            Debug.Log("[SELFTEST] " + line);
        }
        else
        {
            FailCount++;
            Debug.LogError("[SELFTEST] " + line);
        }
    }

    private void Finish()
    {
        string summary = $"Combat self-test: {PassCount} passed, {FailCount} failed";
        results.Insert(0, summary);
        results.Add("END");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
            File.WriteAllLines(ResultPath, results);
        }
        catch (Exception exception)
        {
            Debug.LogError("[SELFTEST] Не удалось записать отчёт: " + exception.Message);
        }

        Debug.Log("[SELFTEST] " + summary + " -> " + ResultPath);

        UnityEditor.SessionState.SetBool("CombatSelfTest.Finished", true);
        UnityEditor.SessionState.SetInt("CombatSelfTest.FailCount", FailCount);
        UnityEditor.SessionState.SetInt("CombatSelfTest.PassCount", PassCount);
    }
}
#endif
