using UnityEngine;

/// <summary>
/// Тип урона. Влияет на эффекты, звук, длительность стана и поведение оружия.
/// </summary>
public enum DamageType
{
    Slashing = 0, // Режущий: кровотечение, средний стан.
    Piercing = 1, // Колющий: высокий урон, бонус по боссам, только одна цель у копья.
    Blunt = 2,    // Тупой: сильный стан, хит-стоп и разлёт.
    Fire = 3      // Огненный: поджигает цель и наносит урон во времени.
}

/// <summary>
/// Одно попадание. Позволяет передавать не только число, но и характер удара.
/// </summary>
public struct DamageInfo
{
    public float amount;
    public DamageType type;
    public Vector3 point;
    public Vector3 direction;
    public bool isDot;
    public bool fromProjectile;

    [Tooltip("0 — броня работает полностью, 1 — урон игнорирует броню")]
    public float armorPierce;
    [Tooltip("0 — щит держит удар, 1 — урон проходит сквозь щит")]
    public float shieldPierce;
    [Tooltip("Множитель длительности стана. 0 трактуется как 1")]
    public float staggerMultiplier;
    public bool isFinisher;

    public static DamageInfo Direct(float amount, DamageType type, Vector3 point, Vector3 direction)
    {
        return new DamageInfo
        {
            amount = amount,
            type = type,
            point = point,
            direction = direction,
            staggerMultiplier = 1f
        };
    }
}

/// <summary>Подписи и цвета типов урона для HUD и эффектов.</summary>
public static class DamageTypeInfo
{
    public static string Name(DamageType type)
    {
        switch (type)
        {
            case DamageType.Piercing: return "колющий";
            case DamageType.Blunt: return "тупой";
            case DamageType.Fire: return "огненный";
            default: return "режущий";
        }
    }

    public static string ColorHex(DamageType type)
    {
        switch (type)
        {
            case DamageType.Piercing: return "#8FE3FF";
            case DamageType.Blunt: return "#FFC85A";
            case DamageType.Fire: return "#FF9B3D";
            default: return "#FF7A66";
        }
    }

    public static Color Color(DamageType type)
    {
        switch (type)
        {
            case DamageType.Piercing: return new Color(0.56f, 0.89f, 1f);
            case DamageType.Blunt: return new Color(1f, 0.78f, 0.35f);
            case DamageType.Fire: return new Color(1f, 0.61f, 0.24f);
            default: return new Color(1f, 0.48f, 0.40f);
        }
    }

    public static string TargetsText(int maxTargets)
    {
        if (maxTargets <= 0) return "все цели";

        string word = maxTargets == 1 ? "цель" : (maxTargets < 5 ? "цели" : "целей");
        return maxTargets + " " + word;
    }
}
