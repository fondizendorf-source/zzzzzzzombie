using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Управление игроком: движение относительно камеры от третьего лица,
/// бег на Shift, атака по ЛКМ в сторону камеры. На ПК герой разворачивается
/// по направлению движения, на телефоне всегда смотрит в сторону камеры,
/// чтобы можно было бить и стрелять вперёд на бегу назад или боком.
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
    private float bowCooldown = 0.72f;
    private bool mobileAttackHeldLastFrame;
    private bool attackFacingLocked;
    private float attackFacingLockUntil;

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
        // На телефоне курсор не захватывается: обзор вращается пальцем.
        if (MobileBuild.IsMobile) UnlockCursor();
        else LockCursor();
        canMove = true;

        // ПРИНУДИТЕЛЬНОЕ ВКЛЮЧЕНИЕ СИМУЛЯЦИИ ФИЗИКИ (Фикс бага Unity 6 со сквозными зомби)
        Physics.simulationMode = SimulationMode.FixedUpdate;
    }

    void Update()
    {
        UpdateCursorMode();

        bool pointerOverUI = !MobileBuild.IsMobile && EventSystem.current != null &&
                             EventSystem.current.IsPointerOverGameObject();
        bool bowSelected = IsBowSelected();
        bool attackHeld = MobileBuild.IsMobile
            ? MobileInput.AttackHeld
            : Input.GetMouseButton(0) && !pointerOverUI;
        bool attackPressed = MobileBuild.IsMobile
            ? attackHeld && !mobileAttackHeldLastFrame
            : Input.GetMouseButtonDown(0) && !pointerOverUI;
        bool attackReleased = MobileBuild.IsMobile
            ? !attackHeld && mobileAttackHeldLastFrame
            : Input.GetMouseButtonUp(0);

        if (MobileBuild.IsMobile) mobileAttackHeldLastFrame = attackHeld;

        if (GameTime.IsPaused || IsDead || BuildRadialMenu.IsOpen || BuildRadialMenu.ClosedThisFrame || UpgradeUI.IsOpen)
        {
            CancelBowDraw();
            return;
        }

        // Во время расстановки постройки ЛКМ занята установкой, а не ударом
        if (BuildManager.Instance != null && BuildManager.Instance.IsPlacing)
        {
            CancelBowDraw();
            return;
        }

        if (bowSelected)
        {
            // Лук: нажатие только натягивает тетиву, выстрел — в момент отпускания.
            if (attackPressed && canMove && Time.time >= nextAttackTime)
            {
                FaceCameraForward();
                attackFacingLocked = true;
                attackFacingLockUntil = Time.time + 1.4f;
                BeginAttack();
            }

            if (attackReleased)
            {
                ReleaseBow();
            }

            return;
        }

        // Нельзя начать новый удар, пока не закончился предыдущий
        if (!canMove) return;

        if (Time.time < nextAttackTime) return;

        if (MobileBuild.IsMobile)
        {
            if (MobileInput.AttackHeld)
            {
                // Удар направлен туда, куда смотрит камера.
                FaceCameraForward();
                attackFacingLocked = true;
                attackFacingLockUntil = Time.time + 1.1f;
                BeginAttack();
            }
        }
        else if (Input.GetMouseButtonDown(0))
        {
            // Удар направлен туда, куда смотрит камера.
            FaceCameraForward();
            attackFacingLocked = true;
            attackFacingLockUntil = Time.time + 1.1f;
            BeginAttack();
        }
    }

    private bool IsBowSelected()
    {
        if (meleeWeapon != null && meleeWeapon.ranged) return true;

        return weaponSystem != null &&
               weaponSystem.AttackStyle == PlayerAnimation.AttackStyle.Bow;
    }

    private void ReleaseBow()
    {
        if (meleeWeapon == null || !meleeWeapon.IsRangedDrawActive) return;

        meleeWeapon.ReleaseRangedAttack();
        attackFacingLocked = false;
        nextAttackTime = Time.time + Mathf.Max(0.1f, bowCooldown);
    }

    private void CancelBowDraw()
    {
        if (meleeWeapon != null && meleeWeapon.IsRangedDrawActive)
        {
            meleeWeapon.CancelRangedAttack();
            attackFacingLocked = false;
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

            // Вторая зона готовится по тому же шагу комбо, чтобы обе руки
            // нанесли одинаковый урон и суммарно получилось ровно x2.
            MeleeWeapon offhand = weaponSystem.OffhandMeleeWeapon;
            if (offhand != null)
            {
                offhand.PrepareAttack(step, stepIndex, finisher,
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

        bool bowAttack = style == PlayerAnimation.AttackStyle.Bow ||
                         (meleeWeapon != null && meleeWeapon.ranged);

        // Натяжение и отпускание тетивы занимают больше времени, чем клип удара.
        float attackDelay = bowAttack ? Mathf.Max(0.72f, cooldown) : cooldown;
        if (bowAttack) bowCooldown = Mathf.Max(0.72f, cooldown);
        nextAttackTime = Time.time + Mathf.Max(0.1f, attackDelay);

        if (bowAttack)
        {
            // Лук рисуется процедурно: клипы ближнего боя не запускаем.
            if (meleeWeapon != null) meleeWeapon.BeginRangedAttack();
        }
        else if (playerAnimation != null)
        {
            playerAnimation.TriggerCombo(style, stepIndex, spin, spinDuration);
        }
        else if (animator != null)
        {
            animator.SetTrigger("Attack");
        }

        LanHostRuntime.NotifyLocalAttack(style, stepIndex, spin, spinDuration);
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

        if (GameTime.IsPaused || BuildRadialMenu.IsOpen || BuildRadialMenu.ClosedThisFrame || UpgradeUI.IsOpen)
        {
            UpdateAnimation(0f, false);
            return;
        }

        // На телефоне герой всегда развёрнут туда, куда смотрит камера:
        // отступление и обход зомби не поворачивают его спиной к цели.
        if (MobileBuild.IsMobile)
        {
            FaceCameraForwardSmooth();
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
        bool isMoving;
        bool isRunning;

        if (MobileBuild.IsMobile)
        {
            Vector2 joystick = MobileInput.Move;
            moveX = joystick.x;
            moveZ = joystick.y;
            isMoving = joystick.sqrMagnitude > 0.0001f;
            isRunning = isMoving && MobileInput.Run;
        }
        else
        {
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) moveZ = 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) moveZ = -1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) moveX = 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) moveX = -1f;

            isMoving = moveX != 0f || moveZ != 0f;
            isRunning = isMoving && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        }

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

        if (attackFacingLocked && Time.time >= attackFacingLockUntil)
            attackFacingLocked = false;

        // На телефоне герой уже постоянно развёрнут к камере (FaceCameraForwardSmooth),
        // на ПК — разворот по движению, кроме короткой фиксации лица на ударе.
        if (!MobileBuild.IsMobile && !attackFacingLocked)
        {
            RotateTowardsMovement(moveDirection, isMoving);
        }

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

    /// <summary>
    /// Плавно доворачивает персонажа в сторону камеры по горизонтали.
    /// На телефоне вызывается каждый физический кадр, поэтому герой не
    /// отворачивается от цели при движении назад или боком.
    /// </summary>
    void FaceCameraForwardSmooth()
    {
        if (mainCamera == null) return;

        Vector3 forward = mainCamera.transform.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f) return;

        Quaternion targetRotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        float t = 1f - Mathf.Exp(-24f * Time.fixedDeltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);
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
        // На телефоне нет мыши и pointer lock: обзор вращается касанием.
        if (MobileBuild.IsMobile)
        {
            if (Cursor.lockState != CursorLockMode.None) UnlockCursor();
            return;
        }

        bool placing = BuildManager.Instance != null && BuildManager.Instance.IsPlacing;
        bool buildMenu = BuildRadialMenu.IsOpen || BuildRadialMenu.ClosedThisFrame;
        bool modal = GameTime.IsPaused || UpgradeUI.IsOpen || buildMenu;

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

        // У лука выстрел привязан к отпусканию кнопки, а не к клипу удара.
        if (meleeWeapon != null && !meleeWeapon.ranged) meleeWeapon.StartAttackWindow();

        if (weaponSystem != null)
        {
            MeleeWeapon offhand = weaponSystem.OffhandMeleeWeapon;
            if (offhand != null && !offhand.ranged) offhand.StartAttackWindow();
        }
    }

    public void AnimationEvent_EndAttack()
    {
        canMove = true;
        attackFacingLocked = false;

        if (meleeWeapon != null && !meleeWeapon.ranged) meleeWeapon.EndAttackWindow();

        if (weaponSystem != null)
        {
            MeleeWeapon offhand = weaponSystem.OffhandMeleeWeapon;
            if (offhand != null && !offhand.ranged) offhand.EndAttackWindow();
        }
    }
}
