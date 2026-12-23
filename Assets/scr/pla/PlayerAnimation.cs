using System.Collections;
using UnityEngine;

/// <summary>
/// Мост между логикой игрока и Animator: скорость, бег, удары разными стилями, смерть.
/// Все параметры проверяются на существование, чтобы не засорять консоль.
/// </summary>
public class PlayerAnimation : MonoBehaviour
{
    public enum AttackStyle
    {
        OneHanded,  // меч: чередуем широкие удары слева и справа
        TwoHanded,  // двуручное оружие и молот
        Polearm,    // древковое оружие
        Bow         // лук: процедурное натяжение без клипов ближнего боя
    }

    [SerializeField] private Animator animator;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int RunningHash = Animator.StringToHash("IsRunning");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int AttackLeftHash = Animator.StringToHash("AttackLeft");
    private static readonly int AttackHeavyHash = Animator.StringToHash("AttackHeavy");
    private static readonly int AttackPolearmHash = Animator.StringToHash("AttackPolearm");
    private static readonly int AttackUALHash = Animator.StringToHash("AttackUAL");
    private static readonly int AttackSpinHash = Animator.StringToHash("AttackSpin");
    private static readonly int Combo1Hash = Animator.StringToHash("Combo1");
    private static readonly int Combo2Hash = Animator.StringToHash("Combo2");
    private static readonly int Combo3Hash = Animator.StringToHash("Combo3");
    private static readonly int DeathHash = Animator.StringToHash("Death");

    private bool hasSpeed;
    private bool hasRunning;
    private bool hasAttack;
    private bool hasAttackLeft;
    private bool hasAttackHeavy;
    private bool hasAttackPolearm;
    private bool hasAttackUAL;
    private bool hasAttackSpin;
    private bool hasCombo1;
    private bool hasCombo2;
    private bool hasCombo3;
    private bool hasDeath;

    private bool leftNext = true;
    private int attackCounter;
    private Coroutine spinRoutine;
    private Quaternion spinBase;

    /// <summary>Идёт ли сейчас процедурный пируэт (нужно зоне удара для кругового попадания).</summary>
    public bool IsSpinning { get; private set; }

    private void Awake()
    {
        RefreshAnimator();
    }

    public void RefreshAnimator()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        hasSpeed = hasRunning = hasAttack = hasAttackLeft = false;
        hasAttackHeavy = hasAttackPolearm = hasDeath = false;
        hasAttackUAL = hasAttackSpin = false;
        hasCombo1 = hasCombo2 = hasCombo3 = false;

