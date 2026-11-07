using System;
using UnityEngine;

/// <summary>
/// Один шаг комбо оружия. Шаги задаются данными, поэтому каждый удар может
/// отличаться анимацией, уроном, радиусом, дугой и длительностью стана.
/// Комбо всегда ограничено тремя шагами.
/// </summary>
[Serializable]
public class WeaponComboStep
{
    [Tooltip("Имя триггера аниматора: Combo1, Combo2 или Combo3")]
    public string animationTrigger = "Combo1";

    [Header("Множители удара")]
    [Range(0.35f, 3f)] public float damageMultiplier = 1f;
    [Range(0.35f, 2f)] public float radiusMultiplier = 1f;
    [Range(0.35f, 2f)] public float arcMultiplier = 1f;
    [Range(0.35f, 2f)] public float staggerMultiplier = 1f;
    [Tooltip("Множитель базового кулдауна оружия. Меньше — удар быстрее")]
    [Range(0.5f, 1.5f)] public float cooldownMultiplier = 1f;

    [Tooltip("Короткое описание шага для HUD и проверок")]
    public string description = "";

    public WeaponComboStep Clone()
    {
        return new WeaponComboStep
        {
            animationTrigger = animationTrigger,
            damageMultiplier = damageMultiplier,
            radiusMultiplier = radiusMultiplier,
            arcMultiplier = arcMultiplier,
            staggerMultiplier = staggerMultiplier,
            cooldownMultiplier = cooldownMultiplier,
            description = description
        };
    }
}
