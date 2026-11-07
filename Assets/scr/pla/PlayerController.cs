using UnityEngine;

/// <summary>
/// Управление игроком: движение относительно камеры от третьего лица,
/// бег на Shift, разворот по направлению движения, атака по ЛКМ в сторону камеры.
/// Стиль и скорость удара берутся из WeaponSystem.
/// </summary>
public class PlayerController : MonoBehaviour
{
    [Header("Настройки движения")]
    public float moveSpeed = 6f;
    [Tooltip("Во сколько раз быстрее игрок бежит с зажатым Shift")]
    public float runMultiplier = 1.65f;

    [Header("Настройки атаки")]
    [Tooltip("Резервный интервал между ударами, если у оружия он не задан")]
    public float attackCooldown = 0.55f;

    [Header("Прямая ссылка на оружие")]
    [Tooltip("ПЕРЕТАЩИТЕ СЮДА ОБЪЕКТ ЗОНЫ УРОНА ИЗ ИЕРАРХИИ ПЕРСОНАЖА!")]
    public MeleeWeapon meleeWeapon;

    private Rigidbody rb;
    private Camera mainCamera;
    private Animator animator;
    private PlayerAnimation playerAnimation;
    private PlayerHealth playerHealth;
    private WeaponSystem weaponSystem;

    private bool canMove = true;
    private float nextAttackTime;
    private float attackLockUntil;

    private int comboStepIndex;
    private float lastComboAttackTime = -999f;

    private static readonly int RunningHash = Animator.StringToHash("IsRunning");

    public bool IsDead => playerHealth != null && playerHealth.IsDead;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        mainCamera = Camera.main;

        // Аниматор живёт на дочерней модели персонажа
        animator = GetComponentInChildren<Animator>();
        playerAnimation = GetComponent<PlayerAnimation>();
        if (playerAnimation == null)
        {
            playerAnimation = gameObject.AddComponent<PlayerAnimation>();
        }
        playerAnimation.RefreshAnimator();

        playerHealth = GetComponent<PlayerHealth>();
        weaponSystem = GetComponent<WeaponSystem>();
        if (weaponSystem == null) weaponSystem = GetComponentInChildren<WeaponSystem>(true);
        if (weaponSystem != null) weaponSystem.WeaponChanged += OnWeaponChanged;

        // Камера от третьего лица: в бою курсор захвачен и вращает обзор.
        // В режиме строительства PlayerController сам отпустит курсор.
        LockCursor();
        canMove = true;