        if (animator == null || animator.runtimeAnimatorController == null) return;

        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == SpeedHash) hasSpeed = true;
            else if (parameters[i].nameHash == RunningHash) hasRunning = true;
            else if (parameters[i].nameHash == AttackHash) hasAttack = true;
            else if (parameters[i].nameHash == AttackLeftHash) hasAttackLeft = true;
            else if (parameters[i].nameHash == AttackHeavyHash) hasAttackHeavy = true;
            else if (parameters[i].nameHash == AttackPolearmHash) hasAttackPolearm = true;
            else if (parameters[i].nameHash == AttackUALHash) hasAttackUAL = true;
            else if (parameters[i].nameHash == AttackSpinHash) hasAttackSpin = true;
            else if (parameters[i].nameHash == Combo1Hash) hasCombo1 = true;
            else if (parameters[i].nameHash == Combo2Hash) hasCombo2 = true;
            else if (parameters[i].nameHash == Combo3Hash) hasCombo3 = true;
            else if (parameters[i].nameHash == DeathHash) hasDeath = true;
        }
    }

    /// <summary>speed01: 0 — стоим, 0.5 — идём, 1 — бежим.</summary>
    public void SetMovement(float speed01, bool running)
    {
        if (animator == null) return;

        if (hasSpeed) animator.SetFloat(SpeedHash, Mathf.Clamp01(speed01));
        if (hasRunning) animator.SetBool(RunningHash, running);
    }

    /// <summary>
    /// Запускает конкретный шаг комбо (0–2). Состояния Combo1/2/3 общие для всех
    /// оружий, а нужные клипы подставляет AnimatorOverrideController оружия.
    /// </summary>
    public void TriggerCombo(AttackStyle style, int stepIndex, bool spin = false,
        float spinDuration = 0.65f)
    {
        if (animator == null) return;

        int index = Mathf.Clamp(stepIndex, 0, 2);
        bool hasStep = index == 0 ? hasCombo1 : (index == 1 ? hasCombo2 : hasCombo3);

        if (!hasStep)
        {
            // Страховка для старых контроллеров без комбо-состояний.
            TriggerAttack(style, spin, spinDuration);
            return;
        }

        if (spin) StartSpin(spinDuration);

        animator.SetTrigger(index == 0 ? Combo1Hash : (index == 1 ? Combo2Hash : Combo3Hash));
    }

    /// <summary>
    /// Запускает удар, соответствующий текущему оружию. Для меча попеременно
    /// выбираются широкие анимации слева/справа, а каждый третий удар — новый
    /// замах из CC0-библиотеки с более широкой амплитудой.
    /// spin=true запускает круговой удар: процедурный пируэт всего тела
    /// и отдельную анимацию AttackSpin (молот).
    /// </summary>
    public void TriggerAttack(AttackStyle style = AttackStyle.OneHanded, bool spin = false,
        float spinDuration = 0.65f)
    {
        if (animator == null) return;

        if (spin)
        {
            StartSpin(spinDuration);

            if (hasAttackSpin)
            {
                animator.SetTrigger(AttackSpinHash);
                return;
            }
        }

        switch (style)
        {
            case AttackStyle.TwoHanded:
                if (hasAttackHeavy)
                {
                    animator.SetTrigger(AttackHeavyHash);
                    return;
                }
                break;

            case AttackStyle.Polearm:
                if (hasAttackPolearm)
                {
                    animator.SetTrigger(AttackPolearmHash);
                    return;
                }
                break;

            default:
                attackCounter++;

                // Новый «сочный» замах из Quaternius UAL вклинивается в связку
                // из двух обычных ударов — так бой не выглядит однообразным.
                if (hasAttackUAL && attackCounter % 3 == 0)
                {
                    animator.SetTrigger(AttackUALHash);
                    return;
                }

                if (hasAttackLeft && hasAttack)
                {
                    leftNext = !leftNext;
                    animator.SetTrigger(leftNext ? AttackLeftHash : AttackHash);
                    return;
                }

                if (hasAttackLeft)
                {
                    animator.SetTrigger(AttackLeftHash);
                    return;
                }
                break;
        }

        if (hasAttack) animator.SetTrigger(AttackHash);
    }

    /// <summary>
    /// Процедурный пируэт: модель делает полный оборот вокруг вертикальной оси.
    /// Нужен молоту, у которого удар круговой — клинок должен реально пройти
    /// через все цели вокруг игрока, а не только по сектору.
    /// </summary>
    public void StartSpin(float duration = 0.65f)
    {
        if (animator == null) return;

        if (spinRoutine != null)
        {
            StopCoroutine(spinRoutine);
            spinRoutine = null;
        }

        spinRoutine = StartCoroutine(SpinRoutine(Mathf.Max(0.2f, duration)));
    }

    public void StopSpin()
    {
        if (spinRoutine != null)
        {
            StopCoroutine(spinRoutine);
            spinRoutine = null;
        }

        if (animator != null && IsSpinning)
        {
            animator.transform.localRotation = spinBase;
        }

        IsSpinning = false;
    }

    private IEnumerator SpinRoutine(float duration)
    {
        Transform model = animator.transform;
        spinBase = model.localRotation;
        IsSpinning = true;

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / duration);
            // Плавный разгон и торможение, без рывка в начале и конце.
            float eased = t * t * (3f - 2f * t);
            model.localRotation = spinBase * Quaternion.Euler(0f, 360f * eased, 0f);

            yield return null;
        }

        model.localRotation = spinBase;
        IsSpinning = false;
        spinRoutine = null;
    }

    public void TriggerDeath()
    {
        StopSpin();

        if (animator != null && hasDeath) animator.SetTrigger(DeathHash);
    }

    public void ResetForRevive()
    {
        if (animator == null) return;

        StopSpin();
        animator.Rebind();
        animator.Update(0f);
        SetMovement(0f, false);
    }

    private void OnDisable()
    {
        StopSpin();
    }
}
