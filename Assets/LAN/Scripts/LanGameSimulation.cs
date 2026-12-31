#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace LanPrototype
{
    /// <summary>
    /// Авторитетная LAN-симуляция: волны зомби, ближний бой, здоровье, смерть/возрождение, счёт.
    /// Работает только на хосте (Windows exe / редактор), клиенты получают снапшоты.
    /// </summary>
    public class LanGameSimulation
    {
        public readonly object SyncRoot = new object();

        private class Player
        {
            public int Id;
            public float X;
            public float Z;
            public float Yaw;
            public int Hp;
            public int Score;
            public int Kills;
            public int AttackSeq;
            public bool Dead;
            public float Respawn;
            public float InputX;
            public float InputZ;
            public int Buttons;
            public float AttackCooldown;
            public float AttackTimer;
            public float LastHurtTime = -100f;
            public float LastInputTime;
            public float RegenAcc;
        }

        private class Enemy
        {
            public int Id;
            public int Type;
            public float X;
            public float Z;
            public float Yaw;
            public int Hp;
            public int MaxHp;
            public int State;       // 0 chase, 1 windup, 2 dying
            public float StateT;
            public int AttackSeq;
            public int TargetId = -1;
            public float AttackCooldown;
            public float Speed;
            public float Damage;
            public float Range;
            public float Windup;
            public float CooldownMax;
            public float Scale;
            public int ScoreValue;
        }

        private struct SpawnOrder
        {
            public int Type;
            public float Delay;
            public float X;
            public float Z;
        }

        private readonly Dictionary<int, Player> players = new Dictionary<int, Player>();
        private readonly List<Player> playerScratch = new List<Player>(8);
        private readonly List<Enemy> enemies = new List<Enemy>(48);
        private readonly List<SpawnOrder> spawnQueue = new List<SpawnOrder>(48);
        private readonly List<LanEvent> events = new List<LanEvent>(32);
        private readonly System.Random rng = new System.Random(20261231);

        private int wave;
        private int phase;          // 0 prep, 1 fighting
        private float phaseTime;
        private int teamScore;
        private int nextEnemyId = 1;
        private float now;

        public LanGameSimulation(int startWave)
        {
            int first = Mathf.Max(1, startWave);
            wave = first - 1;
            phase = 0;
            phaseTime = LanGameRules.PrepFirstWave;
        }

        public void AddPlayer(int id)
        {
            lock (SyncRoot)
            {
                if (players.ContainsKey(id)) return;
                Player p = new Player();
                p.Id = id;
                p.Hp = LanGameRules.PlayerMaxHp;
                SetSpawn(p);
                players[id] = p;
            }
        }

        public void RemovePlayer(int id)
        {
            lock (SyncRoot)
            {
                players.Remove(id);
            }
        }

        public void SetInput(int id, float x, float z, int buttons)
        {
            if (float.IsNaN(x) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(z)) return;
            float len = Mathf.Sqrt(x * x + z * z);
            if (len > 1f) { x /= len; z /= len; }
            lock (SyncRoot)
            {
                Player p;
                if (!players.TryGetValue(id, out p)) return;
                p.InputX = x;
                p.InputZ = z;
                p.Buttons = buttons;
                p.LastInputTime = now;
            }
        }

        public void Step(float dt)
        {
            if (dt <= 0f) return;
            lock (SyncRoot)
            {
                now += dt;
                UpdatePlayers(dt);
                UpdateEnemies(dt);
                SeparateEnemies();

                if (phase == 1)
                {
                    UpdateSpawnQueue(dt);
                    if (spawnQueue.Count == 0 && CountAliveEnemies() == 0)
                    {
                        CompleteWave();
                    }
                }
                else
                {
                    phaseTime -= dt;
                    if (phaseTime <= 0f)
                    {
                        phaseTime = 0f;
                        StartWave(wave + 1);
                    }
                }
            }
        }

        public List<LanEvent> DrainEvents()
        {
            lock (SyncRoot)
            {
                if (events.Count == 0) return null;
                List<LanEvent> copy = new List<LanEvent>(events);
                events.Clear();
                return copy;
            }
        }

        public GameSnapshot GetSnapshot()
        {
            lock (SyncRoot)
            {
                return BuildSnapshotLocked();
            }
        }

        private GameSnapshot BuildSnapshotLocked()
        {
            GameSnapshot g = new GameSnapshot();
            g.Wave = wave;
            g.Phase = phase;
            g.PhaseTime = Mathf.Max(0f, phaseTime);
            g.TeamScore = teamScore;
            g.SpawnRemaining = spawnQueue.Count;
            int alive = 0;
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy e = enemies[i];
                if (e.State != 2) alive++;
                EnemyState es = new EnemyState();
                es.Id = e.Id;
                es.Type = e.Type;
                es.X = e.X;
                es.Z = e.Z;
                es.Yaw = e.Yaw;
                es.Hp = e.Hp;
                es.MaxHp = e.MaxHp;
                es.State = e.State;
                es.StateT = e.StateT;
                es.AttackSeq = e.AttackSeq;
                g.Enemies.Add(es);
            }
            g.AliveEnemies = alive;

            playerScratch.Clear();
            foreach (KeyValuePair<int, Player> kv in players) playerScratch.Add(kv.Value);
            playerScratch.Sort((a, b) => a.Id.CompareTo(b.Id));
            for (int i = 0; i < playerScratch.Count; i++)
            {
                Player p = playerScratch[i];
                PlayerState ps = new PlayerState();
                ps.Id = p.Id;
                ps.X = p.X;
                ps.Z = p.Z;
                ps.Yaw = p.Yaw;
                ps.Hp = p.Hp;
                ps.MaxHp = LanGameRules.PlayerMaxHp;
                ps.Score = p.Score;
                ps.Kills = p.Kills;
                ps.AttackSeq = p.AttackSeq;
                ps.Dead = p.Dead;
                ps.Respawn = p.Respawn;
                g.Players.Add(ps);
            }
            return g;
        }

        private void SetSpawn(Player p)
        {
            switch (p.Id)
            {
                case 0: p.X = -2.0f; p.Z = 0.0f; p.Yaw = 90f; break;
                case 1: p.X = 2.0f; p.Z = 0.0f; p.Yaw = -90f; break;
                case 2: p.X = 0.0f; p.Z = 2.0f; p.Yaw = 180f; break;
                case 3: p.X = 0.0f; p.Z = -2.0f; p.Yaw = 0f; break;
                default:
                    float angle = p.Id * 60f * Mathf.Deg2Rad;
                    p.X = Mathf.Sin(angle) * 2.5f;
                    p.Z = Mathf.Cos(angle) * 2.5f;
                    p.Yaw = Mathf.Atan2(-p.X, -p.Z) * Mathf.Rad2Deg;
                    break;
            }
        }

        private void StartWave(int newWave)
        {
            wave = newWave;
            phase = 1;
            phaseTime = 0f;
            spawnQueue.Clear();

            bool bossWave = wave % 5 == 0;
            int total = 6 + wave * 2;
            if (bossWave) total = Mathf.Max(6, total - 4);
            float step = Mathf.Max(0.32f, 0.78f - wave * 0.03f);
            int brutes = 0;
            for (int i = 0; i < total; i++)
            {
                int type = 0;
                double roll = rng.NextDouble();
                if (wave >= 3 && brutes < Mathf.Max(1, wave / 2) && roll < 0.15)
                {
                    type = 2;
                    brutes++;
                }
                else if (wave >= 2 && roll < 0.48)
                {
                    type = 1;
                }
                float sx, sz;
                PickSpawnPosition(out sx, out sz);
                SpawnOrder order = new SpawnOrder();
                order.Type = type;
                order.Delay = 0.5f + i * step;
                order.X = sx;
                order.Z = sz;
                spawnQueue.Add(order);
            }
            if (bossWave)
            {
                float sx, sz;
                PickSpawnPosition(out sx, out sz);
                SpawnOrder boss = new SpawnOrder();
                boss.Type = 3;
                boss.Delay = 0.75f + total * step + 0.8f;
                boss.X = sx;
                boss.Z = sz;
                spawnQueue.Add(boss);
            }
            events.Add(LanEvent.Simple('W', wave));
        }

        private void CompleteWave()
        {
            int bonus = 20 * wave;
            teamScore += bonus;
            phase = 0;
            phaseTime = LanGameRules.PrepNextWave;
            events.Add(LanEvent.Simple('C', wave));
        }

        private void UpdateSpawnQueue(float dt)
        {
            for (int i = 0; i < spawnQueue.Count; i++)
            {
                SpawnOrder o = spawnQueue[i];
                o.Delay -= dt;
                spawnQueue[i] = o;
            }
            while (spawnQueue.Count > 0 && spawnQueue[0].Delay <= 0f && CountAliveEnemies() < LanGameRules.MaxAliveEnemies)
            {
                SpawnOrder o = spawnQueue[0];
                spawnQueue.RemoveAt(0);
                SpawnEnemy(o.Type, o.X, o.Z);
            }
            // Если достигнут лимит одновременно живых — не даём отрицательным задержкам накопиться.
            for (int i = 0; i < spawnQueue.Count; i++)
            {
                SpawnOrder o = spawnQueue[i];
                if (o.Delay < 0f) { o.Delay = 0f; spawnQueue[i] = o; }
            }
        }

        private void SpawnEnemy(int type, float x, float z)
        {
            Enemy e = new Enemy();
            e.Id = nextEnemyId++;
            e.Type = type;
            e.X = x;
            e.Z = z;
            e.Yaw = rng.Next(360);
            e.State = 0;
            e.StateT = 0f;
            e.AttackCooldown = 0.35f + (float)rng.NextDouble() * 0.65f;
            e.TargetId = -1;
            int hp;
            float speed, damage, range, windup, cooldown, scale;
            int scoreValue;
            GetEnemyStats(type, wave, out hp, out speed, out damage, out range, out windup, out cooldown, out scale, out scoreValue);
            e.MaxHp = hp;
            e.Hp = hp;
            e.Speed = speed;
            e.Damage = damage;
            e.Range = range;
            e.Windup = windup;
            e.CooldownMax = cooldown;
            e.Scale = scale;
            e.ScoreValue = scoreValue;
            enemies.Add(e);

            LanEvent ev = new LanEvent();
            ev.Type = 'S';
            ev.A = e.Id;
            ev.B = e.Type;
            ev.X = e.X;
            ev.Z = e.Z;
            events.Add(ev);
        }

        private void GetEnemyStats(int type, int w, out int hp, out float speed, out float damage,
            out float range, out float windup, out float cooldown, out float scale, out int scoreValue)
        {
            int wv = Mathf.Max(1, w);
            switch (type)
            {
                case 1: // Бегун
                    hp = 42 + (wv - 1) * 8;
                    speed = 4.0f + Mathf.Min(1.4f, (wv - 1) * 0.07f);
                    damage = 8 + wv / 2;
                    range = 1.35f;
                    windup = 0.28f;
                    cooldown = 0.9f;
                    scale = 0.88f;
                    scoreValue = 15;
                    break;
                case 2: // Громила
                    hp = 170 + (wv - 1) * 28;
                    speed = 2.0f + Mathf.Min(0.8f, (wv - 1) * 0.04f);
                    damage = 20 + wv;
                    range = 2.05f;
                    windup = 0.5f;
                    cooldown = 1.65f;
                    scale = 1.35f;
                    scoreValue = 35;
                    break;
                case 3: // Босс (каждая 5-я волна)
                    hp = 520 + (wv - 1) * 75;
                    speed = 2.25f;
                    damage = 28 + wv;
                    range = 2.25f;
                    windup = 0.55f;
                    cooldown = 1.4f;
                    scale = 1.85f;
                    scoreValue = 150;
                    break;
                default: // Зомби
                    hp = 60 + (wv - 1) * 12;
                    speed = 2.6f + Mathf.Min(1.4f, (wv - 1) * 0.06f);
                    damage = 10 + wv;
                    range = 1.55f;
                    windup = 0.38f;
                    cooldown = 1.25f;
                    scale = 1.0f;
                    scoreValue = 10;
                    break;
            }
        }

        private void PickSpawnPosition(out float x, out float z)
        {
            float limit = LanGameRules.ArenaHalf - 0.7f;
            float bestX = 0f, bestZ = 0f, bestScore = -1f;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                float radius = 14.5f + (float)rng.NextDouble() * 2.3f;
                float cx = Mathf.Clamp(Mathf.Cos(angle) * radius, -limit, limit);
                float cz = Mathf.Clamp(Mathf.Sin(angle) * radius, -limit, limit);
                float nearest = 999f;
                foreach (KeyValuePair<int, Player> kv in players)
                {
                    if (kv.Value.Dead) continue;
                    float dx = kv.Value.X - cx;
                    float dz = kv.Value.Z - cz;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d < nearest) nearest = d;
                }
                for (int j = 0; j < enemies.Count; j++)
                {
                    Enemy e = enemies[j];
                    if (e.State == 2) continue;
                    float dx = e.X - cx;
                    float dz = e.Z - cz;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d < nearest) nearest = d;
                }
                if (nearest > bestScore) { bestScore = nearest; bestX = cx; bestZ = cz; }
                if (nearest >= 6f) break;
            }
            x = bestX;
            z = bestZ;
        }

        private void UpdatePlayers(float dt)
        {
            foreach (KeyValuePair<int, Player> kv in players)
            {
                Player p = kv.Value;
                if (p.Dead)
                {
                    p.Respawn -= dt;
                    if (p.Respawn <= 0f)
                    {
                        p.Dead = false;
                        p.Hp = LanGameRules.PlayerMaxHp;
                        p.Respawn = 0f;
                        p.AttackTimer = 0f;
                        p.AttackCooldown = 0f;
                        p.LastHurtTime = -100f;
                        p.RegenAcc = 0f;
                        SetSpawn(p);
                        events.Add(LanEvent.Simple('R', p.Id));
                    }
                    continue;
                }

                if (p.AttackCooldown > 0f) p.AttackCooldown -= dt;
                if (p.AttackTimer > 0f) p.AttackTimer -= dt;

                float ix = p.InputX, iz = p.InputZ;
                int buttons = p.Buttons;
                // Защита от «залипшего» ввода: если клиент перестал присылать пакеты, персонаж останавливается.
                if (now - p.LastInputTime > 0.5f)
                {
                    ix = 0f;
                    iz = 0f;
                    buttons = 0;
                }
                float len = Mathf.Sqrt(ix * ix + iz * iz);
                if (len > 0.05f)
                {
                    if (len > 1f) { ix /= len; iz /= len; }
                    float speed = LanGameRules.PlayerMoveSpeed;
                    p.X = Mathf.Clamp(p.X + ix * speed * dt, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                    p.Z = Mathf.Clamp(p.Z + iz * speed * dt, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                    float targetYaw = Mathf.Atan2(ix, iz) * Mathf.Rad2Deg;
                    p.Yaw = Mathf.MoveTowardsAngle(p.Yaw, targetYaw, 900f * dt);
                }

                if ((buttons & 1) != 0 && p.AttackCooldown <= 0f)
                {
                    p.AttackSeq++;
                    p.AttackTimer = LanGameRules.PlayerAttackDuration;
                    p.AttackCooldown = LanGameRules.PlayerAttackCooldown;
                    Enemy autoTarget = FindAutoAimTarget(p);
                    if (autoTarget != null)
                    {
                        p.Yaw = Mathf.Atan2(autoTarget.X - p.X, autoTarget.Z - p.Z) * Mathf.Rad2Deg;
                    }
                    ResolvePlayerAttack(p);
                }

                if (p.Hp < LanGameRules.PlayerMaxHp && now - p.LastHurtTime >= 5f)
                {
                    p.RegenAcc += dt;
                    if (p.RegenAcc >= 1f)
                    {
                        p.RegenAcc -= 1f;
                        p.Hp = Mathf.Min(LanGameRules.PlayerMaxHp, p.Hp + 2);
                    }
                }
            }

            // Мягко расталкиваем игроков, чтобы они не слипались в одну точку.
            playerScratch.Clear();
            foreach (KeyValuePair<int, Player> kv in players) if (!kv.Value.Dead) playerScratch.Add(kv.Value);
            for (int i = 0; i < playerScratch.Count; i++)
            {
                for (int j = i + 1; j < playerScratch.Count; j++)
                {
                    PushApart(playerScratch[i], playerScratch[j], 0.9f, 0.5f);
                }
            }
        }

        private void PushApart(Player a, Player b, float minDist, float strength)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 >= minDist * minDist) return;
            float d = Mathf.Sqrt(d2);
            if (d < 0.0001f) { dx = 1f; dz = 0f; d = 1f; }
            float push = (minDist - d) * strength;
            float nx = dx / d, nz = dz / d;
            a.X = Mathf.Clamp(a.X - nx * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
            a.Z = Mathf.Clamp(a.Z - nz * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
            b.X = Mathf.Clamp(b.X + nx * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
            b.Z = Mathf.Clamp(b.Z + nz * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
        }

        private Enemy FindAutoAimTarget(Player p)
        {
            float fx = Mathf.Sin(p.Yaw * Mathf.Deg2Rad);
            float fz = Mathf.Cos(p.Yaw * Mathf.Deg2Rad);
            Enemy best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy e = enemies[i];
                if (e.State == 2) continue;
                float dx = e.X - p.X, dz = e.Z - p.Z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (dist > 4.2f) continue;
                float dot = dist > 0.001f ? (dx * fx + dz * fz) / dist : 1f;
                if (dist > 1.4f && dot < -0.1f) continue; // не разворачиваемся к врагам за спиной
                float score = dist - dot * 0.8f;
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        private void ResolvePlayerAttack(Player p)
        {
            float fx = Mathf.Sin(p.Yaw * Mathf.Deg2Rad);
            float fz = Mathf.Cos(p.Yaw * Mathf.Deg2Rad);
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy e = enemies[i];
                if (e.State == 2) continue;
                float dx = e.X - p.X, dz = e.Z - p.Z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                float reach = LanGameRules.PlayerAttackRange + 0.32f * e.Scale;
                if (dist > reach) continue;
                float dot = dist > 0.001f ? (dx * fx + dz * fz) / dist : 1f;
                if (dist > 0.8f && dot < 0.12f) continue; // широкий фронтальный сектор (~166°)
                DamageEnemy(e, LanGameRules.PlayerAttackDamage, p);
            }
        }

        private void DamageEnemy(Enemy e, int damage, Player attacker)
        {
            if (e.State == 2) return;
            e.Hp -= damage;
            if (attacker != null) e.TargetId = attacker.Id;
            // Лёгкий отбрасывающий импульс от атакующего.
            if (attacker != null)
            {
                float dx = e.X - attacker.X, dz = e.Z - attacker.Z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > 0.001f)
                {
                    float push = 0.28f / Mathf.Max(1f, e.Scale);
                    e.X = Mathf.Clamp(e.X + dx / d * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                    e.Z = Mathf.Clamp(e.Z + dz / d * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                }
            }
            LanEvent hit = new LanEvent();
            hit.Type = 'H';
            hit.A = e.Id;
            hit.B = damage;
            hit.X = e.X;
            hit.Z = e.Z;
            events.Add(hit);

            if (e.Hp <= 0)
            {
                e.Hp = 0;
                e.State = 2;
                e.StateT = 0f;
                int killerId = attacker != null ? attacker.Id : -1;
                if (attacker != null)
                {
                    attacker.Score += e.ScoreValue;
                    attacker.Kills++;
                }
                teamScore += e.ScoreValue;
                LanEvent kill = new LanEvent();
                kill.Type = 'K';
                kill.A = e.Id;
                kill.B = killerId;
                kill.C = e.ScoreValue;
                kill.D = e.Type;
                kill.X = e.X;
                kill.Z = e.Z;
                events.Add(kill);
            }
        }

        private void UpdateEnemies(float dt)
        {
            int count = enemies.Count;
            for (int i = count - 1; i >= 0; i--)
            {
                Enemy e = enemies[i];
                if (e.State == 2)
                {
                    e.StateT += dt;
                    if (e.StateT >= 1.6f) enemies.RemoveAt(i);
                    continue;
                }

                if (e.AttackCooldown > 0f) e.AttackCooldown -= dt;
                Player target = FindNearestAlivePlayer(e.X, e.Z);
                if (target == null)
                {
                    e.TargetId = -1;
                    if (e.State == 1) { e.State = 0; e.StateT = 0f; }
                    continue;
                }
                e.TargetId = target.Id;
                float dx = target.X - e.X, dz = target.Z - e.Z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                float targetYaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;

                if (e.State == 1)
                {
                    e.Yaw = Mathf.MoveTowardsAngle(e.Yaw, targetYaw, 260f * dt);
                    e.StateT -= dt;
                    if (e.StateT <= 0f)
                    {
                        e.StateT = 0f;
                        if (!target.Dead && dist <= e.Range + 1.0f)
                        {
                            DamagePlayer(target, Mathf.RoundToInt(e.Damage));
                        }
                        e.State = 0;
                        e.AttackCooldown = e.CooldownMax;
                    }
                    continue;
                }

                // State == 0: догоняем или начинаем замах.
                if (e.AttackCooldown <= 0f && dist <= e.Range + 0.25f)
                {
                    e.Yaw = targetYaw;
                    e.State = 1;
                    e.StateT = e.Windup;
                    e.AttackSeq++;
                    continue;
                }

                float stopDist = e.Range * 0.82f;
                if (dist > stopDist)
                {
                    float move = e.Speed * dt;
                    float step = Mathf.Min(move, dist - stopDist);
                    e.X += dx / dist * step;
                    e.Z += dz / dist * step;
                }
                e.Yaw = Mathf.MoveTowardsAngle(e.Yaw, targetYaw, 420f * dt);
                e.X = Mathf.Clamp(e.X, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                e.Z = Mathf.Clamp(e.Z, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
            }
        }

        private void SeparateEnemies()
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy a = enemies[i];
                if (a.State == 2) continue;
                for (int j = i + 1; j < enemies.Count; j++)
                {
                    Enemy b = enemies[j];
                    if (b.State == 2) continue;
                    float minDist = 0.62f * (a.Scale + b.Scale);
                    float dx = b.X - a.X, dz = b.Z - a.Z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 >= minDist * minDist) continue;
                    float d = Mathf.Sqrt(d2);
                    if (d < 0.0001f) { dx = 0.1f; dz = 0.1f; d = 0.1414f; }
                    float push = (minDist - d) * 0.35f;
                    float nx = dx / d, nz = dz / d;
                    a.X = Mathf.Clamp(a.X - nx * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                    a.Z = Mathf.Clamp(a.Z - nz * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                    b.X = Mathf.Clamp(b.X + nx * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                    b.Z = Mathf.Clamp(b.Z + nz * push, -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                }
            }
        }

        private Player FindNearestAlivePlayer(float x, float z)
        {
            Player best = null;
            float bestD2 = float.MaxValue;
            foreach (KeyValuePair<int, Player> kv in players)
            {
                Player p = kv.Value;
                if (p.Dead) continue;
                float dx = p.X - x, dz = p.Z - z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    best = p;
                }
            }
            return best;
        }

        private void DamagePlayer(Player p, int damage)
        {
            if (p.Dead) return;
            p.Hp -= damage;
            p.LastHurtTime = now;
            p.RegenAcc = 0f;
            LanEvent hurt = new LanEvent();
            hurt.Type = 'P';
            hurt.A = p.Id;
            hurt.B = damage;
            hurt.X = p.X;
            hurt.Z = p.Z;
            events.Add(hurt);
            if (p.Hp <= 0)
            {
                p.Hp = 0;
                p.Dead = true;
                p.Respawn = LanGameRules.PlayerRespawnTime;
                p.AttackTimer = 0f;
                p.InputX = 0f;
                p.InputZ = 0f;
                p.Buttons = 0;
                events.Add(LanEvent.Simple('D', p.Id));
            }
        }

        private int CountAliveEnemies()
        {
            int n = 0;
            for (int i = 0; i < enemies.Count; i++) if (enemies[i].State != 2) n++;
            return n;
        }
    }
}
#endif
