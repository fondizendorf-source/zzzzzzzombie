using UnityEngine;

public class NewPlayerController : MonoBehaviour
{
    [Header("Настройки движения")]
    public float moveSpeed = 7f;

    private Rigidbody rb;
    private Camera mainCamera;
    private Animator animator;
    private bool canMove = true; 

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        mainCamera = Camera.main;
        animator = GetComponentInChildren<Animator>();

        // Освобождаем курсор для грядок и интерфейса
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void FixedUpdate()
    {
        if (mainCamera == null) return;

        // Если идет атака — стоим на месте
        if (!canMove)
        {
            UpdateAnimation(0f, 0f);
            return;
        }

        // Прямой опрос кнопок клавиатуры (работает всегда)
        float moveX = 0f;
        float moveZ = 0f;

        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) moveZ = 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) moveZ = -1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) moveX = 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) moveX = -1f;

        // Расчет направления движения относительно камеры
        Vector3 camForward = mainCamera.transform.forward;
        Vector3 camRight = mainCamera.transform.right;
        camForward.y = 0f;
        camRight.y = 0f;
        camForward.Normalize();
        camRight.Normalize();

        Vector3 moveDirection = (camForward * moveZ + camRight * moveX).normalized;

        // НЕУБИВАЕМОЕ ПЕРЕМЕЩЕНИЕ: Двигаем координаты напрямую, обходя баги физического движка
        if (moveX != 0f || moveZ != 0f)
        {
            transform.position += moveDirection * moveSpeed * Time.fixedDeltaTime;
        }

        RotateTowardsMouse();
        UpdateAnimation(moveX, moveZ);
    }

    void RotateTowardsMouse()
    {
        Vector3 mousePos = Input.mousePosition;

        if (float.IsInfinity(mousePos.x) || float.IsNaN(mousePos.x) ||
            float.IsInfinity(mousePos.y) || float.IsNaN(mousePos.y)) return;

        Ray ray = mainCamera.ScreenPointToRay(mousePos);
        Plane groundPlane = new Plane(Vector3.up, new Vector3(0, transform.position.y, 0));
        float rayDistance;

        if (groundPlane.Raycast(ray, out rayDistance))
        {
            Vector3 pointToLook = ray.GetPoint(rayDistance);
            Vector3 lookDirection = pointToLook - transform.position;
            lookDirection.y = 0f; 

            if (lookDirection.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(lookDirection);
                
                // Если физика выключена, MoveRotation может не работать — плавно вращаем сам трансформ
                transform.rotation = targetRotation;
            }
        }
    }

    void UpdateAnimation(float x, float z)
    {
        if (animator == null) return;
        bool isRunning = (x != 0f || z != 0f);
        animator.SetBool("IsRunning", isRunning);
    }

    public void SetMovementState(bool state)
    {
        canMove = state;
    }
        // --- МОСТ МЕЖДУ АНИМАЦИЕЙ И МЕЧОМ (Animation Events) ---

    /// <summary>
    /// Вызывается автоматически анимацией в начале взмаха
    /// </summary>
    public void AnimationEvent_StartAttack()
    {
        // Ищем скрипт меча в руках персонажа и включаем боевое окно
        var meleeWeapon = transform.root.GetComponentInChildren<MeleeWeapon>();
        if (meleeWeapon != null) 
        {
            meleeWeapon.StartAttackWindow();
        }
    }

    /// <summary>
    /// Вызывается автоматически анимацией в конце взмаха
    /// </summary>
    public void AnimationEvent_EndAttack()
    {
        // Ищем скрипт меча в руках персонажа и выключаем боевое окно
        var meleeWeapon = transform.root.GetComponentInChildren<MeleeWeapon>();
        if (meleeWeapon != null) 
        {
            meleeWeapon.EndAttackWindow();
        }
    }

}
