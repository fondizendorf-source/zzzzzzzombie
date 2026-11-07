using System;
using UnityEngine;

/// <summary>
/// Геймплейные архетипы зомби. Все они строятся на одной low-poly модели,
/// но отличаются скоростью, здоровьем, бронёй, щитом и особыми атаками.
/// </summary>
public enum ZombieArchetype
{
    Walker = 0,
    Runner = 1,
    Shieldbearer = 2,
    Armored = 3,
    Brute = 4,
    Spitter = 5,
    Bomber = 6
}

/// <summary>
/// Настройка одного архетипа. Хранится в WaveManager и применяется при спавне.
/// </summary>
[Serializable]
public class ZombieArchetypeConfig
{
    public ZombieArchetype type = ZombieArchetype.Walker;
    public string displayName = "Ходок";

    [Header("Характеристики")]
    [Tooltip("Множитель здоровья относительно базового зомби волны")]
    public float healthMultiplier = 1f;
    [Tooltip("Множитель урона в ближнем бою")]
    public float damageMultiplier = 1f;
    [Tooltip("Множитель скорости передвижения")]
    public float speedMultiplier = 1f;
    [Tooltip("Множитель размера модели")]
    public float scaleMultiplier = 1f;
    [Range(0f, 0.85f)] public float damageResistance = 0f;
    [Tooltip("Множитель золотой награды")]
    public float goldMultiplier = 1f;

    [Header("Волны")]
    [Tooltip("С какой волны архетип может появиться")]
    public int unlockWave = 1;
    [Tooltip("Относительный вес при выборе архетипа")]
    public float weight = 10f;

    [Header("Внешний вид")]
    public Color tint = Color.white;
}

/// <summary>Короткие подписи архетипов для HUD и тестов.</summary>
public static class ZombieArchetypeInfo
{
    /// <summary>
    /// Заводские настройки архетипов. Используются, если сцена ещё не
    /// перенастроена редакторным скриптом.
    /// </summary>
    public static ZombieArchetypeConfig[] CreateDefaultConfigs()
    {
        return new[]
        {
            new ZombieArchetypeConfig
            {
                type = ZombieArchetype.Walker, displayName = "Ходок",
                healthMultiplier = 1f, damageMultiplier = 1f, speedMultiplier = 1f,
                scaleMultiplier = 1f, damageResistance = 0f, goldMultiplier = 1f,
                unlockWave = 1, weight = 10f, tint = Color.white
            },
            new ZombieArchetypeConfig
            {
                type = ZombieArchetype.Runner, displayName = "Бегун",
                healthMultiplier = 0.65f, damageMultiplier = 0.85f, speedMultiplier = 1.45f,
                scaleMultiplier = 0.9f, damageResistance = 0f, goldMultiplier = 1.05f,
                unlockWave = 2, weight = 6f, tint = new Color(0.78f, 0.92f, 0.58f)
            },
            new ZombieArchetypeConfig
            {
                type = ZombieArchetype.Shieldbearer, displayName = "Щитоносец",
                healthMultiplier = 1.5f, damageMultiplier = 1.1f, speedMultiplier = 0.72f,
                scaleMultiplier = 1.05f, damageResistance = 0.1f, goldMultiplier = 1.3f,
                unlockWave = 4, weight = 5f, tint = new Color(0.55f, 0.62f, 0.74f)
            },
            new ZombieArchetypeConfig
            {
                type = ZombieArchetype.Armored, displayName = "Бронник",
                healthMultiplier = 1.7f, damageMultiplier = 1.15f, speedMultiplier = 0.8f,
                scaleMultiplier = 1.08f, damageResistance = 0.5f, goldMultiplier = 1.5f,
                unlockWave = 6, weight = 4.5f, tint = new Color(0.42f, 0.47f, 0.56f)
            },
            new ZombieArchetypeConfig
            {
                type = ZombieArchetype.Brute, displayName = "Громила",
                healthMultiplier = 3.2f, damageMultiplier = 1.8f, speedMultiplier = 0.7f,
                scaleMultiplier = 1.4f, damageResistance = 0.25f, goldMultiplier = 2.2f,
                unlockWave = 9, weight = 3f, tint = new Color(0.62f, 0.5f, 0.34f)
            },
            new ZombieArchetypeConfig
            {
                type = ZombieArchetype.Spitter, displayName = "Плевун",
                healthMultiplier = 0.9f, damageMultiplier = 0.6f, speedMultiplier = 0.95f,
                scaleMultiplier = 0.98f, damageResistance = 0f, goldMultiplier = 1.4f,
                unlockWave = 7, weight = 3.5f, tint = new Color(0.48f, 0.8f, 0.42f)
            },
            new ZombieArchetypeConfig
            {
                type = ZombieArchetype.Bomber, displayName = "Бомбер",
                healthMultiplier = 0.8f, damageMultiplier = 0.7f, speedMultiplier = 1.15f,
                scaleMultiplier = 1f, damageResistance = 0f, goldMultiplier = 1.3f,
                unlockWave = 11, weight = 3f, tint = new Color(0.75f, 0.38f, 0.3f)
            }
        };
    }

    public static string Name(ZombieArchetype type)
    {
        switch (type)
        {
            case ZombieArchetype.Runner: return "Бегун";
            case ZombieArchetype.Shieldbearer: return "Щитоносец";
            case ZombieArchetype.Armored: return "Бронник";
            case ZombieArchetype.Brute: return "Громила";
            case ZombieArchetype.Spitter: return "Плевун";
            case ZombieArchetype.Bomber: return "Бомбер";
            default: return "Ходок";
        }
    }

    public static string Description(ZombieArchetype type)
    {
        switch (type)
        {
            case ZombieArchetype.Runner: return "быстрый, но хрупкий";
            case ZombieArchetype.Shieldbearer: return "держит щит, медленный";
            case ZombieArchetype.Armored: return "броня, уязвим к молоту";
            case ZombieArchetype.Brute: return "много здоровья, сильный удар";
            case ZombieArchetype.Spitter: return "плюётся кислотой";
            case ZombieArchetype.Bomber: return "взрывается после смерти";
            default: return "обычный зомби";
        }
    }
}
