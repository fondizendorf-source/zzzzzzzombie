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
        ProceduralBow = 1
    }

    [Serializable]
    public class WeaponDefinition
    {
        public string displayName = "Оружие";
        public GameObject modelPrefab;
        [Tooltip("Prefab — готовая модель. ProceduralBow — лук, собранный из примитивов.")]
        public WeaponModelKind modelKind = WeaponModelKind.Prefab;

        [Header("Характеристики")]
        public float damage = 50f;
        public float hitRadius = 2.4f;
        public float attackCooldown = 0.55f;
        [Range(30f, 360f)] public float attackArc = 160f;
        public PlayerAnimation.AttackStyle attackStyle = PlayerAnimation.AttackStyle.OneHanded;

        [Header("Тип и количество целей")]
        public DamageType damageType = DamageType.Slashing;
        [Tooltip("Сколько зомби задевает один удар. 0 — без ограничения")]
        public int maxTargets = 3;
        [Tooltip("Круговой удар с пируэтом (для молота)")]
        public bool spinAttack = false;
        [Tooltip("Длительность процедурного пируэта, сек")]
        public float spinDuration = 0.65f;
        [Tooltip("Крутить 360° только на завершающем ударе комбо")]
        public bool spinOnFinisher = false;

        [Header("Пробитие и комбо")]
        [Tooltip("0 — броня работает полностью, 1 — оружие игнорирует броню")]
        [Range(0f, 1f)] public float armorPierce = 0f;
        [Tooltip("0 — щит держит удар, 1 — оружие полностью пробивает щит")]
        [Range(0f, 1f)] public float shieldPierce = 0f;
        [Tooltip("Сколько секунд после начала удара можно продолжить комбо")]
        public float comboResetWindow = 1.6f;
        [Tooltip("Бонус урона завершающего удара комбо")]
        public float finisherDamageMultiplier = 1.35f;
        [Tooltip("Три удара комбо. Пустые шаги заменяются значениями по умолчанию")]
        public WeaponComboStep[] combo = new WeaponComboStep[3];

        [Header("Роль в будущей команде")]
        public string roleName = "";
        [TextArea(2, 3)] public string roleDescription = "";

        [Header("Анимация")]
        [Tooltip("Override-контроллер с клипами Combo1/2/3 под это оружие")]
        public RuntimeAnimatorController animatorOverride;

        [Header("Положение в руке")]
        public Vector3 gripLocalPosition = new Vector3(0f, 0.08f, 0f);
        public Vector3 gripLocalEuler = new Vector3(0f, 0f, 90f);
        [Tooltip("Доворот вокруг оси клинка: лезвие должно смотреть ребром, а не плашмя")]
        public float gripRoll = 90f;
        public Vector3 gripLocalScale = Vector3.one;

        [Header("Дальний бой")]
        [Tooltip("Оружие стреляет снарядами вместо удара по площади")]
        public bool ranged = false;
        public float projectileSpeed = 45f;
        public float projectileLifetime = 4f;
        [Tooltip("Доля гравитации, действующая на снаряд. 0 — прямой полёт")]
        [Range(0f, 1f)] public float projectileGravity = 0.12f;
        public int projectilesPerShot = 1;
        [Tooltip("Полный угол разброса нескольких снарядов, градусы")]
        public float projectileSpread = 0f;
        [Range(0f, 1f)] public float projectileArmorPierce = 0.2f;
    }

    [Header("Набор оружия")]
    [SerializeField] private WeaponDefinition[] weapons = new WeaponDefinition[0];
    [SerializeField] private int startingIndex = 0;

    [Header("Ссылки")]
    [SerializeField] private Transform weaponSocket;
    [SerializeField] private Transform leftHandSocket;
    [SerializeField] private Transform spineSocket;
    [SerializeField] private MeleeWeapon meleeWeapon;
    [SerializeField] private string oldSwordName = "Sword2";

    [Header("Двойное оружие")]
    [Tooltip("Необязательно: override-контроллер с отдельными клипами двойного оружия. " +
             "Если пусто, загружается из Resources/DualWield/Weapon_DualWield.")]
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

    public event Action<int> WeaponChanged;

    public WeaponDefinition[] Weapons => weapons;

    public WeaponDefinition CurrentWeapon =>
        weapons != null && currentIndex >= 0 && currentIndex < weapons.Length
            ? weapons[currentIndex]
            : null;

    public int CurrentIndex => currentIndex;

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
            description = "удар " + (safeIndex + 1)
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

    private void Start()
    {
        if (savedIndex >= 0 && savedIndex < weapons.Length)
        {
            startingIndex = savedIndex;
        }

        RemoveOldSwordVisual();

        if (weapons != null && weapons.Length > 0)
        {
            ApplyWeapon(Mathf.Clamp(startingIndex, 0, weapons.Length - 1), true);
        }
    }

    private void Update()
    {
        if (GameTime.IsPaused) return;
        if (!CanSelectWeapon) return;

        if (Input.GetKeyDown(KeyCode.Z)) SelectWeapon(0);
        else if (Input.GetKeyDown(KeyCode.X)) SelectWeapon(1);
        else if (Input.GetKeyDown(KeyCode.C)) SelectWeapon(2);
        else if (Input.GetKeyDown(KeyCode.V)) SelectWeapon(3);
        else if (Input.GetKeyDown(KeyCode.F)) SelectWeapon(4);
    }

    /// <summary>Пересчитывает характеристики текущего оружия после улучшений.</summary>
    public void RefreshCurrentWeapon()
    {
        if (weapons == null || weapons.Length == 0) return;
        ApplyWeapon(Mathf.Clamp(currentIndex, 0, weapons.Length - 1), true);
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
            Debug.LogWarning("[WeaponSystem] Не найден контроллер двойного оружия. " +
                             "Запустите Tools > Zombie Game > Setup Dual Wield Animation.");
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

        bool dedicatedDual = definition != null && !definition.ranged &&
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

    private void ApplyWeapon(int index, bool force)
    {
        if (weapons == null || index < 0 || index >= weapons.Length) return;

        WeaponDefinition definition = weapons[index];
        if (definition == null ||
            (definition.modelKind == WeaponModelKind.Prefab && definition.modelPrefab == null))
        {
            Debug.LogWarning("[WeaponSystem] У оружия " + index + " не назначена модель.");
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
            // Лук не должен наследовать поворот кисти: руки ведёт процедурная IK.
            currentModel = ProceduralWeaponModels.CreateBow();
            currentModel.transform.SetParent(transform, false);
            currentModel.transform.localPosition = Vector3.zero;
            currentModel.transform.localRotation = Quaternion.identity;
            currentModel.transform.localScale = definition.gripLocalScale;

            ProceduralBowAim aim = currentModel.AddComponent<ProceduralBowAim>();
            aim.Init(leftHandSocket, transform, definition.gripLocalPosition, animator);

            currentQuiver = ProceduralWeaponModels.CreateQuiver();
            currentQuiver.transform.SetParent(transform, true);
            SetLayerRecursively(currentQuiver, gameObject.layer);

            QuiverAttachment quiver = currentQuiver.AddComponent<QuiverAttachment>();
            quiver.Init(spineSocket, transform,
                new Vector3(0.16f, 0.12f, -0.18f),
                new Vector3(12f, 0f, 24f));
        }
        else
        {
            currentModel = Instantiate(definition.modelPrefab, socket);
            currentModel.transform.localPosition = definition.gripLocalPosition;
            currentModel.transform.localRotation =
                Quaternion.Euler(definition.gripLocalEuler) * Quaternion.Euler(0f, definition.gripRoll, 0f);
            currentModel.transform.localScale = definition.gripLocalScale;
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

        Debug.Log($"[WeaponSystem] Выбрано оружие: {definition.displayName}");
        WeaponChanged?.Invoke(index);
    }

    /// <summary>
    /// Пересчитывает текущее оружие после появления/окончания баффа: урон,
    /// скорость атаки, число целей, свечение и второй клинок.
    /// </summary>
    public void RefreshBuffEffects()
    {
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
