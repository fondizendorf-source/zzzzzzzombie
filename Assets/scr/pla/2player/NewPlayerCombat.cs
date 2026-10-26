using UnityEngine;
using System.Collections;

public class NewPlayerCombat : MonoBehaviour
{
    [Header("Настройки атаки")]
    [Tooltip("Сколько секунд персонаж не может бегать во время взмаха мечом")]
    public float attackFreezeDuration = 0.5f;

    private Animator animator;
    private NewPlayerController moveController;
    private bool isAttacking = false;

    void Start()
    {
        animator = GetComponentInChildren<Animator>();
        moveController = GetComponent<NewPlayerController>();
    }

    void Update()
    {
        // Считываем клик Левой Кнопки Мыши (ЛКМ)
        if (Input.GetMouseButtonDown(0) && !isAttacking)
        {
            StartCoroutine(PerformAttackRoutine());
        }
    }

    IEnumerator PerformAttackRoutine()
    {
        isAttacking = true;

        // Говорим скрипту движения замереть на время удара
        if (moveController != null) moveController.SetMovementState(false);

        // Запускаем анимацию
        if (animator != null)
        {
            animator.SetTrigger("Attack");
        }

        // Ждем, пока анимация взмаха проигрывается
        yield return new WaitForSeconds(attackFreezeDuration);

        // Возвращаем персонажу возможность бегать
        if (moveController != null) moveController.SetMovementState(true);

        isAttacking = false;
    }
}
