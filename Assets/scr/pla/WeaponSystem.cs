using System;
using UnityEngine;

/// <summary>
/// Система оружия: хранит набор оружия, создаёт выбранную модель в руке,
/// меняет урон/радиус/скорость атаки и не даёт выбирать оружие после начала боя.
/// </summary>
public class WeaponSystem : MonoBehaviour
{
    public enum WeaponModelKind
    {
        Prefab = 0,
        ProceduralBow = 1,
        ProceduralStick = 2,
        ProceduralClub = 3,
        ProceduralSharpStick = 4,
        ProceduralKnife = 5
    }

    [Serializable]
    public class WeaponDefinition
    {
        public string displayName = "\u041E\u0440\u0443\u0436\u0438\u0435";
        public GameObject modelPrefab;
        [Tooltip("Prefab \u2014 \u0433\u043E\u0442\u043E\u0432\u0430\u044F \u043C\u043E\u0434\u0435\u043B\u044C. ProceduralBow \u2014 \u043B\u0443\u043A, \u0441\u043E\u0431\u0440\u0430\u043D\u043D\u044B\u0439 \u0438\u0437 \u043F\u0440\u0438\u043C\u0438\u0442\u0438\u0432\u043E\u0432.")]
        public WeaponModelKind modelKind = WeaponModelKind.Prefab;

        [Header("\u0425\u0430\u0440\u0430\u043A\u0442\u0435\u0440\u0438\u0441\u0442\u0438\u043A\u0438")]
        public float damage = 50f;
        public float hitRadius = 2.4f;
        public float attackCooldown = 0.55f;
        [Range(30f, 360f)] public float attackArc = 160f;
        public PlayerAnimation.AttackStyle attackStyle = PlayerAnimation.AttackStyle.OneHanded;

        [Header("\u0422\u0438\u043F \u0438 \u043A\u043E\u043B\u0438\u0447\u0435\u0441\u0442\u0432\u043E \u0446\u0435\u043B\u0435\u0439")]
        public DamageType damageType = DamageType.Slashing;
        [Tooltip("\u0421\u043A\u043E\u043B\u044C\u043A\u043E \u0437\u043E\u043C\u0431\u0438 \u0437\u0430\u0434\u0435\u0432\u0430\u0435\u0442 \u043E\u0434\u0438\u043D \u0443\u0434\u0430\u0440. 0 \u2014 \u0431\u0435\u0437 \u043E\u0433\u0440\u0430\u043D\u0438\u0447\u0435\u043D\u0438\u044F")]
        public int maxTargets = 3;
        [Tooltip("\u041A\u0440\u0443\u0433\u043E\u0432\u043E\u0439 \u0443\u0434\u0430\u0440 \u0441 \u043F\u0438\u0440\u0443\u044D\u0442\u043E\u043C (\u0434\u043B\u044F \u043C\u043E\u043B\u043E\u0442\u0430)")]
        public bool spinAttack = false;
        [Tooltip("\u0414\u043B\u0438\u0442\u0435\u043B\u044C\u043D\u043E\u0441\u0442\u044C \u043F\u0440\u043E\u0446\u0435\u0434\u0443\u0440\u043D\u043E\u0433\u043E \u043F\u0438\u0440\u0443\u044D\u0442\u0430, \u0441\u0435\u043A")]
        public float spinDuration = 0.65f;
        [Tooltip("\u041A\u0440\u0443\u0442\u0438\u0442\u044C 360\u00B0 \u0442\u043E\u043B\u044C\u043A\u043E \u043D\u0430 \u0437\u0430\u0432\u0435\u0440\u0448\u0430\u044E\u0449\u0435\u043C \u0443\u0434\u0430\u0440\u0435 \u043A\u043E\u043C\u0431\u043E")]
        public bool spinOnFinisher = false;

        [Header("\u041F\u0440\u043E\u0431\u0438\u0442\u0438\u0435 \u0438 \u043A\u043E\u043C\u0431\u043E")]
        [Tooltip("0 \u2014 \u0431\u0440\u043E\u043D\u044F \u0440\u0430\u0431\u043E\u0442\u0430\u0435\u0442 \u043F\u043E\u043B\u043D\u043E\u0441\u0442\u044C\u044E, 1 \u2014 \u043E\u0440\u0443\u0436\u0438\u0435 \u0438\u0433\u043D\u043E\u0440\u0438\u0440\u0443\u0435\u0442 \u0431\u0440\u043E\u043D\u044E")]
        [Range(0f, 1f)] public float armorPierce = 0f;
        [Tooltip("0 \u2014 \u0449\u0438\u0442 \u0434\u0435\u0440\u0436\u0438\u0442 \u0443\u0434\u0430\u0440, 1 \u2014 \u043E\u0440\u0443\u0436\u0438\u0435 \u043F\u043E\u043B\u043D\u043E\u0441\u0442\u044C\u044E \u043F\u0440\u043E\u0431\u0438\u0432\u0430\u0435\u0442 \u0449\u0438\u0442")]
        [Range(0f, 1f)] public float shieldPierce = 0f;
        [Tooltip("\u0421\u043A\u043E\u043B\u044C\u043A\u043E \u0441\u0435\u043A\u0443\u043D\u0434 \u043F\u043E\u0441\u043B\u0435 \u043D\u0430\u0447\u0430\u043B\u0430 \u0443\u0434\u0430\u0440\u0430 \u043C\u043E\u0436\u043D\u043E \u043F\u0440\u043E\u0434\u043E\u043B\u0436\u0438\u0442\u044C \u043A\u043E\u043C\u0431\u043E")]
        public float comboResetWindow = 1.6f;
        [Tooltip("\u0411\u043E\u043D\u0443\u0441 \u0443\u0440\u043E\u043D\u0430 \u0437\u0430\u0432\u0435\u0440\u0448\u0430\u044E\u0449\u0435\u0433\u043E \u0443\u0434\u0430\u0440\u0430 \u043A\u043E\u043C\u0431\u043E")]
        public float finisherDamageMultiplier = 1.35f;
        [Tooltip("\u0422\u0440\u0438 \u0443\u0434\u0430\u0440\u0430 \u043A\u043E\u043C\u0431\u043E. \u041F\u0443\u0441\u0442\u044B\u0435 \u0448\u0430\u0433\u0438 \u0437\u0430\u043C\u0435\u043D\u044F\u044E\u0442\u0441\u044F \u0437\u043D\u0430\u0447\u0435\u043D\u0438\u044F\u043C\u0438 \u043F\u043E \u0443\u043C\u043E\u043B\u0447\u0430\u043D\u0438\u044E")]
        public WeaponComboStep[] combo = new WeaponComboStep[3];

        [Header("\u0420\u043E\u043B\u044C \u0432 \u0431\u0443\u0434\u0443\u0449\u0435\u0439 \u043A\u043E\u043C\u0430\u043D\u0434\u0435")]
        public string roleName = "";
        [TextArea(2, 3)] public string roleDescription = "";

        [Header("\u0410\u043D\u0438\u043C\u0430\u0446\u0438\u044F")]
        [Tooltip("Override-\u043A\u043E\u043D\u0442\u0440\u043E\u043B\u043B\u0435\u0440 \u0441 \u043A\u043B\u0438\u043F\u0430\u043C\u0438 Combo1/2/3 \u043F\u043E\u0434 \u044D\u0442\u043E \u043E\u0440\u0443\u0436\u0438\u0435")]
        public RuntimeAnimatorController animatorOverride;

        [Header("\u041F\u043E\u043B\u043E\u0436\u0435\u043D\u0438\u0435 \u0432 \u0440\u0443\u043A\u0435")]
        public Vector3 gripLocalPosition = new Vector3(0f, 0.08f, 0f);
        public Vector3 gripLocalEuler = new Vector3(0f, 0f, 90f);
        [Tooltip("\u0414\u043E\u0432\u043E\u0440\u043E\u0442 \u0432\u043E\u043A\u0440\u0443\u0433 \u043E\u0441\u0438 \u043A\u043B\u0438\u043D\u043A\u0430: \u043B\u0435\u0437\u0432\u0438\u0435 \u0434\u043E\u043B\u0436\u043D\u043E \u0441\u043C\u043E\u0442\u0440\u0435\u0442\u044C \u0440\u0435\u0431\u0440\u043E\u043C, \u0430 \u043D\u0435 \u043F\u043B\u0430\u0448\u043C\u044F")]
        public float gripRoll = 90f;
        public Vector3 gripLocalScale = Vector3.one;

