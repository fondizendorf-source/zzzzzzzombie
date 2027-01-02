using System.Globalization;

/// <summary>
/// Протокол LAN-кооператива (текст, строки через '\n' в одном WebSocket-сообщении).
/// Сервер → клиент:
///   W|id                                   приветствие и выданный id
///   V|T|a|b|c|d|x|z                        событие (см. LanEventType)
///   S|wave|phase|countdown|alive|remaining|boss|gold|wood|stone|moveMult|storageTier
///   P|id|x|y|z|yaw|hp|maxHp|dead|respawn|kills|style|moving|branch|tier|chosen
///   E|id|arch|x|y|z|yaw|hp|maxHp|speed01|attackSeq|scale|boss
///   B|id|kind|level|x|y|z|yaw|hp|maxHp
///   Z|kind|x|z|halfSize
///   M|text                                   личное сообщение конкретному клиенту
/// Клиент → сервер:
///   I|dx|dz|run|attack|yaw
///   X|W|branch                               выбрать ветку оружия один раз
///   X|U                                      улучшить тир оружия (между волнами)
///   X|B|kind|x|y|z|yaw                       поставить постройку
///   X|R|buildingId                           починить постройку
///   X|G|buildingId                           улучшить постройку
///   X|S                                      улучшить общий склад
/// </summary>
public static class LanProtocol
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public const int PhaseIntermission = 0;
    public const int PhaseFight = 1;
    public const int PhaseStopped = 2;

    public const float SnapshotInterval = 1f / 15f;
    public const float InputInterval = 1f / 30f;
    public const float RespawnTime = 4f;
    public const float MoveSpeed = 6f;
    public const float RunMultiplier = 1.65f;
    public const float KillCreditWindow = 6f;

    public static string F(float value)
    {
        return value.ToString("F2", Inv);
    }

    public static string F3(float value)
    {
        return value.ToString("F3", Inv);
    }

    public static string Event(char type, int a, int b, int c, int d, float x, float z)
    {
        return "V|" + type + "|" + a + "|" + b + "|" + c + "|" + d + "|" + F(x) + "|" + F(z);
    }

    public static bool TryF(string text, out float value)
    {
        return float.TryParse(text, NumberStyles.Float, Inv, out value);
    }

    public static bool TryI(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.Integer, Inv, out value);
    }
}

/// <summary>Типы событий V|T|... Отправляются хостом, применяются клиентом.</summary>
public static class LanEventType
{
    public const char WaveStart = 'W';      // a=wave, b=boss
    public const char WaveComplete = 'C';   // a=wave
    public const char PlayerDied = 'D';     // a=id, x=respawn
    public const char PlayerRevived = 'R';  // a=id
    public const char Kill = 'K';           // a=killer id, b=gold, c=archetype, d=boss, x,z
    public const char Attack = 'A';         // a=id, b=step, c=style, d=spin, x=spinDuration
    public const char EnemyHit = 'H';       // a=enemy id, b=damage, x,z
    public const char PlayerHit = 'Q';      // a=id, b=damage, x,z
}
