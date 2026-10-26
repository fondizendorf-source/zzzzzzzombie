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
        Polearm     // древковое оружие
    }

    [SerializeField] private Animator animator;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int RunningHash = Animator.StringToHash("IsRunning");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int AttackLeftHash = Animator.StringToHash("AttackLeft");
    private static readonly int AttackHeavyHash = Animator.StringToHash("AttackHeavy");
    private static readonly int AttackPolearmHash = Animator.StringToHash("AttackPolearm");
    private static readonly int DeathHash = Animator.StringToHash("Death");

    private bool hasSpeed;
    private bool hasRunning;
    private bool hasAttack;
    private bool hasAttackLeft;
    private bool hasAttackHeavy;
    private bool hasAttackPolearm;
    private bool hasDeath;

    private bool leftNext = true;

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
    /// Запускает удар, соответствующий текущему оружию. Для меча попеременно
    /// выбираются две разные широкие анимации — слева и справа.
    /// </summary>
    public void TriggerAttack(AttackStyle style = AttackStyle.OneHanded)
    {
        if (animator == null) return;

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

    public void TriggerDeath()
    {
        if (animator != null && hasDeath) animator.SetTrigger(DeathHash);
    }

    public void ResetForRevive()
    {
        if (animator == null) return;

        animator.Rebind();
        animator.Update(0f);
        SetMovement(0f, false);
    }
}
