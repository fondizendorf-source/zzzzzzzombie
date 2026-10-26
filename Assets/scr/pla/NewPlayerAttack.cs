using UnityEngine;

/// <summary>
/// Мост между анимационными событиями и оружием.
/// Ввод атаки (ЛКМ) обрабатывается в PlayerController — здесь его нет,
/// чтобы удар не дублировался.
/// </summary>
public class PlayerCombatInput : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Скрипт меча. Если пусто — ищется автоматически в иерархии игрока.")]
    public MeleeWeapon meleeWeapon;

    void Start()
    {
        if (meleeWeapon == null)
        {
            meleeWeapon = transform.root.GetComponentInChildren<MeleeWeapon>();
        }
    }

    public void AnimationEvent_StartAttack()
    {
        if (meleeWeapon != null) meleeWeapon.StartAttackWindow();
    }

    public void AnimationEvent_EndAttack()
    {
        if (meleeWeapon != null) meleeWeapon.EndAttackWindow();
    }
}
