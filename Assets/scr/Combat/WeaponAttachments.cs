using UnityEngine;

/// <summary>
/// Держит лук вертикально, натягивает тетиву и ведёт руки в позу стрелка.
/// Ориентация костей у разных моделей отличается, поэтому лук и руки
/// стабилизируются в LateUpdate, уже после работы Animator.
/// </summary>
public class ProceduralBowAim : MonoBehaviour
{
    private const float RestNockZ = -0.025f;
    private const float ZoomDegrees = 14f;

    private Transform hand;
    private Transform playerRoot;
    private Vector3 worldOffset;

    private Transform leftUpperArm;
    private Transform leftLowerArm;
    private Transform rightUpperArm;
    private Transform rightLowerArm;
    private Transform rightHand;
    private Transform head;

    private LineRenderer bowString;
    private Transform nockedArrow;

    private Camera aimCamera;
    private float baseFov;
    private float currentFov;
    private float zoomVelocity;
    private bool zoomActive;

    private bool drawing;
    private float stringDraw;
    private float stringVelocity;
    private float handDraw;
    private float poseWeight;
    private float poseVelocity;

    public void Init(Transform handTransform, Transform root, Vector3 offset,
        Animator humanoidAnimator = null)
    {
        hand = handTransform;
        playerRoot = root;
        worldOffset = offset;

        if (humanoidAnimator != null)
        {
            leftUpperArm = humanoidAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLowerArm = humanoidAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            rightUpperArm = humanoidAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightLowerArm = humanoidAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand = humanoidAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            head = humanoidAnimator.GetBoneTransform(HumanBodyBones.Head);
        }

        Transform stringTransform = transform.Find("BowString");
        if (stringTransform != null)
        {
            bowString = stringTransform.GetComponent<LineRenderer>();
        }

        nockedArrow = transform.Find("NockedArrow");
        if (nockedArrow != null)
        {
            nockedArrow.gameObject.SetActive(false);
        }
    }

    /// <summary>0 — тетива расслаблена, 1 — натянута до щеки.</summary>
    public void SetDraw(float amount)
    {
        amount = Mathf.Clamp01(amount);
        bool wasDrawing = drawing;

        drawing = amount > 0.001f;

        if (!drawing) return;

        if (!wasDrawing)
        {
            handDraw = 0f;
        }

        // Во время натяжения тетива повторяет руку без инерции.
        stringDraw = amount;
        stringVelocity = 0f;
        handDraw = amount;
    }

    /// <summary>Отпускает тетиву: она пружинисто возвращается в покой.</summary>
    public void ReleaseString()
    {
        drawing = false;
        stringVelocity = 0f;
    }

    /// <summary>Мгновенно сбрасывает натяжение, например при смене оружия.</summary>
    public void CancelDraw()
    {
        drawing = false;
        stringDraw = 0f;
        stringVelocity = 0f;
        handDraw = 0f;
    }

    private void LateUpdate()
    {
        if (playerRoot == null) return;

        float dt = Mathf.Min(Time.deltaTime, 0.033f);
        UpdateString(dt);
        UpdatePose(dt);
        UpdateCamera(dt);
    }

    private void OnDisable()
    {
        if (zoomActive && aimCamera != null)
        {
            aimCamera.fieldOfView = baseFov;
            zoomActive = false;
        }
    }

    private void UpdateString(float dt)
    {
        if (!drawing)
        {
            // Пружина с лёгким перелётом — тетива «щёлкает» после выстрела.
            stringVelocity += (0f - stringDraw) * 520f * dt;
            stringVelocity *= Mathf.Exp(-26f * dt);
            stringDraw += stringVelocity * dt;

            if (stringDraw < -0.07f)
            {
                stringDraw = -0.07f;
                stringVelocity = 0f;
            }

            if (Mathf.Abs(stringDraw) < 0.002f && Mathf.Abs(stringVelocity) < 0.02f)
            {
                stringDraw = 0f;
                stringVelocity = 0f;
            }
        }

        float poseTarget = drawing ? 1f : 0f;
        poseWeight = Mathf.SmoothDamp(poseWeight, poseTarget, ref poseVelocity,
            drawing ? 0.06f : 0.12f, Mathf.Infinity, dt);
    }

