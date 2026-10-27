using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Зона урона оружия. Урон наносится по площади в момент активной фазы удара,
/// причём только по врагам внутри широкой дуги перед игроком.
/// </summary>
public class MeleeWeapon : MonoBehaviour
{
    [Header("Настройки урона")]
    public float damage = 25f;
    [Tooltip("Радиус поражения вокруг оружия")]
    public float hitRadius = 2.5f;
    [Tooltip("Ширина дуги удара в градусах. 360 — бьёт во все стороны")]
    [Range(30f, 360f)] public float attackArc = 160f;

    private bool isWeaponActive = false;
    private readonly List<EnemyHealth> hitEnemiesThisAttack = new List<EnemyHealth>();

    public void StartAttackWindow()
    {
        isWeaponActive = true;
        hitEnemiesThisAttack.Clear();
        GameAudio.PlaySwing();

        // Надёжный удар по площади: срабатывает даже если триггер-коллайдер пропустил контакт.
        // Повторного урона нет — TryDamageEnemiesInRadius и OnTriggerEnter используют один список.
        TryDamageEnemiesInRadius();
    }

    public void EndAttackWindow()
    {
        isWeaponActive = false;
        hitEnemiesThisAttack.Clear();
    }

    private void TryDamageEnemiesInRadius()
    {
        EnemyHealth[] allEnemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);

        foreach (EnemyHealth enemy in allEnemies)
        {
            if (enemy == null || enemy.IsDead) continue;

            Vector3 toEnemy = enemy.transform.position - transform.position;
            float distance = toEnemy.magnitude;

            if (distance > hitRadius) continue;
            if (!IsInsideArc(toEnemy)) continue;

            if (hitEnemiesThisAttack.Contains(enemy)) continue;

            DealDamage(enemy);
        }
    }

    private void DealDamage(EnemyHealth enemy)
    {
        bool firstHit = hitEnemiesThisAttack.Count == 0;

        enemy.TakeDamage(damage);
        hitEnemiesThisAttack.Add(enemy);

        if (!firstHit) return;

        // Ощутимый «вес» удара: короткий хит-стоп и лёгкая тряска камеры.
        GameTime.HitStop(0.045f, 0.08f);

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(0.08f);
    }

    private bool IsInsideArc(Vector3 toEnemy)
    {
        if (attackArc >= 359f) return true;

        toEnemy.y = 0f;
        if (toEnemy.sqrMagnitude < 0.0001f) return true;

        Vector3 forward = transform.root.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) return true;

        return Vector3.Angle(forward, toEnemy) <= attackArc * 0.5f;
    }

    void OnTriggerEnter(Collider other)
    {
        if (!isWeaponActive) return;

        EnemyHealth enemy = other.GetComponent<EnemyHealth>();
        if (enemy == null) enemy = other.GetComponentInParent<EnemyHealth>();
        if (enemy == null || enemy.IsDead) return;
        if (hitEnemiesThisAttack.Contains(enemy)) return;

        Vector3 toEnemy = enemy.transform.position - transform.position;
        if (toEnemy.magnitude > hitRadius || !IsInsideArc(toEnemy)) return;

        DealDamage(enemy);
    }
}
