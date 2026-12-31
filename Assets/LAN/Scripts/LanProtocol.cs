using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LanPrototype
{
    /// <summary>Состояние игрока в снапшоте (общее для хоста и WebGL-клиента).</summary>
    public struct PlayerState
    {
        public int Id;
        public float X;
        public float Z;
        public float Yaw;
        public int Hp;
        public int MaxHp;
        public int Score;
        public int Kills;
        public int AttackSeq;
        public bool Dead;
        public float Respawn;
    }

    /// <summary>Состояние зомби в снапшоте. State: 0 — преследование, 1 — замах, 2 — смерть.</summary>
    public struct EnemyState
    {
        public int Id;
        public int Type;
        public float X;
        public float Z;
        public float Yaw;
        public int Hp;
        public int MaxHp;
        public int State;
        public float StateT;
        public int AttackSeq;
    }

    public sealed class GameSnapshot
    {
        public int Wave;
        public int Phase;       // 0 — подготовка/пауза, 1 — бой
        public float PhaseTime;
        public int TeamScore;
        public int AliveEnemies;
        public int SpawnRemaining;
        public readonly List<PlayerState> Players = new List<PlayerState>(8);
        public readonly List<EnemyState> Enemies = new List<EnemyState>(48);
    }

    /// <summary>Разовое игровое событие (рассылается отдельными сообщениями V|...).</summary>
    public struct LanEvent
    {
        public char Type;
        public int A;
        public int B;
        public int C;
        public int D;
        public float X;
        public float Z;

        public static LanEvent Simple(char type, int a)
        {
            LanEvent e = new LanEvent();
            e.Type = type;
            e.A = a;
            return e;
        }
    }

    public static class LanGameRules
    {
        public const float ArenaHalf = 17.5f;
        public const float PlayerMoveSpeed = 6.5f;
        public const int PlayerMaxHp = 150;
        public const float PlayerRespawnTime = 4f;
        public const float PlayerAttackCooldown = 0.48f;
        public const float PlayerAttackDuration = 0.34f;
        public const float PlayerAttackRange = 2.75f;
        public const int PlayerAttackDamage = 45;
        public const float PrepFirstWave = 3.0f;
        public const float PrepNextWave = 4.5f;
        public const int MaxAliveEnemies = 28;

        public static string EnemyName(int type)
        {
            switch (type)
            {
                case 1: return "Бегун";
                case 2: return "Громила";
                case 3: return "Босс";
                default: return "Зомби";
            }
        }
    }

    public static class LanSnapshotCodec
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Encode(GameSnapshot g)
        {
            StringBuilder sb = new StringBuilder(512);
            sb.Append("G|1|").Append(g.Wave).Append('|').Append(g.Phase).Append('|')
              .Append(g.PhaseTime.ToString("F2", Inv)).Append('|').Append(g.TeamScore).Append('|')
              .Append(g.AliveEnemies).Append('|').Append(g.SpawnRemaining).Append('|');
            for (int i = 0; i < g.Players.Count; i++)
            {
                PlayerState p = g.Players[i];
                if (i > 0) sb.Append(';');
                sb.Append(p.Id).Append(',').Append(p.X.ToString("F2", Inv)).Append(',')
                  .Append(p.Z.ToString("F2", Inv)).Append(',').Append(p.Yaw.ToString("F1", Inv)).Append(',')
                  .Append(p.Hp).Append(',').Append(p.MaxHp).Append(',').Append(p.Score).Append(',')
                  .Append(p.Kills).Append(',').Append(p.AttackSeq).Append(',')
                  .Append(p.Dead ? '1' : '0').Append(',').Append(p.Respawn.ToString("F2", Inv));
            }
            sb.Append('|');
            for (int i = 0; i < g.Enemies.Count; i++)
            {
                EnemyState e = g.Enemies[i];
                if (i > 0) sb.Append(';');
                sb.Append(e.Id).Append(',').Append(e.Type).Append(',')
                  .Append(e.X.ToString("F2", Inv)).Append(',').Append(e.Z.ToString("F2", Inv)).Append(',')
                  .Append(e.Yaw.ToString("F1", Inv)).Append(',')
                  .Append(e.Hp).Append(',').Append(e.MaxHp).Append(',')
                  .Append(e.State).Append(',').Append(e.StateT.ToString("F2", Inv)).Append(',')
                  .Append(e.AttackSeq);
            }
            return sb.ToString();
        }

        public static bool TryDecode(string msg, GameSnapshot into)
        {
            if (string.IsNullOrEmpty(msg) || msg[0] != 'G' || msg.Length < 3 || msg[1] != '|') return false;
            string[] parts = msg.Split('|');
            if (parts.Length < 10) return false;
            int version;
            if (!int.TryParse(parts[1], NumberStyles.Integer, Inv, out version) || version != 1) return false;
            into.Players.Clear();
            into.Enemies.Clear();
            if (!int.TryParse(parts[2], NumberStyles.Integer, Inv, out into.Wave)) return false;
            if (!int.TryParse(parts[3], NumberStyles.Integer, Inv, out into.Phase)) return false;
            if (!float.TryParse(parts[4], NumberStyles.Float, Inv, out into.PhaseTime)) return false;
            if (!int.TryParse(parts[5], NumberStyles.Integer, Inv, out into.TeamScore)) return false;
            if (!int.TryParse(parts[6], NumberStyles.Integer, Inv, out into.AliveEnemies)) return false;
            if (!int.TryParse(parts[7], NumberStyles.Integer, Inv, out into.SpawnRemaining)) return false;

            if (parts[8].Length > 0)
            {
                string[] rows = parts[8].Split(';');
                for (int i = 0; i < rows.Length; i++)
                {
                    string[] f = rows[i].Split(',');
                    if (f.Length < 11) continue;
                    PlayerState p = new PlayerState();
                    int dead;
                    if (!int.TryParse(f[0], NumberStyles.Integer, Inv, out p.Id) ||
                        !float.TryParse(f[1], NumberStyles.Float, Inv, out p.X) ||
                        !float.TryParse(f[2], NumberStyles.Float, Inv, out p.Z) ||
                        !float.TryParse(f[3], NumberStyles.Float, Inv, out p.Yaw) ||
                        !int.TryParse(f[4], NumberStyles.Integer, Inv, out p.Hp) ||
                        !int.TryParse(f[5], NumberStyles.Integer, Inv, out p.MaxHp) ||
                        !int.TryParse(f[6], NumberStyles.Integer, Inv, out p.Score) ||
                        !int.TryParse(f[7], NumberStyles.Integer, Inv, out p.Kills) ||
                        !int.TryParse(f[8], NumberStyles.Integer, Inv, out p.AttackSeq) ||
                        !int.TryParse(f[9], NumberStyles.Integer, Inv, out dead) ||
                        !float.TryParse(f[10], NumberStyles.Float, Inv, out p.Respawn)) continue;
                    p.Dead = dead != 0;
                    into.Players.Add(p);
                }
            }

            if (parts[9].Length > 0)
            {
                string[] rows = parts[9].Split(';');
                for (int i = 0; i < rows.Length; i++)
                {
                    string[] f = rows[i].Split(',');
                    if (f.Length < 10) continue;
                    EnemyState e = new EnemyState();
                    if (!int.TryParse(f[0], NumberStyles.Integer, Inv, out e.Id) ||
                        !int.TryParse(f[1], NumberStyles.Integer, Inv, out e.Type) ||
                        !float.TryParse(f[2], NumberStyles.Float, Inv, out e.X) ||
                        !float.TryParse(f[3], NumberStyles.Float, Inv, out e.Z) ||
                        !float.TryParse(f[4], NumberStyles.Float, Inv, out e.Yaw) ||
                        !int.TryParse(f[5], NumberStyles.Integer, Inv, out e.Hp) ||
                        !int.TryParse(f[6], NumberStyles.Integer, Inv, out e.MaxHp) ||
                        !int.TryParse(f[7], NumberStyles.Integer, Inv, out e.State) ||
                        !float.TryParse(f[8], NumberStyles.Float, Inv, out e.StateT) ||
                        !int.TryParse(f[9], NumberStyles.Integer, Inv, out e.AttackSeq)) continue;
                    into.Enemies.Add(e);
                }
            }
            return true;
        }

        public static string EncodeEvent(LanEvent e)
        {
            return "V|" + e.Type + "|" + e.A + "|" + e.B + "|" + e.C + "|" + e.D + "|" +
                   e.X.ToString("F2", Inv) + "|" + e.Z.ToString("F2", Inv);
        }

        public static bool TryDecodeEvent(string msg, out LanEvent e)
        {
            e = new LanEvent();
            if (string.IsNullOrEmpty(msg) || msg.Length < 4 || msg[0] != 'V' || msg[1] != '|') return false;
            string[] f = msg.Split('|');
            if (f.Length < 8) return false;
            e.Type = f[1].Length > 0 ? f[1][0] : '?';
            int.TryParse(f[2], NumberStyles.Integer, Inv, out e.A);
            int.TryParse(f[3], NumberStyles.Integer, Inv, out e.B);
            int.TryParse(f[4], NumberStyles.Integer, Inv, out e.C);
            int.TryParse(f[5], NumberStyles.Integer, Inv, out e.D);
            float.TryParse(f[6], NumberStyles.Float, Inv, out e.X);
            float.TryParse(f[7], NumberStyles.Float, Inv, out e.Z);
            return true;
        }
    }
}