    private void UpdatePose(float dt)
    {
        Vector3 forward = playerRoot.forward;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        Vector3 up = playerRoot.up;
        Vector3 right = playerRoot.right;

        if (poseWeight > 0.001f && leftUpperArm != null && leftLowerArm != null && hand != null)
        {
            float armLength = ArmLength(leftUpperArm, leftLowerArm, hand);
            float reach = Mathf.Max(0.25f, armLength * 0.92f);

            // Лук выносится вперёд от левого плеча, чуть внутрь к центру.
            Vector3 gripTarget = leftUpperArm.position
                + forward * reach
                + right * 0.06f
                - up * 0.02f;

            Vector3 handTarget = gripTarget - playerRoot.rotation * worldOffset;
            Vector3 pole = -right * 0.55f - up * 0.45f;

            SolveArm(leftUpperArm, leftLowerArm, hand, handTarget, pole, poseWeight);
        }

        Vector3 basePosition = hand != null ? hand.position : playerRoot.position;
        transform.position = basePosition + playerRoot.rotation * worldOffset;

        // Лёгкий наклон лука: тетива проходит сбоку от лица, а не через
        // смотровую щель шлема.
        Quaternion aimRotation = Quaternion.LookRotation(forward, up);
        transform.rotation = aimRotation * Quaternion.Euler(0f, 0f, -10f);

        Vector3 restNock = new Vector3(0f, 0f, RestNockZ);
        Vector3 fullNock = GetFullDrawNock();

        float stringT = Mathf.Clamp01(stringDraw);
        Vector3 stringNock = Vector3.LerpUnclamped(restNock, fullNock, stringT);

        if (bowString != null)
        {
            bowString.SetPosition(1, stringNock);
        }

        if (nockedArrow != null)
        {
            bool visible = drawing && stringDraw > 0.01f;
            if (nockedArrow.gameObject.activeSelf != visible)
            {
                nockedArrow.gameObject.SetActive(visible);
            }

            if (visible)
            {
                // Стрела сходится от тетивы к полочке, а не висит параллельно луку.
                Vector3 arrowRest = new Vector3(0.07f, 0.10f, 0.10f);
                Vector3 arrowDirection = arrowRest - stringNock;

                if (arrowDirection.sqrMagnitude > 0.0001f)
                {
                    nockedArrow.localRotation =
                        Quaternion.LookRotation(arrowDirection.normalized, Vector3.up);
                }

                nockedArrow.localPosition = stringNock;
            }
        }

        if (poseWeight > 0.001f && rightUpperArm != null && rightLowerArm != null &&
            rightHand != null)
        {
            Vector3 handNock = Vector3.LerpUnclamped(restNock, fullNock,
                Mathf.Clamp01(handDraw));
            Vector3 handTarget = transform.TransformPoint(handNock);
            // Локоть уходит вниз и в сторону: так массивный наплечник
            // остаётся у плеча и не закрывает лицо лучника.
            Vector3 pole = right * 0.85f - up * 0.35f - forward * 0.35f;

            SolveArm(rightUpperArm, rightLowerArm, rightHand, handTarget, pole, poseWeight);
        }
    }

    private Vector3 GetFullDrawNock()
    {
        Vector3 cheek;

        if (head != null)
        {
            // Тянем к правой стороне груди: наплечник не поднимается
            // к лицу, а лук остаётся хорошо читаемым сбоку.
            cheek = head.position + playerRoot.rotation * new Vector3(0.30f, -0.12f, 0.06f);
        }
        else if (rightUpperArm != null)
        {
            cheek = rightUpperArm.position +
                playerRoot.rotation * new Vector3(0.25f, 0.02f, 0.06f);
        }
        else
        {
            return new Vector3(0f, 0f, RestNockZ - 0.42f);
        }

        Vector3 local = transform.InverseTransformPoint(cheek);
        if (local.z > RestNockZ)
        {
            local.z = RestNockZ - 0.42f;
        }

        return local;
    }

    private void UpdateCamera(float dt)
    {
        if (aimCamera == null) aimCamera = Camera.main;
        if (aimCamera == null) return;

        if (!zoomActive && drawing)
        {
            baseFov = aimCamera.fieldOfView;
            currentFov = baseFov;
            zoomVelocity = 0f;
            zoomActive = true;
        }

        if (!zoomActive) return;

        float zoom01 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(stringDraw));
        float targetFov = baseFov - ZoomDegrees * zoom01;

        currentFov = Mathf.SmoothDamp(currentFov, targetFov, ref zoomVelocity,
            0.06f, Mathf.Infinity, dt);
        aimCamera.fieldOfView = currentFov;