        // ПРИНУДИТЕЛЬНОЕ ВКЛЮЧЕНИЕ СИМУЛЯЦИИ ФИЗИКИ (Фикс бага Unity 6 со сквозными зомби)
        Physics.simulationMode = SimulationMode.FixedUpdate;
    }

    void Update()
    {
        UpdateCursorMode();

        if (GameTime.IsPaused) return;
        if (IsDead) return;

        // Во время расстановки постройки ЛКМ занята установкой, а не ударом
        if (BuildManager.Instance != null && BuildManager.Instance.IsPlacing) return;

        // Нельзя начать новый удар, пока не закончился предыдущий
        if (!canMove) return;

        if (Time.time < nextAttackTime) return;

        if (Input.GetMouseButtonDown(0))
        {
            // Удар направлен туда, куда смотрит камера.
            FaceCameraForward();
            BeginAttack();
        }
    }

    /// <summary>
    /// Начинает следующий удар. Клик внутри окна комбо продолжает связку
    /// (не больше трёх шагов), иначе комбо начинается заново.
    /// </summary>
    private void BeginAttack()
    {
        int stepIndex = 0;
        float cooldown = attackCooldown;
        bool spin = false;
        float spinDuration = 0.65f;
        PlayerAnimation.AttackStyle style = PlayerAnimation.AttackStyle.OneHanded;

        if (weaponSystem != null)
        {
            if (Time.time - lastComboAttackTime <= weaponSystem.ComboResetWindow)
            {
                stepIndex = (comboStepIndex + 1) % weaponSystem.ComboLength;
            }

            WeaponComboStep step = weaponSystem.GetComboStep(stepIndex);
            bool finisher = weaponSystem.IsFinisherStep(stepIndex);

            cooldown = weaponSystem.GetStepCooldown(stepIndex);
            spin = weaponSystem.ShouldSpin(stepIndex);
            spinDuration = weaponSystem.CurrentSpinDuration;
            style = weaponSystem.AttackStyle;

            if (meleeWeapon != null)
            {
                meleeWeapon.PrepareAttack(step, stepIndex, finisher,
                    weaponSystem.CurrentFinisherDamageMultiplier,
                    weaponSystem.CurrentArmorPierce,
                    weaponSystem.CurrentShieldPierce);
            }
        }
        else if (meleeWeapon != null)
        {
            meleeWeapon.PrepareAttack(null, 0, false, 1f, 0f, 0f);
        }

        comboStepIndex = stepIndex;
        lastComboAttackTime = Time.time;
        nextAttackTime = Time.time + Mathf.Max(0.1f, cooldown);

        if (playerAnimation != null)
        {
            playerAnimation.TriggerCombo(style, stepIndex, spin, spinDuration);
        }
        else if (animator != null)
        {
            animator.SetTrigger("Attack");
        }
    }

    /// <summary>Сбрасывает связку — например, после смены оружия.</summary>
    public void ResetCombo()
    {
        comboStepIndex = 0;
        lastComboAttackTime = -999f;
    }

    private void OnWeaponChanged(int index)
    {
        ResetCombo();
    }

    private void OnDestroy()
    {
        if (weaponSystem != null) weaponSystem.WeaponChanged -= OnWeaponChanged;
    }

    void FixedUpdate()
    {
        if (mainCamera == null || IsDead) return;

        if (GameTime.IsPaused)
        {
            UpdateAnimation(0f, false);
            return;
        }

        // Страховка: если событие конца атаки не пришло (например, зомби прервал), не залипаем
        if (!canMove && Time.time > attackLockUntil)
        {
            canMove = true;
        }

        if (!canMove)
        {
            UpdateAnimation(0f, false);
            return;
        }

        float moveX = 0f;
        float moveZ = 0f;

        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) moveZ = 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) moveZ = -1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) moveX = 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) moveX = -1f;

        bool isMoving = moveX != 0f || moveZ != 0f;
        bool isRunning = isMoving && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));

        Vector3 camForward = mainCamera.transform.forward;
        Vector3 camRight = mainCamera.transform.right;
        camForward.y = 0f;
        camRight.y = 0f;
        camForward.Normalize();
        camRight.Normalize();

        Vector3 moveDirection = (camForward * moveZ + camRight * moveX).normalized;

        if (isMoving)
        {
            // Жёсткий барьер: не даём пройти сквозь зомби, если PhysX подвис
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer != -1)
            {
                int enemyLayerMask = 1 << enemyLayer;
                if (Physics.Raycast(transform.position + Vector3.up * 0.5f, moveDirection, out RaycastHit hit, 0.8f, enemyLayerMask))
                {
                    moveDirection = Vector3.zero;
                }
            }

            if (moveDirection != Vector3.zero)
            {
                float speed = isRunning ? moveSpeed * runMultiplier : moveSpeed;
                speed *= Mathf.Max(0.2f, UpgradeSystem.MoveSpeedMultiplier);
                transform.position += moveDirection * speed * Time.fixedDeltaTime;
            }
        }

        RotateTowardsMovement(moveDirection, isMoving);

        float speed01 = isMoving ? (isRunning ? 1f : 0.5f) : 0f;
        UpdateAnimation(speed01, isRunning);
    }

    /// <summary>Персонаж разворачивается в сторону движения (камера задаёт направление).</summary>
    void RotateTowardsMovement(Vector3 moveDirection, bool isMoving)
    {
        if (!isMoving || moveDirection.sqrMagnitude < 0.0001f) return;

        Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
        float t = 1f - Mathf.Exp(-18f * Time.fixedDeltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);
    }

    /// <summary>Перед ударом разворачивает персонажа по направлению камеры.</summary>
    void FaceCameraForward()
    {
        if (mainCamera == null) return;

        Vector3 forward = mainCamera.transform.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f) return;

        transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    void UpdateAnimation(float speed01, bool running)
    {
        if (playerAnimation != null)
        {
            playerAnimation.SetMovement(speed01, running);
            return;
        }

        // Запасной вариант, если компонент не добавился
        if (animator != null)
        {
            animator.SetFloat("Speed", speed01);
            animator.SetBool(RunningHash, running);
        }
    }

    /// <summary>Курсор свободен в паузе, строительстве и на экране смерти.</summary>
    private void UpdateCursorMode()
    {
        bool placing = BuildManager.Instance != null && BuildManager.Instance.IsPlacing;
        bool modal = GameTime.IsPaused;

        if (!IsDead && !placing && !modal)
        {
            if (Cursor.lockState != CursorLockMode.Locked) LockCursor();
        }
        else if (Cursor.lockState != CursorLockMode.None)
        {
            UnlockCursor();
        }
    }

    public void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // --- МОСТЫ ДЛЯ ПОЛУЧЕНИЯ СИГНАЛОВ ОТ АНИМАЦИИ УДАРОВ ---

    public void AnimationEvent_StartAttack()
    {
        canMove = false;
        attackLockUntil = Time.time + 2.2f;

        if (meleeWeapon != null) meleeWeapon.StartAttackWindow();
    }

    public void AnimationEvent_EndAttack()
    {
        canMove = true;

        if (meleeWeapon != null) meleeWeapon.EndAttackWindow();
    }
}