        [Header("\u0414\u0430\u043B\u044C\u043D\u0438\u0439 \u0431\u043E\u0439")]
        [Tooltip("\u041E\u0440\u0443\u0436\u0438\u0435 \u0441\u0442\u0440\u0435\u043B\u044F\u0435\u0442 \u0441\u043D\u0430\u0440\u044F\u0434\u0430\u043C\u0438 \u0432\u043C\u0435\u0441\u0442\u043E \u0443\u0434\u0430\u0440\u0430 \u043F\u043E \u043F\u043B\u043E\u0449\u0430\u0434\u0438")]
        public bool ranged = false;
        public float projectileSpeed = 45f;
        public float projectileLifetime = 4f;
        [Tooltip("\u0414\u043E\u043B\u044F \u0433\u0440\u0430\u0432\u0438\u0442\u0430\u0446\u0438\u0438, \u0434\u0435\u0439\u0441\u0442\u0432\u0443\u044E\u0449\u0430\u044F \u043D\u0430 \u0441\u043D\u0430\u0440\u044F\u0434. 0 \u2014 \u043F\u0440\u044F\u043C\u043E\u0439 \u043F\u043E\u043B\u0451\u0442")]
        [Range(0f, 1f)] public float projectileGravity = 0.12f;
        public int projectilesPerShot = 1;
        [Tooltip("\u041F\u043E\u043B\u043D\u044B\u0439 \u0443\u0433\u043E\u043B \u0440\u0430\u0437\u0431\u0440\u043E\u0441\u0430 \u043D\u0435\u0441\u043A\u043E\u043B\u044C\u043A\u0438\u0445 \u0441\u043D\u0430\u0440\u044F\u0434\u043E\u0432, \u0433\u0440\u0430\u0434\u0443\u0441\u044B")]
        public float projectileSpread = 0f;
        [Range(0f, 1f)] public float projectileArmorPierce = 0.2f;

        /// <summary>
        /// Копия определения для рантайм-прогрессии. В отличие от JsonUtility
        /// сохраняет ссылки на префаб, контроллер анимаций и комбо.
        /// </summary>
        public WeaponDefinition Clone()
        {
            WeaponDefinition copy = new WeaponDefinition
            {
                displayName = displayName,
                modelPrefab = modelPrefab,
                modelKind = modelKind,
                damage = damage,
                hitRadius = hitRadius,
                attackCooldown = attackCooldown,
                attackArc = attackArc,
                attackStyle = attackStyle,
                damageType = damageType,
                maxTargets = maxTargets,
                spinAttack = spinAttack,
                spinDuration = spinDuration,
                spinOnFinisher = spinOnFinisher,
                armorPierce = armorPierce,
                shieldPierce = shieldPierce,
                comboResetWindow = comboResetWindow,
                finisherDamageMultiplier = finisherDamageMultiplier,
                roleName = roleName,
                roleDescription = roleDescription,
                animatorOverride = animatorOverride,
                gripLocalPosition = gripLocalPosition,
                gripLocalEuler = gripLocalEuler,
                gripRoll = gripRoll,
                gripLocalScale = gripLocalScale,
                ranged = ranged,
                projectileSpeed = projectileSpeed,
                projectileLifetime = projectileLifetime,
                projectileGravity = projectileGravity,
                projectilesPerShot = projectilesPerShot,
                projectileSpread = projectileSpread,
                projectileArmorPierce = projectileArmorPierce
            };

            if (combo != null)
            {
                copy.combo = new WeaponComboStep[combo.Length];
                for (int i = 0; i < combo.Length; i++)
                    copy.combo[i] = combo[i] != null ? combo[i].Clone() : new WeaponComboStep();
            }

            return copy;
        }
    }

    [Header("\u041D\u0430\u0431\u043E\u0440 \u043E\u0440\u0443\u0436\u0438\u044F")]
    [SerializeField] private WeaponDefinition[] weapons = new WeaponDefinition[0];
    [SerializeField] private int startingIndex = 0;

    [Header("\u0421\u0441\u044B\u043B\u043A\u0438")]
    [SerializeField] private Transform weaponSocket;
    [SerializeField] private Transform leftHandSocket;
    [SerializeField] private Transform spineSocket;
    [SerializeField] private MeleeWeapon meleeWeapon;
    [SerializeField] private string oldSwordName = "Sword2";


    [Header("Префабы Pure Poly Low Poly Fantasy (модели по веткам и тирам)")]
    [Tooltip("Тупое: факел (тир 1), кастет (тир 2), молоток (тир 3), боевой топор (тир 4), двуручный топор (тир 5)")]
    [SerializeField] private GameObject ppTorch;
    [SerializeField] private GameObject ppFist;
    [SerializeField] private GameObject ppHammer;
    [SerializeField] private GameObject ppBattleAxe;
    [SerializeField] private GameObject ppGreatAxe;
    [Tooltip("Колющее: метательный нож/заточка (тир 1), кинжал (тир 2), короткое копьё (тир 3), пика (тир 4), тяжёлое копьё (тир 5)")]
    [SerializeField] private GameObject ppThrowingKnife;
    [SerializeField] private GameObject ppDagger;
    [SerializeField] private GameObject ppSpearShort;
    [SerializeField] private GameObject ppSpearLong;
    [Tooltip("Режущее: кинжал (тир 2), меч (тир 3), двуручный меч (тир 4), коса (тир 5)")]
    [SerializeField] private GameObject ppSword;
    [SerializeField] private GameObject ppLongSword;
    [SerializeField] private GameObject ppScythe;
    [Tooltip("Дальнобойное: составной лук (тир 4), тяжёлый лук (тир 5); колчан и стрела — для визуала")]
    [SerializeField] private GameObject ppBow;
    [SerializeField] private GameObject ppQuiver;
    [SerializeField] private GameObject ppArrow;

    [Header("\u0414\u0432\u043E\u0439\u043D\u043E\u0435 \u043E\u0440\u0443\u0436\u0438\u0435")]
    [Tooltip("\u041D\u0435\u043E\u0431\u044F\u0437\u0430\u0442\u0435\u043B\u044C\u043D\u043E: override-\u043A\u043E\u043D\u0442\u0440\u043E\u043B\u043B\u0435\u0440 \u0441 \u043E\u0442\u0434\u0435\u043B\u044C\u043D\u044B\u043C\u0438 \u043A\u043B\u0438\u043F\u0430\u043C\u0438 \u0434\u0432\u043E\u0439\u043D\u043E\u0433\u043E \u043E\u0440\u0443\u0436\u0438\u044F. " +
             "\u0415\u0441\u043B\u0438 \u043F\u0443\u0441\u0442\u043E, \u0437\u0430\u0433\u0440\u0443\u0436\u0430\u0435\u0442\u0441\u044F \u0438\u0437 Resources/DualWield/Weapon_DualWield.")]
    [SerializeField] private RuntimeAnimatorController dualWieldAnimatorOverride;

    private const string DualWieldControllerResource = "DualWield/Weapon_DualWield";

    private int currentIndex;
    private GameObject currentModel;
    private GameObject currentQuiver;
    private GameObject offhandModel;
    private MeleeWeapon offhandMeleeWeapon;
    private WeaponBuffVisual weaponBuffVisual;
    private Animator animator;
    private PlayerAnimation playerAnimation;
    private RuntimeAnimatorController baseAnimatorController;
    private RuntimeAnimatorController dualWieldController;
    private bool dualWieldControllerWarningShown;

    private static int savedIndex = -1;

    public static WeaponSystem Active { get; private set; }

    /// <summary>Идёт обязательный стартовый выбор ветки: прочие игровые горячие клавиши заблокированы.</summary>
    public static bool IsAnyBranchChoicePending => Active != null && Active.NeedsBranchChoice;

    // --- Weapon progression (branch + tier) ---
    private WeaponBranch currentBranch = WeaponBranch.Blunt;
    private int currentTier = 1;
    private bool branchChosen;

    /// <summary>
    /// Оружие удалённого LAN-игрока: без клавиатуры, Active не меняется, ветка и тир
    /// приходят от хоста (или применяются хостом к своим командам).
    /// </summary>
    public bool IsRemote;

    public event Action<int> WeaponChanged;
    public event Action WeaponProgressionChanged;

    public WeaponDefinition[] Weapons => weapons;

    public WeaponDefinition CurrentWeapon =>
        weapons != null && currentIndex >= 0 && currentIndex < weapons.Length
            ? weapons[currentIndex]
            : null;

    public int CurrentIndex => currentIndex;
    public WeaponBranch CurrentBranch => currentBranch;
    public int CurrentTier => currentTier;
    public bool BranchChosen => branchChosen;

    /// <summary>Созданная модель текущего оружия (для тестов и визуальных эффектов).</summary>
    public GameObject CurrentModel => currentModel;

    /// <summary>Колчан, созданный вместе с луком; для остального оружия — null.</summary>
    public GameObject CurrentQuiver => currentQuiver;

    /// <summary>Вторая зона урона в левой руке во время баффа двойного оружия.</summary>
    public MeleeWeapon OffhandMeleeWeapon => offhandMeleeWeapon;

    /// <summary>Сейчас проигрывается отдельный набор клипов двойного оружия.</summary>
    public bool IsUsingDualWieldAnimation =>
        animator != null && dualWieldController != null &&
        animator.runtimeAnimatorController == dualWieldController;

    public PlayerAnimation.AttackStyle AttackStyle =>
        CurrentWeapon != null ? CurrentWeapon.attackStyle : PlayerAnimation.AttackStyle.OneHanded;

    public float CurrentAttackCooldown
    {
        get
        {
            float baseCooldown = CurrentWeapon != null
                ? Mathf.Max(0.1f, CurrentWeapon.attackCooldown)
                : 0.55f;
            float upgradeSpeed = Mathf.Max(0.1f, UpgradeSystem.AttackSpeedMultiplier);
            float buffSpeed = PlayerBuffs.Instance != null
                ? Mathf.Max(1f, PlayerBuffs.Instance.AttackSpeedMultiplier)
                : 1f;

            return baseCooldown / (upgradeSpeed * buffSpeed);
        }
    }

