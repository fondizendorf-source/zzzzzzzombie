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
public class CombatSelfTestRunner : MonoBehaviour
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

        yield return TestDamageTypes();
        yield return TestMeleeTargetLimits();
        yield return TestAnimatorStates();
        yield return TestAttackEvents();
        yield return TestThrowingKnives();
        yield return CaptureCombatScreenshots();
        yield return TestHudAfterReload();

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

        Check("four weapons", defs != null && defs.Length == 4,
            "count=" + (defs != null ? defs.Length : 0));

        if (defs == null || defs.Length < 4) return;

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

        Check("weapon can be selected before first wave", weapons.CanSelectWeapon);
    }

    private void CheckAnimatorParameters()
    {
        Check("animator has AttackUAL", HasParameter("AttackUAL"));
        Check("animator has AttackSpin", HasParameter("AttackSpin"));
        Check("animator has original attacks",
            HasParameter("Attack") && HasParameter("AttackLeft") &&
            HasParameter("AttackHeavy") && HasParameter("AttackPolearm"));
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

    // ---------------------------------------------------------------
    //  Скриншоты
    // ---------------------------------------------------------------

    private IEnumerator CaptureCombatScreenshots()
    {
        ClearZombies();
        yield return null;

        Directory.CreateDirectory(ScreensDir);

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null)
        {
            camera.SetDistanceForTests(5.2f);
            camera.AddOrbitForTests(20f, 4f);
        }

        // Молот: пируэт и круговой удар.
        EnsureWeapon(3);
        yield return null;
        List<EnemyHealth> hammerTargets = SpawnArc(6, 2.1f, 360f, 1000f);
        yield return null;

        animation.TriggerAttack(PlayerAnimation.AttackStyle.TwoHanded, true, 0.65f);
        yield return new WaitForSecondsRealtime(0.3f);
        yield return Capture("hammer_spin");

        yield return new WaitForSecondsRealtime(0.6f);
        animation.ResetForRevive();
        ClearZombies();
        yield return null;

        // Меч: попадание и цифры урона.
        EnsureWeapon(0);
        yield return null;
        SpawnArc(3, 1.4f, 100f, 1000f);
        yield return null;

        animation.TriggerAttack(PlayerAnimation.AttackStyle.OneHanded, false, 0.65f);
        yield return new WaitForSecondsRealtime(0.42f);
        yield return Capture("sword_hit");

        yield return new WaitForSecondsRealtime(0.6f);
        animation.ResetForRevive();
        ClearZombies();
        yield return null;

        // Нож: полёт снаряда.
        knives.ResetAmmo();
        Camera mainCamera = Camera.main;
        Vector3 forward = mainCamera != null ? mainCamera.transform.forward : player.transform.forward;
        forward.y = 0f;
        forward.Normalize();

        EnemyHealth knifeTarget = SpawnZombie(1000f, false,
            GroundAt(player.transform.position + forward * 5.5f), true);
        yield return null;

        knives.Throw();
        yield return new WaitForSecondsRealtime(0.16f);
        yield return Capture("knife_throw");

        yield return new WaitForSecondsRealtime(0.5f);
        ClearZombies();
        knives.ResetAmmo();
        yield return null;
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
        waves = WaveManager.Instance;

        ThrowingKnifeHUD knifeHud = FindFirstObjectByType<ThrowingKnifeHUD>();
        WeaponHUD weaponHud = FindFirstObjectByType<WeaponHUD>();

        Check("player survives scene reload", player != null);
        Check("knife system survives scene reload", knives != null && knives.Knives == 6,
            knives != null ? knives.Knives + "/" + knives.MaxKnives : "null");
        Check("knife HUD survives scene reload",
            knifeHud != null && knifeHud.CountText == "6 / 10",
            knifeHud != null ? knifeHud.CountText : "null");
        Check("weapon HUD survives scene reload", weaponHud != null);
        Check("weapons survive scene reload",
            weapons != null && weapons.Weapons != null && weapons.Weapons.Length == 4);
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
        enemy.transform.position = position;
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
