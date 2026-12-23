using UnityEngine;

/// <summary>
/// Классическая камера от третьего лица.
/// Стоит за спиной персонажа, вращается мышью (курсор захвачен),
/// приближается колесом и не проваливается сквозь стены и постройки.
/// Пока игрок строит (курсор свободен), вращение камеры приостанавливается.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    [Header("Цель")]
    [SerializeField] private Transform target;

    [Header("Дистанция и высота")]
    [Tooltip("Желаемое расстояние от камеры до персонажа")]
    [SerializeField] private float distance = 4.2f;
    [SerializeField] private float minDistance = 1.8f;
    [SerializeField] private float maxDistance = 7.5f;
    [Tooltip("Высота точки, вокруг которой вращается камера")]
    [SerializeField] private float pivotHeight = 1.55f;
    [Tooltip("Смещение камеры за правое плечо")]
    [SerializeField] private float shoulderOffset = 0.45f;
    [SerializeField] private float zoomStep = 0.55f;

    [Header("Обзор мышью")]
    [SerializeField] private float mouseSensitivity = 2.8f;
    [SerializeField] private float startPitch = 14f;
    [SerializeField] private float minPitch = -12f;
    [SerializeField] private float maxPitch = 62f;
    [Tooltip("Пауза вращения, пока открыт режим строительства")]
    [SerializeField] private bool pauseLookWhilePlacing = true;

    [Header("Столкновения")]
    [Tooltip("Радиус сферы камеры для проверки стен")]
    [SerializeField] private float collisionRadius = 0.28f;
    [SerializeField] private float minCollisionDistance = 0.35f;
    [Tooltip("Слои, сквозь которые камера не должна проходить")]
    [SerializeField] private LayerMask collisionMask = ~0;

    [Header("Тряска камеры")]
    [Tooltip("Насколько быстро затухает тряска")]
    [SerializeField] private float shakeDecay = 3.2f;
    [Tooltip("Максимальное смещение камеры при тряске")]
    [SerializeField] private float shakeMaxOffset = 0.22f;
    [Tooltip("Максимальный доворот камеры при тряске, градусы")]
    [SerializeField] private float shakeMaxAngle = 3.5f;

    private float yaw;
    private float pitch;
    private float currentDistance;
    private bool initialized;
    private bool collisionActive;
    private float shakeTrauma;

    public float Yaw => yaw;
    public float Pitch => pitch;
    public float CurrentDistance => currentDistance;
    public float RequestedDistance => distance;
    public bool IsObstructed => collisionActive;
    public Transform Target => target;

    /// <summary>Чувствительность мыши (настраивается в меню паузы).</summary>
    public float MouseSensitivity
    {
        get => mouseSensitivity;
        set => mouseSensitivity = Mathf.Clamp(value, 0.3f, 10f);
    }

    private void Awake()
    {
        mouseSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", mouseSensitivity);
        BuildCollisionMask();
    }

    private void Start()
    {
        SnapToTarget();
    }

    private void OnValidate()
    {
        distance = Mathf.Max(minDistance + 0.4f, distance);
        minDistance = Mathf.Max(1f, minDistance);
        maxDistance = Mathf.Max(distance, maxDistance);
        minPitch = Mathf.Clamp(minPitch, -80f, 10f);
        maxPitch = Mathf.Clamp(maxPitch, minPitch + 5f, 85f);
        collisionRadius = Mathf.Max(0.05f, collisionRadius);
    }

    /// <summary>Мгновенно ставит камеру за спину цели (старт, возрождение).</summary>
    public void SnapToTarget()
    {
        if (target == null) return;

        yaw = target.eulerAngles.y;
        pitch = Mathf.Clamp(startPitch, minPitch, maxPitch);
        distance = Mathf.Clamp(distance, minDistance, maxDistance);

        Vector3 pivot = GetPivot();
        currentDistance = distance;
        transform.position = pivot - GetOrbitRotation() * Vector3.forward * distance;
        ApplyInstantLook(pivot);
        collisionActive = false;
        shakeTrauma = 0f;
        initialized = true;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        if (!initialized)
        {
            SnapToTarget();
            return;
        }

        if (MobileBuild.IsMobile)
        {
            Vector2 touchLook = MobileInput.ConsumeLook();
            if (CanLookNowMobile())
            {
                yaw += touchLook.x;
                pitch -= touchLook.y;
            }
        }
        else if (CanLookNow())
        {
            ReadMouseLook();
        }

        distance = Mathf.Clamp(distance, minDistance, maxDistance);
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        yaw = Mathf.Repeat(yaw, 360f);

        Vector3 pivot = GetPivot();
        Quaternion orbit = GetOrbitRotation();
        Vector3 desired = pivot + orbit * new Vector3(0f, 0f, -distance);

        transform.position = ResolveCameraCollision(pivot, desired);
        currentDistance = Vector3.Distance(pivot, transform.position);

        ApplyInstantLook(pivot);
        ApplyShake();
    }

    private void ReadMouseLook()
    {
        float mouseX = Input.GetAxisRaw("Mouse X");
        float mouseY = Input.GetAxisRaw("Mouse Y");

        if (!float.IsNaN(mouseX) && !float.IsInfinity(mouseX)) yaw += mouseX * mouseSensitivity;
        if (!float.IsNaN(mouseY) && !float.IsInfinity(mouseY)) pitch -= mouseY * mouseSensitivity;

        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            distance = Mathf.Clamp(distance - scroll * zoomStep, minDistance, maxDistance);
        }
    }

    private bool CanLookNow()
    {
        if (Time.timeScale <= 0.0001f) return false;
        if (GameTime.IsPaused) return false;
        if (BuildRadialMenu.IsOpen || UpgradeUI.IsOpen) return false;
        if (Cursor.lockState != CursorLockMode.Locked) return false;
        if (pauseLookWhilePlacing && BuildManager.Instance != null && BuildManager.Instance.IsPlacing) return false;
        return true;
    }

    private bool CanLookNowMobile()
    {
        if (Time.timeScale <= 0.0001f) return false;
        if (GameTime.IsPaused) return false;
        if (BuildRadialMenu.IsOpen || UpgradeUI.IsOpen) return false;
        if (pauseLookWhilePlacing && BuildManager.Instance != null && BuildManager.Instance.IsPlacing) return false;
        return true;
    }

    /// <summary>Добавляет тряску камеры: 0 — нет, 1 — максимум.</summary>
    public void AddShake(float amount)
    {
        shakeTrauma = Mathf.Clamp01(shakeTrauma + Mathf.Clamp01(amount));
    }

    private void ApplyShake()
    {
        if (shakeTrauma <= 0f) return;

        shakeTrauma = Mathf.Max(0f, shakeTrauma - shakeDecay * Time.unscaledDeltaTime);
        if (shakeTrauma <= 0f || GameTime.IsPaused) return;

        float strength = shakeTrauma * shakeTrauma;
        float sampleTime = Time.unscaledTime * 26f;

        float offsetX = (Mathf.PerlinNoise(sampleTime, 0.37f) - 0.5f) * 2f;
        float offsetY = (Mathf.PerlinNoise(0.71f, sampleTime) - 0.5f) * 2f;

        transform.position += transform.right * (offsetX * shakeMaxOffset * strength);
        transform.position += transform.up * (offsetY * shakeMaxOffset * strength);

        transform.rotation *= Quaternion.Euler(
            offsetY * shakeMaxAngle * strength,
            offsetX * shakeMaxAngle * strength,
            offsetX * shakeMaxAngle * 0.5f * strength);
    }

    private Vector3 GetPivot()
    {
        Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        return target.position + Vector3.up * pivotHeight + right * shoulderOffset;
    }

    private Quaternion GetOrbitRotation()
    {
        return Quaternion.Euler(pitch, yaw, 0f);
    }

    private void ApplyInstantLook(Vector3 pivot)
    {
        Vector3 lookDirection = pivot - transform.position;
        if (lookDirection.sqrMagnitude < 0.0001f) return;

        transform.rotation = Quaternion.LookRotation(lookDirection, Vector3.up);
    }

    private Vector3 ResolveCameraCollision(Vector3 pivot, Vector3 desired)
    {
        Vector3 direction = desired - pivot;
        float desiredDistance = direction.magnitude;
        collisionActive = false;

        if (desiredDistance < 0.001f) return desired;

        direction /= desiredDistance;

        if (Physics.SphereCast(
                pivot,
                collisionRadius,
                direction,
                out RaycastHit hit,
                desiredDistance,
                collisionMask,
                QueryTriggerInteraction.Ignore))
        {
            collisionActive = true;
            float safeDistance = Mathf.Max(minCollisionDistance, hit.distance - 0.06f);
            return pivot + direction * Mathf.Min(safeDistance, desiredDistance);
        }

        return desired;
    }

    private void BuildCollisionMask()
    {
        // Начинаем со стандартных слоёв (без Ignore Raycast) и убираем всё,
        // что не должно отталкивать камеру: игрока, зомби, рэгдолл и UI.
        collisionMask = Physics.DefaultRaycastLayers;

        RemoveLayerFromMask("Player");
        RemoveLayerFromMask("Enemy");
        RemoveLayerFromMask("Ragdoll");
        RemoveLayerFromMask("UI");
        RemoveLayerFromMask("Ignore Raycast");
    }

    private void RemoveLayerFromMask(string layerName)
    {
        int layer = LayerMask.NameToLayer(layerName);
        if (layer >= 0) collisionMask &= ~(1 << layer);
    }

    // ==========================================================
    // Тестовые хуки (используются только автоматическими проверками)
    // ==========================================================

    /// <summary>Поворачивает камеру на заданные углы без участия мыши.</summary>
    public void AddOrbitForTests(float yawDelta, float pitchDelta)
    {
        yaw = Mathf.Repeat(yaw + yawDelta, 360f);
        pitch = Mathf.Clamp(pitch + pitchDelta, minPitch, maxPitch);
    }

    /// <summary>Задаёт желаемую дистанцию камеры.</summary>
    public void SetDistanceForTests(float value)
    {
        distance = Mathf.Clamp(value, minDistance, maxDistance);
    }
}