    public bool CurrentSpinAttack => CurrentWeapon != null && CurrentWeapon.spinAttack;

    public float CurrentSpinDuration => CurrentWeapon != null ? Mathf.Max(0.2f, CurrentWeapon.spinDuration) : 0.65f;

    /// <summary>Количество шагов комбо у текущего оружия (не больше трёх).</summary>
    public int ComboLength
    {
        get
        {
            WeaponDefinition definition = CurrentWeapon;
            if (definition == null || definition.combo == null) return 3;
            return Mathf.Clamp(definition.combo.Length, 1, 3);
        }
    }

    /// <summary>Окно, в котором следующий клик продолжает комбо.</summary>
    public float ComboResetWindow =>
        CurrentWeapon != null ? Mathf.Max(0.2f, CurrentWeapon.comboResetWindow) : 1.6f;

    public float CurrentArmorPierce => CurrentWeapon != null ? Mathf.Clamp01(CurrentWeapon.armorPierce) : 0f;

    public float CurrentShieldPierce => CurrentWeapon != null ? Mathf.Clamp01(CurrentWeapon.shieldPierce) : 0f;

    public float CurrentFinisherDamageMultiplier =>
        CurrentWeapon != null ? Mathf.Max(1f, CurrentWeapon.finisherDamageMultiplier) : 1f;

    public bool IsFinisherStep(int stepIndex)
    {
        return stepIndex >= ComboLength - 1;
    }

    /// <summary>
    /// Шаг комбо с безопасным значением по умолчанию: даже если данные
    /// не настроены, оружие остаётся играбельным.
    /// </summary>
    public WeaponComboStep GetComboStep(int stepIndex)
    {
        int safeIndex = Mathf.Clamp(stepIndex, 0, ComboLength - 1);
        WeaponDefinition definition = CurrentWeapon;

        if (definition != null && definition.combo != null &&
            safeIndex < definition.combo.Length && definition.combo[safeIndex] != null)
        {
            return definition.combo[safeIndex];
        }

        return new WeaponComboStep
        {
            animationTrigger = "Combo" + (safeIndex + 1),
            description = "\u0443\u0434\u0430\u0440 " + (safeIndex + 1)
        };
    }

    /// <summary>Круговой удар молота включается только на завершающем шаге.</summary>
    public bool ShouldSpin(int stepIndex)
    {
        WeaponDefinition definition = CurrentWeapon;
        if (definition == null || !definition.spinAttack) return false;
        if (!definition.spinOnFinisher) return true;
        return IsFinisherStep(stepIndex);
    }

    /// <summary>Кулдаун конкретного шага комбо с учётом улучшений.</summary>
    public float GetStepCooldown(int stepIndex)
    {
        WeaponComboStep step = GetComboStep(stepIndex);
        return CurrentAttackCooldown * Mathf.Max(0.5f, step.cooldownMultiplier);
    }

    public DamageType CurrentDamageType =>
        CurrentWeapon != null ? CurrentWeapon.damageType : DamageType.Slashing;

    /// <summary>
    /// Оружие можно менять до первой волны и в перерыве после каждой 10-й волны.
    /// Пауза проверяется отдельно во вводе: мобильное меню выбора оружия само
    /// ставит игру на паузу и всё равно должно позволять выбрать оружие.
    /// </summary>
    public bool CanSelectWeapon
    {
        get
        {
            WaveManager waves = WaveManager.Instance;
            if (waves == null) return true;
            if (waves.CurrentWave <= 0) return true;
            return waves.IsWeaponSwapWindow;
        }
    }

    public bool IsMilestoneSwap =>
        WaveManager.Instance != null && WaveManager.Instance.IsWeaponSwapWindow;

    /// <summary>Урон оружия с учётом улучшений и баффов — для HUD.</summary>
    public float GetEffectiveDamage(int index)
    {
        if (weapons == null || index < 0 || index >= weapons.Length || weapons[index] == null) return 0f;

        PlayerBuffs buffs = PlayerBuffs.Instance;
        float buffMultiplier = buffs != null
            ? Mathf.Max(1f, buffs.DamageMultiplier)
            : 1f;

        // Вторая зона наносит такой же урон, поэтому в HUD показываем сумму.
        if (buffs != null && buffs.DualWieldActive && !weapons[index].ranged)
        {
            buffMultiplier *= 2f;
        }

        return weapons[index].damage * UpgradeSystem.DamageMultiplier * buffMultiplier;
    }

    /// <summary>Радиус удара с учётом улучшений — для HUD.</summary>
    public float GetEffectiveRadius(int index)
    {
        if (weapons == null || index < 0 || index >= weapons.Length || weapons[index] == null) return 0f;
        return weapons[index].hitRadius * UpgradeSystem.HitRadiusMultiplier;
    }

    /// <summary>Максимум целей оружия с учётом возможных будущих улучшений.</summary>
    public int GetEffectiveMaxTargets(int index)
    {
        if (weapons == null || index < 0 || index >= weapons.Length || weapons[index] == null) return 0;

        int baseTargets = weapons[index].maxTargets;
        if (baseTargets <= 0) return 0;

        int bonus = PlayerBuffs.Instance != null ? PlayerBuffs.Instance.BonusTargets : 0;
        return baseTargets + bonus;
    }

    public string GetTargetsText(int index)
    {
        return DamageTypeInfo.TargetsText(GetEffectiveMaxTargets(index));
    }

    private void Awake()
    {
        if (!IsRemote) Active = this;
        animator = GetComponentInChildren<Animator>(true);
        playerAnimation = GetComponent<PlayerAnimation>();
        if (playerAnimation == null) playerAnimation = GetComponentInChildren<PlayerAnimation>(true);

        if (animator != null)
        {
            baseAnimatorController = animator.runtimeAnimatorController;
        }

        if (weaponSocket == null && animator != null)
        {
            weaponSocket = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }

        if (leftHandSocket == null && animator != null)
        {
            leftHandSocket = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        }

        if (spineSocket == null && animator != null)
        {
            spineSocket = animator.GetBoneTransform(HumanBodyBones.Spine);
        }

        if (meleeWeapon == null)
        {
            meleeWeapon = GetComponentInChildren<MeleeWeapon>(true);
        }
    }

    private void OnDestroy()
    {
        if (Active == this) Active = null;
    }

    public bool NeedsBranchChoice => !branchChosen;

    private void Start()
    {
        RemoveOldSwordVisual();

        if (weapons != null && weapons.Length > 0)
        {
            // Start of run: show branch choice, but equip a safe fallback so systems don't break.
            if (!branchChosen)
            {
                currentBranch = WeaponBranch.Blunt;
                currentTier = 1;
                ApplyCurrentBranchTier(true); // fallback model/stats; UI will require real choice
            }
            else
            {
                ApplyCurrentBranchTier(true);
            }
        }
    }

