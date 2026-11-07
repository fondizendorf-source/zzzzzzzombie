using System;
using UnityEngine;

/// <summary>
/// Система оружия: хранит набор оружия, создаёт выбранную модель в руке,
/// меняет урон/радиус/скорость атаки и не даёт выбирать оружие после начала боя.
/// </summary>
public class WeaponSystem : MonoBehaviour
{
    [Serializable]
    public class WeaponDefinition
    {
        public string displayName = "Оружие";
        public GameObject modelPrefab;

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
    }

    [Header("Набор оружия")]
    [SerializeField] private WeaponDefinition[] weapons = new WeaponDefinition[0];
    [SerializeField] private int startingIndex = 0;

    [Header("Ссылки")]
    [SerializeField] private Transform weaponSocket;
    [SerializeField] private MeleeWeapon meleeWeapon;
    [SerializeField] private string oldSwordName = "Sword2";

    private int currentIndex;
    private GameObject currentModel;
    private Animator animator;
    private PlayerAnimation playerAnimation;
    private RuntimeAnimatorController baseAnimatorController;

    private static int savedIndex = -1;

    public event Action<int> WeaponChanged;

    public WeaponDefinition[] Weapons => weapons;

    public WeaponDefinition CurrentWeapon =>
        weapons != null && currentIndex >= 0 && currentIndex < weapons.Length
            ? weapons[currentIndex]
            : null;

    public int CurrentIndex => currentIndex;

    public PlayerAnimation.AttackStyle AttackStyle =>
        CurrentWeapon != null ? CurrentWeapon.attackStyle : PlayerAnimation.AttackStyle.OneHanded;

    public float CurrentAttackCooldown =>
        (CurrentWeapon != null ? Mathf.Max(0.1f, CurrentWeapon.attackCooldown) : 0.55f) /
        Mathf.Max(0.1f, UpgradeSystem.AttackSpeedMultiplier);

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
    /// </summary>
    public bool CanSelectWeapon
    {
        get
        {
            if (GameTime.IsPaused) return false;

            WaveManager waves = WaveManager.Instance;
            if (waves == null) return true;
            if (waves.CurrentWave <= 0) return true;
            return waves.IsWeaponSwapWindow;
        }
    }

    public bool IsMilestoneSwap =>
        WaveManager.Instance != null && WaveManager.Instance.IsWeaponSwapWindow;

    /// <summary>Урон оружия с учётом улучшений — для HUD.</summary>
    public float GetEffectiveDamage(int index)
    {
        if (weapons == null || index < 0 || index >= weapons.Length || weapons[index] == null) return 0f;
        return weapons[index].damage * UpgradeSystem.DamageMultiplier;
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
        return weapons[index].maxTargets;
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

        if (Input.GetKeyDown(KeyCode.F1)) SelectWeapon(0);
        else if (Input.GetKeyDown(KeyCode.F2)) SelectWeapon(1);
        else if (Input.GetKeyDown(KeyCode.F3)) SelectWeapon(2);
        else if (Input.GetKeyDown(KeyCode.F4)) SelectWeapon(3);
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

    private void ApplyWeapon(int index, bool force)
    {
        if (weapons == null || index < 0 || index >= weapons.Length) return;

        WeaponDefinition definition = weapons[index];
        if (definition == null || definition.modelPrefab == null)
        {
            Debug.LogWarning("[WeaponSystem] У оружия " + index + " не назначен префаб модели.");
            return;
        }

        // Зону урона вынимаем из старой модели до её уничтожения
        if (meleeWeapon != null)
        {
            meleeWeapon.transform.SetParent(transform, false);
        }

        Transform socket = weaponSocket != null ? weaponSocket : transform;

        if (currentModel != null)
        {
            Destroy(currentModel);
            currentModel = null;
        }

        // Страховка от «залипших» моделей: удаляем все дочерние объекты оружия.
        DestroyStaleWeaponModels(socket);

        currentModel = Instantiate(definition.modelPrefab, socket);
        currentModel.name = "Weapon_" + definition.displayName;
        currentModel.transform.localPosition = definition.gripLocalPosition;
        currentModel.transform.localRotation =
            Quaternion.Euler(definition.gripLocalEuler) * Quaternion.Euler(0f, definition.gripRoll, 0f);
        currentModel.transform.localScale = definition.gripLocalScale;

        SetLayerRecursively(currentModel, gameObject.layer);

        currentIndex = index;
        savedIndex = index;

        // У каждого оружия свой набор клипов Combo1/2/3. Override-контроллер
        // сохраняет общий граф состояний, но подменяет анимации.
        if (animator != null)
        {
            RuntimeAnimatorController targetController = definition.animatorOverride != null
                ? definition.animatorOverride
                : baseAnimatorController;

            if (targetController != null && animator.runtimeAnimatorController != targetController)
            {
                animator.runtimeAnimatorController = targetController;
            }

            if (playerAnimation != null) playerAnimation.RefreshAnimator();
        }

        Debug.Log($"[WeaponSystem] Выбрано оружие: {definition.displayName}");

        if (meleeWeapon != null)
        {
            meleeWeapon.transform.SetParent(currentModel.transform, false);
            meleeWeapon.transform.localPosition = Vector3.zero;
            meleeWeapon.transform.localRotation = Quaternion.identity;
            meleeWeapon.transform.localScale = Vector3.one;

            meleeWeapon.damage = definition.damage * UpgradeSystem.DamageMultiplier;
            meleeWeapon.hitRadius = definition.hitRadius * UpgradeSystem.HitRadiusMultiplier;
            meleeWeapon.attackArc = definition.attackArc;
            meleeWeapon.damageType = definition.damageType;
            meleeWeapon.maxTargets = definition.maxTargets;
            meleeWeapon.spinAttack = definition.spinAttack;

            BoxCollider box = meleeWeapon.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.isTrigger = true;
                box.center = Vector3.zero;
                box.size = new Vector3(0.7f, 1.87f, 0.7f);
            }

            meleeWeapon.RefreshTrail();
        }

        WeaponChanged?.Invoke(index);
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