        if (!drawing && stringDraw <= 0.001f && Mathf.Abs(currentFov - baseFov) < 0.02f)
        {
            aimCamera.fieldOfView = baseFov;
            zoomActive = false;
        }
    }

    private static float ArmLength(Transform upper, Transform lower, Transform end)
    {
        return Vector3.Distance(upper.position, lower.position) +
               Vector3.Distance(lower.position, end.position);
    }

    /// <summary>Двухзвенная IK: плечо и предплечье доводятся до цели.</summary>
    private static void SolveArm(Transform upper, Transform lower, Transform end,
        Vector3 target, Vector3 poleDirection, float weight)
    {
        if (upper == null || lower == null || end == null) return;

        Quaternion animatedUpper = upper.rotation;
        Quaternion animatedLower = lower.rotation;

        Vector3 shoulder = upper.position;
        Vector3 elbow = lower.position;
        Vector3 wrist = end.position;

        float upperLength = Vector3.Distance(shoulder, elbow);
        float lowerLength = Vector3.Distance(elbow, wrist);
        if (upperLength < 0.001f || lowerLength < 0.001f) return;

        Vector3 toTarget = target - shoulder;
        if (toTarget.sqrMagnitude < 0.0001f) return;

        float distance = Mathf.Clamp(toTarget.magnitude,
            Mathf.Abs(upperLength - lowerLength) + 0.001f,
            upperLength + lowerLength - 0.001f);
        Vector3 direction = toTarget.normalized;

        float along = (upperLength * upperLength - lowerLength * lowerLength +
                       distance * distance) / (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));

        Vector3 pole = Vector3.ProjectOnPlane(poleDirection, direction);
        if (pole.sqrMagnitude < 0.0001f)
        {
            pole = Vector3.ProjectOnPlane(Vector3.up, direction);
        }
        pole.Normalize();

        Vector3 elbowTarget = shoulder + direction * along + pole * height;

        RotateBoneTowards(upper, elbow - shoulder, elbowTarget - shoulder);
        elbow = lower.position;
        wrist = end.position;
        RotateBoneTowards(lower, wrist - elbow, target - elbow);

        Quaternion solvedUpper = upper.rotation;
        Quaternion solvedLower = lower.rotation;

        upper.rotation = Quaternion.Slerp(animatedUpper, solvedUpper, weight);
        lower.rotation = Quaternion.Slerp(animatedLower, solvedLower, weight);
    }

    private static void RotateBoneTowards(Transform bone, Vector3 currentDirection,
        Vector3 targetDirection)
    {
        if (currentDirection.sqrMagnitude < 0.0001f ||
            targetDirection.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Quaternion delta = Quaternion.FromToRotation(currentDirection.normalized,
            targetDirection.normalized);
        bone.rotation = delta * bone.rotation;
    }
}

/// <summary>Колчан на спине: следует за позвоночником и поворотом игрока.</summary>
public class QuiverAttachment : MonoBehaviour
{
    private Transform spine;
    private Transform playerRoot;
    private Vector3 offset;
    private Vector3 euler;

    public void Init(Transform spineTransform, Transform root, Vector3 localOffset, Vector3 localEuler)
    {
        playerRoot = root;
        offset = localOffset;
        euler = localEuler;

        if (spineTransform != null)
        {
            spine = spineTransform;
        }
        else
        {
            spine = root;
            // Если кости позвоночника нет, поднимаем колчан к уровню лопаток.
            offset += new Vector3(0f, 1.25f, 0f);
        }
    }

    private void LateUpdate()
    {
        if (playerRoot == null) return;

        Vector3 basePosition = spine != null ? spine.position : playerRoot.position;
        transform.position = basePosition + playerRoot.rotation * offset;
        transform.rotation = playerRoot.rotation * Quaternion.Euler(euler);
    }
}

/// <summary>
/// Второе оружие для баффа «двойное оружие». Для ближнего боя полностью
/// повторяет основное оружие зеркально относительно плоскости персонажа:
/// позиция берётся от левой кисти плюс зеркальное смещение хвата, поворот —
/// зеркальный поворот основного оружия. Для лука оружие висит в свободной
/// правой руке и ориентируется по корпусу.
/// </summary>
[DefaultExecutionOrder(-40)]
public class DualWieldVisual : MonoBehaviour
{
    [Tooltip("Кисть, в которой держится второе оружие.")]
    public Transform hand;

    [Tooltip("Основная кисть — нужна для смещения хвата.")]
    public Transform rightHand;

    [Tooltip("Корень основного оружия.")]
    public Transform rightWeapon;

    [Tooltip("Корень персонажа: относительно него строится зеркало.")]
    public Transform characterRoot;

    [Tooltip("Зеркалить основное оружие. Для лука выключено.")]
    public bool mirrorWeapon = true;

    [Tooltip("Смещение в локальных осях кисти, если оружие не зеркалится.")]
    public Vector3 localOffset = new Vector3(0f, 0.06f, 0f);