    private void Update()
    {
        if (IsRemote || GameTime.IsPaused) return;

        // Start-of-run branch choice (required once).
        if (!branchChosen)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) { ChooseBranch(WeaponBranch.Blunt); return; }
            if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) { ChooseBranch(WeaponBranch.Piercing); return; }
            if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) { ChooseBranch(WeaponBranch.Slashing); return; }
            if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) { ChooseBranch(WeaponBranch.Ranged); return; }
            // Do not allow upgrades/legacy switching until chosen.
            return;
        }

        // Upgrade tier (only between waves). Клавиша N свободна: U занята
        // улучшением выбранной постройки в BuildManager.
        if (Input.GetKeyDown(KeyCode.N))
        {
            TryUpgradeTier();
            return;
        }

        // Прямое переключение базовых слотов (Z/X/C/V/F) отключено: ветка
        // фиксируется на старте забега, дальше растут только тиры.
    }

    /// <summary>Пересчитывает характеристики текущего оружия после улучшений.</summary>
    public void RefreshCurrentWeapon()
    {
        if (weapons == null || weapons.Length == 0) return;
        ApplyWeapon(Mathf.Clamp(currentIndex, 0, weapons.Length - 1), true);
    }

    /// <summary>Исходные (нетронутые тирами) определения оружия — основа для копий других игроков.</summary>
    public WeaponDefinition[] GetPristineWeapons()
    {
        if (!baseDefRuntimeCached) CacheBaseDefinitions();
        return originalWeapons ?? new WeaponDefinition[0];
    }

    /// <summary>
    /// Копирует настройки оружия с другого игрока (наборы, префабы, анимации).
    /// Вызывать до активации объекта, чтобы Awake и Start увидели уже заполненные данные.
    /// </summary>
    public void ConfigureFrom(WeaponSystem source)
    {
        if (source == null) return;

        WeaponDefinition[] pristine = source.GetPristineWeapons();
        weapons = new WeaponDefinition[pristine.Length];
        for (int i = 0; i < pristine.Length; i++)
        {
            weapons[i] = pristine[i] != null ? pristine[i].Clone() : null;
        }

        startingIndex = source.startingIndex;
        ppTorch = source.ppTorch;
        ppFist = source.ppFist;
        ppHammer = source.ppHammer;
        ppBattleAxe = source.ppBattleAxe;
        ppGreatAxe = source.ppGreatAxe;
        ppThrowingKnife = source.ppThrowingKnife;
        ppDagger = source.ppDagger;
        ppSpearShort = source.ppSpearShort;
        ppSpearLong = source.ppSpearLong;
        ppSword = source.ppSword;
        ppLongSword = source.ppLongSword;
        ppScythe = source.ppScythe;
        ppBow = source.ppBow;
        ppQuiver = source.ppQuiver;
        ppArrow = source.ppArrow;
        dualWieldAnimatorOverride = source.dualWieldAnimatorOverride;
        oldSwordName = source.oldSwordName;

        originalWeapons = null;
        baseDefRuntimeCached = false;
    }

    /// <summary>Применяет ветку и тир, присланные хостом LAN. Ничего не делает, если состояние не изменилось.</summary>
    public void ApplyRemoteState(int branch, int tier, bool chosen)
    {
        if (weapons == null || weapons.Length == 0) return;

        WeaponBranch targetBranch = (WeaponBranch)Mathf.Clamp(branch, 0, WeaponProgression.BranchCount - 1);
        int targetTier = Mathf.Clamp(tier, 1, WeaponProgression.MaxTier);
        if (branchChosen == chosen && currentBranch == targetBranch && currentTier == targetTier && currentModel != null) return;

        currentBranch = targetBranch;
        currentTier = targetTier;
        branchChosen = chosen;
        ApplyCurrentBranchTier(true);
    }

    /// <summary>Возвращает true, если оружие действительно сменилось.</summary>
    public bool SelectWeapon(int index)
    {
        if (!CanSelectWeapon) return false;
        if (weapons == null || index < 0 || index >= weapons.Length) return false;
        if (index == currentIndex && currentModel != null) return false;

        ApplyWeapon(index, false);
        return true;
    }

    /// <summary>
    /// Отдельный override-контроллер двойного оружия. Он заменяет только
    /// Combo1/2/3, сохраняя общий граф состояний и переходы базового контроллера.
    /// </summary>
    private RuntimeAnimatorController GetDualWieldController()
    {
        if (dualWieldController != null) return dualWieldController;

        // Не кэшируем null: ассеты могли ещё не импортироваться при первом
        // обращении, и следующий вызов должен попробовать снова.
        dualWieldController = dualWieldAnimatorOverride;
        if (dualWieldController == null)
        {
            dualWieldController =
                Resources.Load<RuntimeAnimatorController>(DualWieldControllerResource);
        }

        if (dualWieldController == null && !dualWieldControllerWarningShown)
        {
            dualWieldControllerWarningShown = true;
            Debug.LogWarning("[WeaponSystem] \u041D\u0435 \u043D\u0430\u0439\u0434\u0435\u043D \u043A\u043E\u043D\u0442\u0440\u043E\u043B\u043B\u0435\u0440 \u0434\u0432\u043E\u0439\u043D\u043E\u0433\u043E \u043E\u0440\u0443\u0436\u0438\u044F. " +
                             "\u0417\u0430\u043F\u0443\u0441\u0442\u0438\u0442\u0435 Tools > Zombie Game > Setup Dual Wield Animation.");
        }

        return dualWieldController;
    }

    /// <summary>
    /// Подбирает контроллер под текущее состояние: отдельные клипы для
    /// двойного оружия, override оружия или базовый контроллер.
    /// </summary>
    private void ApplyAnimatorController(WeaponDefinition definition)
    {
        if (animator == null) return;

        bool dedicatedDual = !IsRemote && definition != null && !definition.ranged &&
                             PlayerBuffs.Instance != null &&
                             PlayerBuffs.Instance.DualWieldActive;

        RuntimeAnimatorController targetController = dedicatedDual
            ? GetDualWieldController()
            : null;

        if (targetController == null && definition != null)
        {
            targetController = definition.animatorOverride;
        }

        if (targetController == null) targetController = baseAnimatorController;

        if (targetController != null && animator.runtimeAnimatorController != targetController)
        {
            animator.runtimeAnimatorController = targetController;
        }

        if (playerAnimation != null) playerAnimation.RefreshAnimator();
    }

    public string GetCurrentBranchName() => WeaponProgression.GetBranchName(currentBranch);

    public WeaponTierCost GetNextTierCost()
    {
        int next = Mathf.Clamp(currentTier + 1, 1, WeaponProgression.MaxTier);
        return WeaponProgression.GetCost(next);
    }

    public bool IsIntermissionPhase()
    {
        WaveManager wm = WaveManager.Instance;
        return wm == null || wm.CurrentPhase == WaveManager.Phase.Intermission || wm.CurrentPhase == WaveManager.Phase.Stopped;
    }

    public bool CanUpgradeTier(out string reason)
    {
        reason = string.Empty;
        if (!branchChosen) { reason = "Сначала выберите ветку оружия (клавиши 1–4)"; return false; }
        if (currentTier >= WeaponProgression.MaxTier) { reason = "Достигнут максимальный тир"; return false; }
        if (!IsIntermissionPhase()) { reason = "Улучшать оружие можно только между волнами"; return false; }

        int next = currentTier + 1;
        WeaponTierCost cost = WeaponProgression.GetCost(next);
        EconomyManager econ = EconomyManager.Instance;
        if (econ == null) { reason = "Экономика ещё не готова"; return false; }

        // Material/building requirements
        if (cost.requiredSawmillLevel > 0 && GetMaxBuildingLevel(BuildManager.BuildingType.Sawmill) < cost.requiredSawmillLevel)
        { reason = "Нужна лесопилка ур. " + cost.requiredSawmillLevel; return false; }
        if (cost.requiredQuarryLevel > 0 && GetMaxBuildingLevel(BuildManager.BuildingType.Quarry) < cost.requiredQuarryLevel)
        { reason = "Нужна каменоломня ур. " + cost.requiredQuarryLevel; return false; }
        if (cost.requiredStorageTier > 0 && econ.StorageTier < cost.requiredStorageTier)
        { reason = "Нужен склад ур. " + cost.requiredStorageTier; return false; }

        if (!econ.CanAfford(cost.gold, cost.wood, cost.stone))
        { reason = "Не хватает ресурсов"; return false; }

        return true;
    }

    private static int GetMaxBuildingLevel(BuildManager.BuildingType type)
    {
        int max = 0;
        var list = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < list.Count; i++)
        {
            BuildingHealth b = list[i];
            if (b == null || b.IsDestroyed) continue;
            if (b.Kind != type) continue;
            if (b.Level > max) max = b.Level;
        }
        return max;
    }

    public bool TryUpgradeTier()
    {
        if (!CanUpgradeTier(out _)) return false;
        int next = currentTier + 1;
        WeaponTierCost cost = WeaponProgression.GetCost(next);
        if (EconomyManager.Instance == null) return false;
        if (!EconomyManager.Instance.Spend(cost.gold, cost.wood, cost.stone)) return false;

        currentTier = next;
        ApplyCurrentBranchTier(true);
        WeaponProgressionChanged?.Invoke();
        return true;
    }

    public void ChooseBranch(WeaponBranch branch)
    {
        if (branchChosen) return; // chosen once at run start
        currentBranch = branch;
        currentTier = 1;
        branchChosen = true;
        ApplyCurrentBranchTier(true);
        WeaponProgressionChanged?.Invoke();
    }

    private void ApplyCurrentBranchTier(bool force)
    {
        // Map branch to a base weapon definition index from existing weapons array.
        int baseIndex = GetBaseIndexForBranch(currentBranch);
        if (weapons == null || weapons.Length == 0) return;
        baseIndex = Mathf.Clamp(baseIndex, 0, weapons.Length - 1);

        // Ensure the target slot exists: we reuse the base slot but override stats by tier.
        BuildRuntimeDefinitionForTier(baseIndex, currentBranch, currentTier);
        ApplyWeapon(baseIndex, force);
    }

    private int GetBaseIndexForBranch(WeaponBranch branch)
    {
        // Current weapons: 0 Sword, 1 Greatsword, 2 Spear, 3 Hammer, 4 Bow
        switch (branch)
        {
            case WeaponBranch.Blunt: return 3;
            case WeaponBranch.Piercing: return 2;
            case WeaponBranch.Slashing: return 1; // двуручный меч — база для плавной кривой урона 1–5 тира
            case WeaponBranch.Ranged: return 4;
            default: return 0;
        }
    }

    private void BuildRuntimeDefinitionForTier(int slotIndex, WeaponBranch branch, int tier)
    {
        if (weapons == null || slotIndex < 0 || slotIndex >= weapons.Length) return;
        WeaponDefinition baseDef = weapons[slotIndex];
        if (baseDef == null) return;

        if (!baseDefRuntimeCached) CacheBaseDefinitions();

        WeaponDefinition src = originalWeapons != null && slotIndex < originalWeapons.Length && originalWeapons[slotIndex] != null
            ? originalWeapons[slotIndex] : baseDef;
        // Also get a "style source" for animation defaults (sword/polearm/hammer/bow)
        WeaponDefinition styleSrc = GetStyleSourceDef(branch, tier, src);

        float tierMul = GetTierDamageMultiplier(branch, tier);
        float radiusMul = GetTierRadiusMultiplier(branch, tier);
        int targetDelta = GetTierTargetDelta(branch, tier);

        // Base stats from the final/base def of that branch for consistency
        baseDef.damage = src.damage * tierMul;
        baseDef.hitRadius = src.hitRadius * radiusMul;
        baseDef.attackCooldown = src.attackCooldown * GetTierCooldownMultiplier(branch, tier);
        baseDef.attackArc = Mathf.Clamp(src.attackArc * GetTierArcMultiplier(branch, tier), 60f, 360f);
        baseDef.maxTargets = src.maxTargets <= 0
            ? 0
            : Mathf.Max(1, src.maxTargets + targetDelta);
        baseDef.displayName = GetTierDisplayName(branch, tier);
        baseDef.attackStyle = styleSrc.attackStyle;
        baseDef.animatorOverride = styleSrc.animatorOverride;
        baseDef.comboResetWindow = Mathf.Max(0.8f, src.comboResetWindow - (tier <= 2 ? 0.15f : 0f));
        baseDef.finisherDamageMultiplier = GetTierFinisherMultiplier(branch, tier);
        baseDef.armorPierce = Mathf.Clamp01(src.armorPierce * GetTierPierceMultiplier(branch, tier));
        baseDef.shieldPierce = Mathf.Clamp01(src.shieldPierce * GetTierPierceMultiplier(branch, tier));
        baseDef.ranged = styleSrc.ranged;
        baseDef.projectileSpeed = src.projectileSpeed;
        baseDef.projectileLifetime = src.projectileLifetime;
        baseDef.projectileGravity = src.projectileGravity;
        baseDef.projectilesPerShot = src.projectilesPerShot;
        baseDef.projectileSpread = src.projectileSpread;
        baseDef.projectileArmorPierce = src.projectileArmorPierce;

        // Model choice
        ApplyTierModel(baseDef, styleSrc, branch, tier);

        // Combo: use source combo but scale per-step multipliers/windows to feel distinct.
        ApplyTierCombo(baseDef, src, branch, tier);
    }

    private WeaponDefinition GetStyleSourceDef(WeaponBranch branch, int tier, WeaponDefinition fallback)
    {
        if (originalWeapons == null) return fallback;
        int idx;
        switch (branch)
        {
            case WeaponBranch.Blunt: idx = 3; break;
            case WeaponBranch.Piercing: idx = 2; break;
            case WeaponBranch.Slashing: idx = (tier >= 4) ? 1 : 0; break; // 4=long sword uses 2H feel? keep 1 for anim variety, 5 is greatsword
            case WeaponBranch.Ranged: idx = 4; break;
            default: idx = 0; break;
        }
        if (idx >= 0 && idx < originalWeapons.Length && originalWeapons[idx] != null) return originalWeapons[idx];
        return fallback;
    }

    private void ApplyTierModel(WeaponDefinition def, WeaponDefinition styleSrc, WeaponBranch branch, int tier)
    {
        // Все префабы Pure Poly вытянуты вдоль +Y, рукоять находится около начала координат,
        // поэтому дополнительный поворот не нужен (в отличие от старых префабов).
        def.modelKind = WeaponModelKind.Prefab;
        def.modelPrefab = null;
        def.gripLocalPosition = Vector3.zero;
        def.gripLocalEuler = Vector3.zero;
        def.gripRoll = 0f;
        def.gripLocalScale = Vector3.one;
        def.attackStyle = styleSrc.attackStyle;
        def.animatorOverride = styleSrc.animatorOverride;
        def.ranged = false;

        WeaponDefinition sword1H = GetOriginalDef(0);
        WeaponDefinition greatsword2H = GetOriginalDef(1);
        WeaponDefinition spear = GetOriginalDef(2);
        WeaponDefinition hammer = GetOriginalDef(3);

        switch (branch)
        {
            case WeaponBranch.Blunt:
                // Тупое: факел → кастет → молоток → боевой топор → двуручный топор.
                if (tier == 1)
                    SetPackModel(def, ppTorch, hammer, new Vector3(0f, 0.06f, 0f), 1.0f, PlayerAnimation.AttackStyle.OneHanded, sword1H);
                else if (tier == 2)
                    SetPackModel(def, ppFist, hammer, new Vector3(0f, 0.02f, 0f), 1.7f, PlayerAnimation.AttackStyle.OneHanded, sword1H);
                else if (tier == 3)
                    SetPackModel(def, ppHammer, hammer, new Vector3(0f, 0.08f, 0f), 0.92f, PlayerAnimation.AttackStyle.TwoHanded, hammer);
                else if (tier == 4)
                    SetPackModel(def, ppBattleAxe, hammer, new Vector3(0f, 0.10f, 0f), 1.15f, PlayerAnimation.AttackStyle.TwoHanded, hammer);
                else
                    SetPackModel(def, ppGreatAxe, hammer, new Vector3(0f, 0.16f, 0f), 0.95f, PlayerAnimation.AttackStyle.TwoHanded, hammer);
                break;

            case WeaponBranch.Piercing:
                // Колющее: заточка → кинжал → короткое копьё → пика → тяжёлое копьё.
                if (tier == 1)
                    SetPackModel(def, ppThrowingKnife, spear, new Vector3(0f, 0.03f, 0f), 1.15f, PlayerAnimation.AttackStyle.OneHanded, sword1H);
                else if (tier == 2)
                    SetPackModel(def, ppDagger, spear, new Vector3(0f, 0.05f, 0f), 0.95f, PlayerAnimation.AttackStyle.OneHanded, sword1H);
                else if (tier == 3)
                    SetPackModel(def, ppSpearShort, spear, new Vector3(0f, 0.08f, 0f), 0.95f, PlayerAnimation.AttackStyle.Polearm, spear);
                else if (tier == 4)
                    SetPackModel(def, ppSpearLong, spear, new Vector3(0f, 0.10f, 0f), 0.92f, PlayerAnimation.AttackStyle.Polearm, spear);
                else
                    SetPackModel(def, ppSpearLong, spear, new Vector3(0f, 0.10f, 0f), 1.08f, PlayerAnimation.AttackStyle.Polearm, spear);
                break;

            case WeaponBranch.Slashing:
                // Режущее: заточка (процедурная) → кинжал → меч → двуручный меч → коса.
                if (tier == 1)
                {
                    def.modelKind = WeaponModelKind.ProceduralKnife;
                    def.modelPrefab = null;
                    def.gripLocalPosition = new Vector3(0f, 0.02f, 0f);
                    def.gripLocalEuler = Vector3.zero;
                    def.gripRoll = 0f;
                    def.gripLocalScale = Vector3.one;
                    def.attackStyle = PlayerAnimation.AttackStyle.OneHanded;
                    def.animatorOverride = sword1H.animatorOverride;
                }
                else if (tier == 2)
                    SetPackModel(def, ppDagger, sword1H, new Vector3(0f, 0.05f, 0f), 0.95f, PlayerAnimation.AttackStyle.OneHanded, sword1H);
                else if (tier == 3)
                    SetPackModel(def, ppSword, sword1H, new Vector3(0f, 0.06f, 0f), 0.98f, PlayerAnimation.AttackStyle.OneHanded, sword1H);
                else if (tier == 4)
                    SetPackModel(def, ppLongSword, greatsword2H, new Vector3(0f, 0.08f, 0f), 0.95f, PlayerAnimation.AttackStyle.TwoHanded, greatsword2H);
                else
                    SetPackModel(def, ppScythe, greatsword2H, new Vector3(0f, 0.16f, 0f), 0.95f, PlayerAnimation.AttackStyle.TwoHanded, greatsword2H);
                break;

            case WeaponBranch.Ranged:
                // Дальнобойное: процедурные луки (тиры 1–3), Pure Poly лук (тиры 4–5).
                def.modelKind = WeaponModelKind.ProceduralBow;
                def.modelPrefab = null;
                def.gripLocalPosition = styleSrc.gripLocalPosition;
                def.gripLocalEuler = Vector3.zero;
                def.gripRoll = 0f;
                def.gripLocalScale = Vector3.one * (0.85f + 0.05f * tier);
                def.ranged = true;
                def.attackStyle = styleSrc.attackStyle;
                def.animatorOverride = styleSrc.animatorOverride;
                if (tier >= 4 && ppBow != null)
                {
                    def.modelPrefab = ppBow;
                    def.gripLocalScale = Vector3.one * (tier == 4 ? 1.0f : 1.12f);
                }
                break;
        }
    }

    /// <summary>
    /// Назначает модель из пака Pure Poly. Если ссылка на префаб не задана в сцене,
    /// используется исходный префаб ветки как безопасный запасной вариант.
    /// </summary>
    private void SetPackModel(WeaponDefinition def, GameObject packPrefab, WeaponDefinition fallbackSrc,
        Vector3 gripPosition, float scale, PlayerAnimation.AttackStyle style, WeaponDefinition animSource)
    {
        def.modelKind = WeaponModelKind.Prefab;
        def.modelPrefab = packPrefab != null ? packPrefab : fallbackSrc.modelPrefab;
        def.attackStyle = style;
        if (animSource != null && animSource.animatorOverride != null)
            def.animatorOverride = animSource.animatorOverride;

        if (packPrefab != null)
        {
            def.gripLocalPosition = gripPosition;
            def.gripLocalEuler = Vector3.zero;
            def.gripRoll = 0f;
            def.gripLocalScale = Vector3.one * scale;
        }
        else
        {
            def.gripLocalPosition = fallbackSrc.gripLocalPosition;
            def.gripLocalEuler = fallbackSrc.gripLocalEuler;
            def.gripRoll = fallbackSrc.gripRoll;
            def.gripLocalScale = fallbackSrc.gripLocalScale * Mathf.Lerp(0.8f, 1.05f, Mathf.Clamp01((scale - 0.8f) / 0.4f));
        }
    }

    /// <summary>
    /// Лёгкая цветовая огранка префабов высоких тиров: 4 — холодная сталь,
    /// 5 — золото с мягким свечением. Не меняет исходные ассеты (только инстансы материалов).
    /// </summary>
    private static void ApplyTierAppearance(GameObject root, int tier)
    {
        if (root == null || tier < 4) return;

        Color tint = tier >= 5
            ? new Color(1.0f, 0.86f, 0.58f, 1f)
            : new Color(0.88f, 0.94f, 1.0f, 1f);
        Color emission = new Color(0.30f, 0.20f, 0.05f, 1f);

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;

            Material[] mats = r.materials;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null) continue;

                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", mat.GetColor("_BaseColor") * tint);
                else if (mat.HasProperty("_Color"))
                    mat.SetColor("_Color", mat.GetColor("_Color") * tint);

                if (tier >= 5 && mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emission);
                }
            }
            r.materials = mats;
        }
    }

    private WeaponDefinition GetOriginalDef(int index)
    {
        if (originalWeapons != null && index >= 0 && index < originalWeapons.Length && originalWeapons[index] != null) return originalWeapons[index];
        if (weapons != null && index >= 0 && index < weapons.Length && weapons[index] != null) return weapons[index];
        return weapons[0];
    }

    private GameObject GetOriginalPrefab(int index)
    {
        WeaponDefinition d = GetOriginalDef(index);
        return d != null ? d.modelPrefab : null;
    }

    private void ApplyTierCombo(WeaponDefinition def, WeaponDefinition src, WeaponBranch branch, int tier)
    {
        // Clone combo from source
        if (src.combo != null && src.combo.Length > 0)
        {
            def.combo = new WeaponComboStep[src.combo.Length];
            for (int i = 0; i < src.combo.Length; i++)
            {
                WeaponComboStep s = src.combo[i];
                if (s == null) { def.combo[i] = new WeaponComboStep(); continue; }
                def.combo[i] = new WeaponComboStep
                {
                    animationTrigger = s.animationTrigger,
                    damageMultiplier = s.damageMultiplier * (0.85f + 0.05f * tier),
                    radiusMultiplier = s.radiusMultiplier * (0.9f + 0.03f * tier),
                    arcMultiplier = s.arcMultiplier,
                    staggerMultiplier = s.staggerMultiplier * (0.9f + 0.04f * tier),
                    cooldownMultiplier = s.cooldownMultiplier,
                    description = s.description
                };
            }
        }

        // Tier-specific feel
        if (branch == WeaponBranch.Blunt)
        {
            def.spinAttack = (tier >= 4);
            def.spinDuration = 0.55f + 0.08f * tier;
            if (def.maxTargets > 0 && tier >= 5) def.maxTargets += 1;
            def.attackArc = tier <= 2 ? 120f : (tier == 3 ? 150f : 180f);
            // Blunt: slower but heavier finishers
            if (def.combo != null && def.combo.Length > 0)
                def.combo[def.combo.Length - 1].damageMultiplier *= 1.1f + 0.05f * tier;
        }
        else if (branch == WeaponBranch.Piercing)
        {
            def.spinAttack = false;
            def.attackArc = 70f + 8f * tier;
            def.maxTargets = Mathf.Clamp(1 + tier, 2, 6);
        }
        else if (branch == WeaponBranch.Slashing)
        {
            def.spinAttack = (tier >= 5);
            def.spinDuration = 0.7f;
            def.attackArc = 110f + 10f * tier;
            def.maxTargets = Mathf.Clamp(2 + tier / 2, 2, 8);
        }
        else if (branch == WeaponBranch.Ranged)
        {
            def.spinAttack = false;
            def.maxTargets = 1;
            def.attackArc = 30f;
        }
    }

    private static float GetTierArcMultiplier(WeaponBranch branch, int tier)
    {
        if (branch == WeaponBranch.Ranged) return 1f;
        if (branch == WeaponBranch.Piercing) return 0.75f + 0.05f * tier;
        return 0.85f + 0.05f * tier;
    }

    private static float GetTierFinisherMultiplier(WeaponBranch branch, int tier)
    {
        float baseVal = branch == WeaponBranch.Blunt ? 1.35f : branch == WeaponBranch.Slashing ? 1.25f : branch == WeaponBranch.Piercing ? 1.3f : 1.0f;
        return baseVal + 0.06f * (tier - 1);
    }

    private static float GetTierPierceMultiplier(WeaponBranch branch, int tier)
    {
        if (tier <= 1) return 0.25f;
        if (tier == 2) return 0.5f;
        if (tier == 3) return 0.75f;
        if (tier == 4) return 0.9f;
        return 1.0f;
    }

    private WeaponDefinition[] originalWeapons;
    private bool baseDefRuntimeCached;
    private void CacheBaseDefinitions()
    {
        if (weapons == null) return;
        originalWeapons = new WeaponDefinition[weapons.Length];
        for (int i = 0; i < weapons.Length; i++)
        {
            var w = weapons[i];
            if (w == null) continue;
            originalWeapons[i] = w.Clone();
        }
        baseDefRuntimeCached = true;
    }

    private static float GetTierDamageMultiplier(WeaponBranch branch, int tier)
    {
        // Tier 5 = 1.0 of base (final weapon), tier 1 is weak.
        switch (tier)
        {
            case 1: return 0.35f;
            case 2: return 0.55f;
            case 3: return 0.75f;
            case 4: return 0.90f;
            default: return 1.00f;
        }
    }

    private static float GetTierRadiusMultiplier(WeaponBranch branch, int tier)
    {
        switch (tier)
        {
            case 1: return 0.75f;
            case 2: return 0.85f;
            case 3: return 0.92f;
            case 4: return 0.97f;
            default: return 1.00f;
        }
    }

    private static float GetTierCooldownMultiplier(WeaponBranch branch, int tier)
    {
        // Earlier tiers a bit quicker/lighter.
        switch (tier)
        {
            case 1: return 0.90f;
            case 2: return 0.95f;
            case 3: return 0.98f;
            case 4: return 1.00f;
            default: return 1.00f;
        }
    }

    private static int GetTierTargetDelta(WeaponBranch branch, int tier)
    {
        if (branch == WeaponBranch.Ranged || branch == WeaponBranch.Piercing) return 0;
        switch (tier)
        {
            case 1: return -2;
            case 2: return -1;
            case 3: return 0;
            case 4: return 0;
            default: return 0;
        }
    }

    public static string GetTierDisplayName(WeaponBranch branch, int tier)
    {
        switch (branch)
        {
            case WeaponBranch.Blunt:
                switch (tier)
                {
                    case 1: return "Факел";
                    case 2: return "Кастет";
                    case 3: return "Молоток";
                    case 4: return "Боевой топор";
                    default: return "Двуручный топор";
                }
            case WeaponBranch.Piercing:
                switch (tier)
                {
                    case 1: return "Заточка";
                    case 2: return "Кинжал";
                    case 3: return "Короткое копьё";
                    case 4: return "Пика";
                    default: return "Тяжёлое копьё";
                }
            case WeaponBranch.Slashing:
                switch (tier)
                {
                    case 1: return "Заточка";
                    case 2: return "Кинжал";
                    case 3: return "Меч";
                    case 4: return "Двуручный меч";
                    default: return "Коса";
                }
            case WeaponBranch.Ranged:
                switch (tier)
                {
                    case 1: return "Лёгкий лук";
                    case 2: return "Охотничий лук";
                    case 3: return "Боевой лук";
                    case 4: return "Составной лук";
                    default: return "Тяжёлый лук";
                }
            default: return "Оружие";
        }
    }

    private GameObject CreateQuiverModel()
    {
        if (ppQuiver == null) return ProceduralWeaponModels.CreateQuiver();

        GameObject root = new GameObject("QuiverPackRoot");
        GameObject visual = Instantiate(ppQuiver, root.transform);
        visual.transform.localPosition = new Vector3(0f, -0.32f, 0f);
        visual.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
        visual.transform.localScale = Vector3.one * 1.05f;
        return root;
    }

    private GameObject CreateProceduralMeleeModel(WeaponModelKind kind, int tier)
    {
        switch (kind)
        {
            case WeaponModelKind.ProceduralStick: return ProceduralWeaponModels.CreateStick(tier);
            case WeaponModelKind.ProceduralClub: return ProceduralWeaponModels.CreateClub(tier);
            case WeaponModelKind.ProceduralSharpStick: return ProceduralWeaponModels.CreateSharpStick(tier);
            case WeaponModelKind.ProceduralKnife: return ProceduralWeaponModels.CreateSimpleKnife(tier);
            default: return ProceduralWeaponModels.CreateStick(tier);
        }
    }

    private void ApplyWeapon(int index, bool force)
    {
        if (weapons == null || index < 0 || index >= weapons.Length) return;

        WeaponDefinition definition = weapons[index];
        if (definition == null ||
            (definition.modelKind == WeaponModelKind.Prefab && definition.modelPrefab == null))
        {
            Debug.LogWarning("[WeaponSystem] \u0423 \u043E\u0440\u0443\u0436\u0438\u044F " + index + " \u043D\u0435 \u043D\u0430\u0437\u043D\u0430\u0447\u0435\u043D\u0430 \u043C\u043E\u0434\u0435\u043B\u044C.");
            return;
        }

        // Зону урона вынимаем из старой модели до её уничтожения
        if (meleeWeapon != null)
        {
            meleeWeapon.CancelRangedAttack();
            meleeWeapon.transform.SetParent(transform, false);
            meleeWeapon.muzzle = null;
        }

        Transform socket = weaponSocket != null ? weaponSocket : transform;

        // Копия в левой руке ссылается на старую модель — убираем её заранее.
        ClearOffhandModel();

        if (currentModel != null)
        {
            Destroy(currentModel);
            currentModel = null;
        }

        if (currentQuiver != null)
        {
            Destroy(currentQuiver);
            currentQuiver = null;
        }

        // Страховка от «залипших» моделей: удаляем все дочерние объекты оружия.
        DestroyStaleWeaponModels(socket);

        if (definition.modelKind == WeaponModelKind.ProceduralBow)
        {
            if (definition.modelPrefab != null)
            {
                // Лук Pure Poly: корень ведёт прицеливание (ProceduralBowAim), а меш
                // повёрнут так, чтобы дуги смотрели вперёд (+Z), как у процедурного лука.
                currentModel = new GameObject("BowPackRoot");
                currentModel.transform.SetParent(transform, false);
                currentModel.transform.localPosition = Vector3.zero;
                currentModel.transform.localRotation = Quaternion.identity;
                currentModel.transform.localScale = definition.gripLocalScale;

                GameObject bowVisual = Instantiate(definition.modelPrefab, currentModel.transform);
                bowVisual.transform.localPosition = Vector3.zero;
                bowVisual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                bowVisual.transform.localScale = Vector3.one;
                ApplyTierAppearance(bowVisual, currentTier);

                GameObject muzzle = new GameObject("Muzzle");
                muzzle.transform.SetParent(currentModel.transform, false);
                muzzle.transform.localPosition = new Vector3(0f, 0.08f, 0.16f);
                muzzle.transform.localRotation = Quaternion.identity;
            }
            else
            {
                currentModel = ProceduralWeaponModels.CreateBow(currentTier);
                currentModel.transform.SetParent(transform, false);
                currentModel.transform.localPosition = Vector3.zero;
                currentModel.transform.localRotation = Quaternion.identity;
                currentModel.transform.localScale = definition.gripLocalScale;
            }

            ProceduralBowAim aim = currentModel.AddComponent<ProceduralBowAim>();
            aim.Init(leftHandSocket, transform, definition.gripLocalPosition, animator);

            currentQuiver = CreateQuiverModel();
            currentQuiver.transform.SetParent(transform, true);
            SetLayerRecursively(currentQuiver, gameObject.layer);

            QuiverAttachment quiver = currentQuiver.AddComponent<QuiverAttachment>();
            quiver.Init(spineSocket, transform,
                new Vector3(0.16f, 0.12f, -0.18f),
                new Vector3(12f, 0f, 24f));
        }
        else if (definition.modelKind == WeaponModelKind.ProceduralStick ||
                 definition.modelKind == WeaponModelKind.ProceduralClub ||
                 definition.modelKind == WeaponModelKind.ProceduralSharpStick ||
                 definition.modelKind == WeaponModelKind.ProceduralKnife)
        {
            currentModel = CreateProceduralMeleeModel(definition.modelKind, currentTier);
            currentModel.transform.SetParent(socket, false);
            currentModel.transform.localPosition = definition.gripLocalPosition;
            currentModel.transform.localRotation =
                Quaternion.Euler(definition.gripLocalEuler) * Quaternion.Euler(0f, definition.gripRoll, 0f);
            currentModel.transform.localScale = definition.gripLocalScale;
        }
        else
        {
            currentModel = Instantiate(definition.modelPrefab, socket);
            currentModel.transform.localPosition = definition.gripLocalPosition;
            currentModel.transform.localRotation =
                Quaternion.Euler(definition.gripLocalEuler) * Quaternion.Euler(0f, definition.gripRoll, 0f);
            currentModel.transform.localScale = definition.gripLocalScale;
            ApplyTierAppearance(currentModel, currentTier);
        }
        currentModel.name = "Weapon_" + definition.displayName;
        SetLayerRecursively(currentModel, gameObject.layer);

        currentIndex = index;
        savedIndex = index;

        // У каждого оружия свой набор клипов Combo1/2/3. Override-контроллер
        // сохраняет общий граф состояний, но подменяет анимации.
        // Во время баффа двойного оружия клипы заменяются отдельным набором.
        ApplyAnimatorController(definition);

        if (meleeWeapon != null)
        {
            meleeWeapon.transform.SetParent(currentModel.transform, false);
            meleeWeapon.transform.localPosition = Vector3.zero;
            meleeWeapon.transform.localRotation = Quaternion.identity;
            meleeWeapon.transform.localScale = Vector3.one;

            if (definition.modelKind == WeaponModelKind.ProceduralBow)
            {
                meleeWeapon.muzzle = FindChildByName(currentModel.transform, "Muzzle");
            }

            BoxCollider box = meleeWeapon.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.isTrigger = true;
                box.center = Vector3.zero;
                box.size = new Vector3(0.7f, 1.87f, 0.7f);
            }
        }

        RefreshBuffEffects();

        Debug.Log($"[WeaponSystem] \u0412\u044B\u0431\u0440\u0430\u043D\u043E \u043E\u0440\u0443\u0436\u0438\u0435: {definition.displayName}");
        WeaponChanged?.Invoke(index);
    }

    /// <summary>
    /// Пересчитывает текущее оружие после появления/окончания баффа: урон,
    /// скорость атаки, число целей, свечение и второй клинок.
    /// </summary>
    public void RefreshBuffEffects()
    {
        if (IsRemote) return;

        WeaponDefinition definition = CurrentWeapon;
        if (definition == null) return;

        // Сначала создаём/убираем вторую зону, потом синхронизируем её параметры.
        RebuildBuffVisuals(definition);
        ApplyMeleeStats(definition);
        ApplyAnimatorController(definition);

        if (meleeWeapon != null) meleeWeapon.RefreshTrail();
        if (offhandMeleeWeapon != null) offhandMeleeWeapon.RefreshTrail();
    }

    private void ApplyMeleeStats(WeaponDefinition definition)
    {
        if (definition == null) return;

        PlayerBuffs buffs = PlayerBuffs.Instance;
        float damageMultiplier = buffs != null ? Mathf.Max(1f, buffs.DamageMultiplier) : 1f;
        int bonusTargets = buffs != null ? Mathf.Max(0, buffs.BonusTargets) : 0;
        bool dualRanged = buffs != null && buffs.DualWieldActive && definition.ranged;

        ApplyMeleeStats(meleeWeapon, definition, damageMultiplier, bonusTargets,
            definition.ranged, dualRanged);

        // Копия в левой руке всегда ближняя и наносит такой же урон,
        // поэтому суммарный урон двойного оружия ровно в два раза выше.
        ApplyMeleeStats(offhandMeleeWeapon, definition, damageMultiplier, bonusTargets,
            false, false);
    }

    private static void ApplyMeleeStats(MeleeWeapon zone, WeaponDefinition definition,
        float damageMultiplier, int bonusTargets, bool ranged, bool addDualProjectile)
    {
        if (zone == null || definition == null) return;

        zone.damage = definition.damage * UpgradeSystem.DamageMultiplier * damageMultiplier;
        zone.hitRadius = definition.hitRadius * UpgradeSystem.HitRadiusMultiplier;
        zone.attackArc = definition.attackArc;
        zone.damageType = definition.damageType;
        zone.maxTargets = definition.maxTargets > 0
            ? definition.maxTargets + bonusTargets
            : 0;
        zone.spinAttack = definition.spinAttack;

        zone.ranged = ranged;
        zone.projectileSpeed = definition.projectileSpeed;
        zone.projectileLifetime = definition.projectileLifetime;
        zone.projectileGravity = definition.projectileGravity;
        zone.projectilesPerShot = Mathf.Max(1, definition.projectilesPerShot) +
                                  (addDualProjectile ? 1 : 0);
        zone.projectileSpread = definition.projectileSpread;
        zone.projectileArmorPierce = definition.projectileArmorPierce;

        // У лука нет ближней зоны: стрела сама находит цель.
        BoxCollider box = zone.GetComponent<BoxCollider>();
        if (box != null) box.enabled = !ranged;
    }

    private void RebuildBuffVisuals(WeaponDefinition definition)
    {
        if (weaponBuffVisual != null)
        {
            weaponBuffVisual.gameObject.SetActive(false);
            Destroy(weaponBuffVisual.gameObject);
            weaponBuffVisual = null;
        }

        ClearOffhandModel();

        DualWieldPose pose = GetComponent<DualWieldPose>();

        if (currentModel == null || definition == null)
        {
            if (pose != null) pose.SetActive(false);
            return;
        }

        PlayerBuffs buffs = PlayerBuffs.Instance;
        if (buffs == null)
        {
            if (pose != null) pose.SetActive(false);
            return;
        }

        if (buffs.FireWeaponActive || buffs.FrostWeaponActive)
        {
            GameObject glowRoot = new GameObject("WeaponBuffGlowRoot");
            glowRoot.transform.SetParent(currentModel.transform, false);
            weaponBuffVisual = glowRoot.AddComponent<WeaponBuffVisual>();
            weaponBuffVisual.SetElement(buffs.FireWeaponActive
                ? WeaponBuffVisual.Element.Fire
                : WeaponBuffVisual.Element.Frost);
        }

        if (buffs.DualWieldActive)
        {
            // Вторая рука получает точную копию текущего оружия, а не
            // отдельный универсальный клинок.
            offhandModel = CreateOffhandCopy(currentModel);
            SetLayerRecursively(offhandModel, gameObject.layer);

            // У ближнего оружия копия получает настоящую вторую зону урона.
            // Лук остаётся визуальным: его сила — дополнительная стрела.
            if (!definition.ranged)
            {
                offhandMeleeWeapon = CreateOffhandDamageZone(offhandModel);
            }

            DualWieldVisual visual = offhandModel.AddComponent<DualWieldVisual>();
            visual.rightWeapon = currentModel.transform;
            visual.characterRoot = transform;

            // Смещение хвата считаем от настоящей кисти, а не от кости-гнезда:
            // у гнезда может быть собственный сдвиг, который иначе потеряется.
            Transform rightHandBone = animator != null
                ? animator.GetBoneTransform(HumanBodyBones.RightHand)
                : null;
            visual.rightHand = rightHandBone != null ? rightHandBone : weaponSocket;

            if (definition.ranged)
            {
                // Лук занимает левую руку, поэтому второе оружие висит справа.
                visual.hand = weaponSocket;
                visual.mirrorWeapon = false;
                visual.orientationRoot = transform;
                visual.localEuler = new Vector3(0f, 0f, -28f);

                if (pose != null) pose.SetActive(false);
            }
            else
            {
                visual.hand = leftHandSocket;
                visual.mirrorWeapon = true;

                // Левая рука повторяет движение правой, поэтому удар
                // становится двойным, а не просто «вторая модель в кисти».
                if (animator != null)
                {
                    if (pose == null) pose = gameObject.AddComponent<DualWieldPose>();
                    if (!pose.IsInitialized) pose.Init(animator, transform);
                    pose.SetActive(true);
                }
            }
        }
        else if (pose != null)
        {
            pose.SetActive(false);
        }
    }

    /// <summary>
    /// Вторая зона удара на копии оружия. Параметры ей выдаёт ApplyMeleeStats:
    /// урон такой же, как у основной зоны, поэтому суммарный урон удваивается.
    /// </summary>
    private MeleeWeapon CreateOffhandDamageZone(GameObject copy)
    {
        if (copy == null) return null;

        GameObject zoneObject = new GameObject("OffhandDamageZone");
        zoneObject.layer = copy.layer;
        zoneObject.transform.SetParent(copy.transform, false);
        zoneObject.transform.localPosition = Vector3.zero;
        zoneObject.transform.localRotation = Quaternion.identity;
        zoneObject.transform.localScale = Vector3.one;

        BoxCollider box = zoneObject.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = Vector3.zero;
        box.size = new Vector3(0.7f, 1.87f, 0.7f);

        MeleeWeapon zone = zoneObject.AddComponent<MeleeWeapon>();
        zone.secondaryZone = true;
        zone.ranged = false;
        zone.muzzle = null;
        return zone;
    }

    private void ClearOffhandModel()
    {
        offhandMeleeWeapon = null;

        if (offhandModel == null) return;

        offhandModel.SetActive(false);
        Destroy(offhandModel);
        offhandModel = null;
    }

    /// <summary>
    /// Точная визуальная копия оружия. Из копии убираются зона урона,
    /// стрельба, коллайдеры и звук — она должна быть только моделью.
    /// </summary>
    private GameObject CreateOffhandCopy(GameObject source)
    {
        GameObject copy = Instantiate(source, transform, true);
        copy.name = "Offhand_" + source.name;

        MeleeWeapon[] meleeZones = copy.GetComponentsInChildren<MeleeWeapon>(true);
        for (int i = 0; i < meleeZones.Length; i++)
        {
            MeleeWeapon zone = meleeZones[i];
            if (zone == null) continue;

            zone.enabled = false;
            if (zone.gameObject == copy) Destroy(zone);
            else Destroy(zone.gameObject);
        }

        ProceduralBowAim[] aims = copy.GetComponentsInChildren<ProceduralBowAim>(true);
        for (int i = 0; i < aims.Length; i++)
        {
            if (aims[i] == null) continue;
            aims[i].enabled = false;
            Destroy(aims[i]);
        }

        WeaponBuffVisual[] glows = copy.GetComponentsInChildren<WeaponBuffVisual>(true);
        for (int i = 0; i < glows.Length; i++)
        {
            if (glows[i] == null) continue;

            glows[i].enabled = false;
            Transform glowRoot = glows[i].transform;

            // Свечение создаётся отдельной обёрткой: убираем её целиком,
            // чтобы на копии не осталось статичных сфер и лишнего света.
            if (glowRoot != copy.transform && glowRoot.name == "WeaponBuffGlowRoot")
            {
                Destroy(glowRoot.gameObject);
            }
            else
            {
                Transform glow = glowRoot.Find("WeaponBuffGlow");
                if (glow != null) Destroy(glow.gameObject);
                Destroy(glows[i]);
            }
        }

        DualWieldVisual[] dualVisuals = copy.GetComponentsInChildren<DualWieldVisual>(true);
        for (int i = 0; i < dualVisuals.Length; i++)
        {
            if (dualVisuals[i] == null) continue;
            dualVisuals[i].enabled = false;
            Destroy(dualVisuals[i]);
        }

        Collider[] colliders = copy.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] == null) continue;
            colliders[i].enabled = false;
            Destroy(colliders[i]);
        }

        Rigidbody[] bodies = copy.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            if (bodies[i] == null) continue;
            bodies[i].isKinematic = true;
            Destroy(bodies[i]);
        }

        AudioSource[] audio = copy.GetComponentsInChildren<AudioSource>(true);
        for (int i = 0; i < audio.Length; i++)
        {
            if (audio[i] == null) continue;
            audio[i].Stop();
            audio[i].enabled = false;
            Destroy(audio[i]);
        }

        Animator[] animators = copy.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            if (animators[i] == null) continue;
            animators[i].enabled = false;
            Destroy(animators[i]);
        }

        TrailRenderer[] trails = copy.GetComponentsInChildren<TrailRenderer>(true);
        for (int i = 0; i < trails.Length; i++)
        {
            if (trails[i] == null) continue;
            trails[i].emitting = false;
            trails[i].Clear();
        }

        return copy;
    }

    private void RemoveOldSwordVisual()
    {
        if (string.IsNullOrEmpty(oldSwordName)) return;

        Transform root = weaponSocket != null ? weaponSocket : transform;
        Transform oldSword = FindChildByName(root, oldSwordName);
        if (oldSword == null) return;

        if (meleeWeapon != null &&
            (meleeWeapon.transform == oldSword || meleeWeapon.transform.IsChildOf(oldSword)))
        {
            meleeWeapon.transform.SetParent(transform, false);
            meleeWeapon.transform.localPosition = Vector3.zero;
            meleeWeapon.transform.localRotation = Quaternion.identity;
            meleeWeapon.transform.localScale = Vector3.one;
        }

        Destroy(oldSword.gameObject);
    }

    private static void DestroyStaleWeaponModels(Transform socket)
    {
        if (socket == null) return;

        for (int i = socket.childCount - 1; i >= 0; i--)
        {
            Transform child = socket.GetChild(i);
            if (!child.name.StartsWith("Weapon_", System.StringComparison.Ordinal)) continue;

            // Зону урона не трогаем — она уже вынута из модели.
            MeleeWeapon zone = child.GetComponentInChildren<MeleeWeapon>(true);
            if (zone != null) zone.transform.SetParent(null, false);

            Destroy(child.gameObject);
        }
    }

    private static Transform FindChildByName(Transform root, string name)    {
        if (root == null) return null;
        if (root.name == name) return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildByName(root.GetChild(i), name);
            if (found != null) return found;
        }

        return null;
    }

    private static void SetLayerRecursively(GameObject obj, int layer)
    {
        if (obj == null) return;
        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }
}
