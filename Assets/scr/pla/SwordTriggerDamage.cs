using UnityEngine;

public class SwordTriggerDamage : MonoBehaviour
{
    [Header("Damage Settings")]
    [SerializeField] private float damageAmount = 35f;

    // Этот метод Unity вызывает сама, когда в коллайдер-триггер влетает другой объект
    private void OnTriggerEnter(Collider other)
    {
        // ИСПРАВЛЕНО: Теперь ищем правильный скрипт EnemyHealth, который точно есть в проекте
        EnemyHealth enemy = other.GetComponent<EnemyHealth>();

        // На всякий случай проверяем и родительский объект, если коллайдер висит на дочерней кости
        if (enemy == null)
        {
            enemy = other.GetComponentInParent<EnemyHealth>();
        }

        // Если это действительно враг — наносим урон
        if (enemy != null)
        {
            enemy.TakeDamage(damageAmount);
            Debug.Log($"[Sword Trigger] Нанесено {damageAmount} урона врагу: {other.name}");
        }
    }
}