    [Tooltip("Куда смотрит оружие, если оно не зеркалится (лук).")]
    public Transform orientationRoot;
    public Vector3 localEuler = new Vector3(0f, 0f, -28f);

    private void LateUpdate()
    {
        if (hand == null) return;

        if (!mirrorWeapon || rightWeapon == null || rightHand == null || characterRoot == null)
        {
            transform.position = hand.position + hand.rotation * localOffset;

            if (orientationRoot != null)
            {
                transform.rotation = orientationRoot.rotation * Quaternion.Euler(localEuler);
            }
            else
            {
                transform.rotation = hand.rotation;
            }

            return;
        }

        Quaternion rootRotation = characterRoot.rotation;
        Quaternion rootInv = Quaternion.Inverse(rootRotation);

        // Смещение рукояти относительно основной кисти, отражённое по X.
        Vector3 gripOffsetRoot = rootInv * (rightWeapon.position - rightHand.position);
        Vector3 mirroredOffsetRoot = new Vector3(
            -gripOffsetRoot.x, gripOffsetRoot.y, gripOffsetRoot.z);

        transform.position = hand.position + rootRotation * mirroredOffsetRoot;

        // Поворот основного оружия, отражённый через плоскость персонажа.
        Quaternion weaponRootLocal = rootInv * rightWeapon.rotation;
        transform.rotation = rootRotation * Mirror(weaponRootLocal);
    }

    private static Quaternion Mirror(Quaternion q)
    {
        return new Quaternion(q.x, -q.y, -q.z, q.w);
    }
}

/// <summary>Огненное или ледяное свечение на текущем оружии.</summary>
public class WeaponBuffVisual : MonoBehaviour
{
    public enum Element
    {
        Fire,
        Frost
    }

    private Element element;
    private GameObject glowRoot;
    private Light glowLight;
    private float phase;

    public Element CurrentElement => element;

    public void SetElement(Element value)
    {
        if (glowRoot != null && element == value) return;

        element = value;
        Rebuild();
    }

    private void Rebuild()
    {
        if (glowRoot != null) Destroy(glowRoot);

        glowRoot = new GameObject("WeaponBuffGlow");
        glowRoot.transform.SetParent(transform, false);

        Color color = element == Element.Fire
            ? new Color(1f, 0.45f, 0.08f)
            : new Color(0.4f, 0.85f, 1f);

        Material material = ProceduralWeaponModels.GetEmissiveMaterial(color);

        for (int i = 0; i < 7; i++)
        {
            float t = i / 6f;
            float angle = i * 1.4f;
            float radius = 0.065f;

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "BuffOrb";
            orb.transform.SetParent(glowRoot.transform, false);
            orb.transform.localPosition = new Vector3(
                Mathf.Sin(angle) * radius,
                Mathf.Lerp(0.14f, 0.95f, t),
                Mathf.Cos(angle) * radius);
            orb.transform.localScale = Vector3.one * Mathf.Lerp(0.055f, 0.105f, t);

            Collider collider = orb.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            Renderer renderer = orb.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        GameObject lightObject = new GameObject("BuffLight");
        lightObject.transform.SetParent(glowRoot.transform, false);
        lightObject.transform.localPosition = new Vector3(0f, 0.5f, 0f);

        glowLight = lightObject.AddComponent<Light>();
        glowLight.type = LightType.Point;
        glowLight.color = color;
        glowLight.range = 2.5f;
        glowLight.intensity = 1.4f;
        glowLight.shadows = LightShadows.None;

        phase = 0f;
    }

    private void Update()
    {
        if (glowRoot == null) return;

        phase += Time.deltaTime;
        glowRoot.transform.Rotate(0f, 140f * Time.deltaTime, 0f, Space.Self);

        if (glowLight != null)
        {
            glowLight.intensity = 1.1f + Mathf.Sin(phase * 6f) * 0.35f;
        }
    }

    private void OnDestroy()
    {
        if (glowRoot != null) Destroy(glowRoot);
    }
}

/// <summary>Вращающаяся аура вокруг игрока во время действия баффа.</summary>
public class BuffAuraVisual : MonoBehaviour
{
    private Light auraLight;
    private float phase;

    private void Awake()
    {
        auraLight = GetComponentInChildren<Light>();
    }

    private void Update()
    {
        phase += Time.deltaTime;
        transform.Rotate(0f, 55f * Time.deltaTime, 0f, Space.Self);

        if (auraLight != null)
        {
            auraLight.intensity = 1.4f + Mathf.Sin(phase * 3f) * 0.4f;
        }
    }
}
