using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Хост LAN-кооператива: запускает WebSocket-сервер и ведёт удалённых игроков
/// внутри реальной сцены Main. Зомби, волны, постройки и экономика считаются
/// обычными системами игры. Каждый удалённый игрок — аватар со своим WeaponSystem
/// (ветки, тиры, модели), своими ударами и своими постройками по общему складу.
/// На WebGL-клиентах экземпляр не создаётся, а статические хуки ничего не делают.
/// </summary>
public class LanHostRuntime : MonoBehaviour
{
    private sealed class EnemyTrack
    {
        public int Id;
        public float LastHp;
        public ZombieAI Ai;
    }

    private struct Credit
    {
        public int Id;
        public float Time;
    }

    public static LanHostRuntime Instance { get; private set; }

    private readonly Dictionary<int, LanRemotePlayer> remotes = new Dictionary<int, LanRemotePlayer>();
    private readonly Dictionary<EnemyHealth, EnemyTrack> enemyTracks = new Dictionary<EnemyHealth, EnemyTrack>();
    private readonly Dictionary<BuildingHealth, int> buildingIds = new Dictionary<BuildingHealth, int>();
    private readonly Dictionary<EnemyHealth, Credit> credits = new Dictionary<EnemyHealth, Credit>();
    private readonly List<string> events = new List<string>(32);
    private readonly List<LanRemotePlayer> remoteScratch = new List<LanRemotePlayer>();
    private readonly List<EnemyHealth> candidates = new List<EnemyHealth>(32);
    private readonly List<EnemyHealth> removeScratch = new List<EnemyHealth>();
    private readonly List<EnemyHealth> creditRemoveScratch = new List<EnemyHealth>();
    private readonly List<BuildingHealth> buildingRemoveScratch = new List<BuildingHealth>();

    private PlayerHealth hostHealth;
    private WeaponSystem hostWeapons;
    private CapsuleCollider hostCapsule;
    private Transform hostTransform;
    private Vector3 hostSpawn;
    private Vector3 hostLastPosition;
    private bool hostMoving;
    private bool hostRespawnActive;
    private float hostRespawnTimer;
    private int hostKills;
    private int nextEnemyId = 1;
    private int nextBuildingId = 1;
    private int lastWave = -1;
    private bool waveSubscribed;
    private int blockMask = ~0;
    private float snapshotTimer;
    private float statusTimer;
    private string connectInfo = "";
    private bool serverOk;
    private bool testHooks;
    private int autoHostBranch = -1;

    private const float BuildClearance = 1.2f;

#if !UNITY_WEBGL || UNITY_EDITOR
    private LanHostServer server;
    private readonly List<LanHostServer.Inbound> inboundScratch = new List<LanHostServer.Inbound>(16);
#endif

    public static void DamageRemote(LanRemotePlayer player, int damage)
    {
        if (Instance != null) Instance.ApplyRemoteDamage(player, damage);
    }

    public static void NotifyEnemyKilled(EnemyHealth enemy, int gold)
    {
        if (Instance != null) Instance.OnEnemyKilled(enemy, gold);
    }

    public static void NotifyPlayerDamaged(int id, float damage, Vector3 position)
    {
        if (Instance == null || id != 0 || damage <= 0f) return;
        Instance.events.Add(LanProtocol.Event(LanEventType.PlayerHit, 0, Mathf.Max(1, Mathf.RoundToInt(damage)), 0, 0,
            position.x, position.z));
    }

    public static void NotifyPlayerDied(int id, float respawn)
    {
        if (Instance == null || id != 0) return;
        Instance.hostRespawnActive = true;
        Instance.hostRespawnTimer = respawn;
        Instance.events.Add(LanProtocol.Event(LanEventType.PlayerDied, 0, 0, 0, 0, respawn, 0f));
    }

    public static void NotifyLocalAttack(PlayerAnimation.AttackStyle style, int step, bool spin, float spinDuration)
    {
        if (Instance == null) return;
        Instance.events.Add(LanProtocol.Event(LanEventType.Attack, 0, step, (int)style, spin ? 1 : 0, spinDuration, 0f));
    }

    private void Awake()
    {
        Instance = this;
        Application.runInBackground = true;
    }

    private void Start()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            Debug.LogError("[LAN] host: игрок не найден, LAN не запущен");
            return;
        }

        hostTransform = player.transform;
        hostHealth = player.GetComponent<PlayerHealth>();
        hostWeapons = player.GetComponent<WeaponSystem>();
        hostCapsule = player.GetComponent<CapsuleCollider>();
        hostSpawn = hostTransform.position;
        hostLastPosition = hostSpawn;
        blockMask = BuildBlockMask();

        string[] startupArgs = System.Environment.GetCommandLineArgs();
        testHooks = LanBootstrap.GetArg(startupArgs, "-lantest") != null;
        string hostBranchArg = LanBootstrap.GetArg(startupArgs, "-lan-host-branch");
        if (!string.IsNullOrEmpty(hostBranchArg) && int.TryParse(hostBranchArg, out int parsedBranch) &&
            parsedBranch >= 0 && parsedBranch < WeaponProgression.BranchCount)
        {
            autoHostBranch = parsedBranch;
        }

        if (autoHostBranch >= 0 && hostWeapons != null && !hostWeapons.BranchChosen)
        {
            hostWeapons.ChooseBranch((WeaponBranch)autoHostBranch);
        }

        WaveManager waves = WaveManager.Instance;
        if (waves != null)
        {
            waves.WaveCompleted += OnWaveCompleted;
            waveSubscribed = true;
            lastWave = waves.CurrentWave;
        }

        StartServer();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        WaveManager waves = WaveManager.Instance;
        if (waveSubscribed && waves != null) waves.WaveCompleted -= OnWaveCompleted;
        StopServer();
        if (serverOk) LanMode.SetHostActive(false);
    }

    private void StartServer()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        string[] args = System.Environment.GetCommandLineArgs();
        int port = 8080;
        string argPort = LanBootstrap.GetArg(args, "-lanport");
        if (!string.IsNullOrEmpty(argPort)) int.TryParse(argPort, out port);

        server = new LanHostServer(LanBootstrap.ResolveWebRoot(), port, 10);
        int actual = server.Start();
        if (actual > 0)
        {
            serverOk = true;
            connectInfo = server.GetConnectInfo();
            LanMode.SetHostActive(true);
            Debug.Log("[LAN] host started port=" + actual + " url=" + connectInfo);
        }
        else
        {
            Debug.LogError("[LAN] host failed to start on ports " + port + ".." + (port + 9));
        }
#endif
    }

    private void StopServer()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (server != null)
        {
            server.Stop();
            server = null;
        }
#endif
    }

    private void Update()
    {
        if (!serverOk || hostTransform == null) return;

        float dt = Time.deltaTime;
        float udt = Time.unscaledDeltaTime;

        PumpInbound();
        DetectWaveStart();
        UpdateHostRespawn(dt);
        UpdateRemotes(dt);
        UpdateHostMoving();

        snapshotTimer -= udt;
        if (snapshotTimer <= 0f)
        {
            snapshotTimer = LanProtocol.SnapshotInterval;
            Flush();
        }

        statusTimer -= udt;
        if (statusTimer <= 0f)
        {
            statusTimer = 1f;
            PublishStatus();
        }
    }

    private void OnGUI()
    {
        if (!serverOk) return;
        GUI.Box(new Rect(Screen.width - 560f, 8f, 552f, 26f), GUIContent.none);
        GUI.Label(new Rect(Screen.width - 552f, 10f, 540f, 22f),
            "LAN-ХОСТ  •  " + connectInfo + "  •  игроков: " + (1 + remotes.Count));
    }

    // ------------------------------------------------------------ сеть

    private void PumpInbound()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (server == null) return;
        inboundScratch.Clear();
        server.DrainInbound(inboundScratch);
        for (int i = 0; i < inboundScratch.Count; i++)
        {
            LanHostServer.Inbound m = inboundScratch[i];
            if (m.Kind == 0) OnJoin(m.Id);
            else if (m.Kind == 1) OnLeave(m.Id);
            else if (m.Text != null && m.Text.Length > 0 && m.Text[0] == 'X') OnCommand(m.Id, m.Text);
            else OnInput(m.Id, m.Text);
        }
#endif
    }

    private void PublishStatus()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (server == null) return;
        int wave = WaveManager.Instance != null ? WaveManager.Instance.CurrentWave : 0;
        server.SetStatusJson("{\"port\":" + server.Port + ",\"clients\":" + server.ClientCount +
                             ",\"players\":" + (1 + remotes.Count) + ",\"wave\":" + wave + ",\"lan\":true}");
#endif
    }

    private void Feedback(int id, string text)
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (server == null || string.IsNullOrEmpty(text)) return;
        server.SendTo(id, "M|" + text.Replace('|', '/'));
#endif
    }

    private void Flush()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (server == null) return;

        CollectEnemyHits();
        CleanupCredits();

        StringBuilder sb = new StringBuilder(8192);
        for (int i = 0; i < events.Count; i++) sb.Append(events[i]).Append('\n');
        events.Clear();

        AppendState(sb);
        AppendPlayers(sb);
        AppendEnemies(sb);
        AppendBuildings(sb);
        AppendZones(sb);

        server.Broadcast(sb.ToString());
#else
        events.Clear();
#endif
    }

    private void OnJoin(int id)
    {
        if (remotes.ContainsKey(id)) return;

        Vector3 spawn = SpawnPointFor(id);
        GameObject root = LanAvatarFactory.CreateAvatar("Remote_" + id, spawn, 0f, hostCapsule, hostWeapons);
        LanRemotePlayer remote = root.AddComponent<LanRemotePlayer>();
        remote.Id = id;
        remote.Weapons = root.GetComponent<WeaponSystem>();
        remote.Anim = root.GetComponent<PlayerAnimation>();
        remote.MaxHp = hostHealth != null ? hostHealth.EffectiveMaxHealth : 150;
        remote.Hp = remote.MaxHp;
        remote.LastPosition = spawn;
        remote.Yaw = 0f;
        root.SetActive(true);

        remotes[id] = remote;
        snapshotTimer = 0f;
        Debug.Log("[LAN] игрок " + id + " вошёл в игру");
    }

    private void OnLeave(int id)
    {
        LanRemotePlayer remote;
        if (!remotes.TryGetValue(id, out remote)) return;
        remotes.Remove(id);
        if (remote != null) Destroy(remote.gameObject);
        Debug.Log("[LAN] игрок " + id + " отключился");
    }

    private void OnInput(int id, string text)
    {
        LanRemotePlayer remote;
        if (!remotes.TryGetValue(id, out remote) || remote == null) return;
        if (string.IsNullOrEmpty(text) || text[0] != 'I') return;

        string[] parts = text.Split('|');
        if (parts.Length < 6) return;

        float dx, dz, yaw;
        int run, attack;
        if (!LanProtocol.TryF(parts[1], out dx) || !LanProtocol.TryF(parts[2], out dz) ||
            !LanProtocol.TryI(parts[3], out run) || !LanProtocol.TryI(parts[4], out attack) ||
            !LanProtocol.TryF(parts[5], out yaw)) return;

        Vector2 move = new Vector2(Mathf.Clamp(dx, -1f, 1f), Mathf.Clamp(dz, -1f, 1f));
        if (move.sqrMagnitude > 1f) move.Normalize();
        remote.MoveInput = move;
        remote.Run = run != 0;
        remote.Attack = attack != 0;
        remote.Yaw = yaw;
    }

    /// <summary>
    /// Команды игрока: X|W|ветка, X|U, X|B|тип|x|y|z|yaw, X|R|id, X|G|id, X|S.
    /// Все правила проверяет хост, клиент только просит.
    /// </summary>
    private void OnCommand(int id, string text)
    {
        LanRemotePlayer remote;
        if (!remotes.TryGetValue(id, out remote) || remote == null) return;
        if (remote.IsDead)
        {
            Feedback(id, "Вы погибли, дождитесь возрождения");
            return;
        }

        string[] p = text.Split('|');
        if (p.Length < 2) return;

        // Выбор ветки нужен даже тогда, когда хост ещё не закрыл стартовое модальное окно.
        // Остальные команды не должны менять мир поверх паузы и модальных окон хоста.
        if (GameTime.IsPaused && p[1] != "W")
        {
            Feedback(id, "Хост сейчас в меню или окне выбора; подождите");
            return;
        }

        switch (p[1])
        {
            case "W": ChooseRemoteBranch(remote, p); break;
            case "U": UpgradeRemoteTier(remote); break;
            case "B": PlaceRemoteBuilding(remote, p); break;
            case "R": ServiceRemoteBuilding(remote, p, false); break;
            case "G": ServiceRemoteBuilding(remote, p, true); break;
            case "S": UpgradeStorageFor(remote); break;
            case "T": RunTestCommand(remote, p); break;
        }
    }

    /// <summary>Только для автотестов с ключом -lantest: в обычном запуске команды игнорируются.</summary>
    private void RunTestCommand(LanRemotePlayer remote, string[] p)
    {
        if (!testHooks || p.Length < 3) return;

        if (p[2] == "kill")
        {
            ApplyRemoteDamage(remote, 999999);
        }
        else if (p[2] == "killhost" && hostHealth != null)
        {
            hostHealth.TakeDamage(999999);
        }
    }

    private void ChooseRemoteBranch(LanRemotePlayer remote, string[] p)
    {
        int branch;
        if (p.Length < 3 || !LanProtocol.TryI(p[2], out branch)) return;
        if (branch < 0 || branch >= WeaponProgression.BranchCount) return;
        if (remote.Weapons == null) return;

        if (remote.Weapons.BranchChosen)
        {
            Feedback(remote.Id, "Ветка оружия уже выбрана");
            return;
        }

        remote.Weapons.ChooseBranch((WeaponBranch)branch);
        Feedback(remote.Id, "Ветка выбрана: " + WeaponProgression.GetBranchName((WeaponBranch)branch));
    }

    private void UpgradeRemoteTier(LanRemotePlayer remote)
    {
        if (remote.Weapons == null) return;

        string reason;
        if (!remote.Weapons.CanUpgradeTier(out reason))
        {
            WeaponTierCost cost = WeaponProgression.GetCost(remote.Weapons.CurrentTier + 1);
            if (remote.Weapons.CurrentTier < WeaponProgression.MaxTier && reason.StartsWith("Не хватает"))
            {
                reason += ": нужно " + cost.gold + " зол., " + cost.wood + " дер., " + cost.stone + " кам.";
            }
            Feedback(remote.Id, reason);
            return;
        }

        if (remote.Weapons.TryUpgradeTier())
        {
            WeaponBranch branch = (WeaponBranch)remote.Weapons.CurrentBranch;
            int tier = remote.Weapons.CurrentTier;
            Feedback(remote.Id, "Оружие улучшено: " + WeaponSystem.GetTierDisplayName(branch, tier) +
                                " (тир " + tier + "/" + WeaponProgression.MaxTier + ")");
        }
        else
        {
            Feedback(remote.Id, "Не удалось улучшить оружие");
        }
    }

    private void PlaceRemoteBuilding(LanRemotePlayer remote, string[] p)
    {
        int kind;
        float x, y, z, yaw;
        if (p.Length < 7 || !LanProtocol.TryI(p[2], out kind) || !LanProtocol.TryF(p[3], out x) ||
            !LanProtocol.TryF(p[4], out y) || !LanProtocol.TryF(p[5], out z) || !LanProtocol.TryF(p[6], out yaw)) return;
        if (kind < 0 || kind >= BuildManager.BuildingTypeCount) return;

        BuildManager manager = BuildManager.Instance;
        if (manager == null) return;

        Vector3 position = new Vector3(x, y, z);
        if (IsPlayerNear(position))
        {
            Feedback(remote.Id, "Здесь стоит игрок");
            return;
        }

        string failure;
        BuildManager.BuildingType type = (BuildManager.BuildingType)kind;
        if (!manager.TryPlaceFor(type, position, yaw, out failure))
        {
            Feedback(remote.Id, failure);
            return;
        }

        Feedback(remote.Id, "Построено: " + manager.GetDisplayName(type));
    }

    private void ServiceRemoteBuilding(LanRemotePlayer remote, string[] p, bool upgrade)
    {
        int buildingId;
        if (p.Length < 3 || !LanProtocol.TryI(p[2], out buildingId)) return;

        BuildManager manager = BuildManager.Instance;
        BuildingHealth building = FindBuilding(buildingId);
        if (manager == null || building == null)
        {
            Feedback(remote.Id, "Постройка не найдена");
            return;
        }

        string failure;
        bool ok = upgrade
            ? manager.TryUpgradeBuilding(building, out failure)
            : manager.TryRepairBuilding(building, out failure);
        if (!ok) Feedback(remote.Id, failure);
    }

    private void UpgradeStorageFor(LanRemotePlayer remote)
    {
        BuildManager manager = BuildManager.Instance;
        if (manager == null) return;

        string failure;
        if (!manager.TryUpgradeStorageFor(out failure)) Feedback(remote.Id, failure);
    }

    private BuildingHealth FindBuilding(int id)
    {
        foreach (KeyValuePair<BuildingHealth, int> kv in buildingIds)
        {
            if (kv.Value == id && kv.Key != null && !kv.Key.IsDestroyed) return kv.Key;
        }
        return null;
    }

    private bool IsPlayerNear(Vector3 position)
    {
        Vector3 flat = new Vector3(position.x, 0f, position.z);
        if (hostTransform != null && !(hostHealth != null && hostHealth.IsDead))
        {
            Vector3 host = hostTransform.position;
            if (Vector3.Distance(flat, new Vector3(host.x, 0f, host.z)) < BuildClearance) return true;
        }

        foreach (KeyValuePair<int, LanRemotePlayer> kv in remotes)
        {
            LanRemotePlayer r = kv.Value;
            if (r == null || r.IsDead) continue;
            Vector3 p = r.transform.position;
            if (Vector3.Distance(flat, new Vector3(p.x, 0f, p.z)) < BuildClearance) return true;
        }

        return false;
    }

    // ------------------------------------------------------------ состояние и снапшоты

    private void AppendState(StringBuilder sb)
    {
        WaveManager waves = WaveManager.Instance;
        EconomyManager economy = EconomyManager.Instance;

        int wave = 0, alive = 0, remaining = 0, boss = 0, phase = LanProtocol.PhaseIntermission;
        float countdown = 0f;
        if (waves != null)
        {
            wave = waves.CurrentWave;
            alive = waves.AliveCount;
            remaining = waves.RemainingToSpawn;
            countdown = waves.Countdown;
            boss = waves.IsBossWave ? 1 : 0;
            switch (waves.CurrentPhase)
            {
                case WaveManager.Phase.Spawning:
                case WaveManager.Phase.Fighting:
                    phase = LanProtocol.PhaseFight;
                    break;
                case WaveManager.Phase.Stopped:
                    phase = LanProtocol.PhaseStopped;
                    break;
            }
        }

        int gold = economy != null ? economy.Gold : 0;
        int wood = economy != null ? economy.Wood : 0;
        int stone = economy != null ? economy.Stone : 0;
        int storage = economy != null ? economy.StorageTier : 0;
        float moveMult = Mathf.Max(0.2f, UpgradeSystem.MoveSpeedMultiplier);

        sb.Append("S|").Append(wave).Append('|').Append(phase).Append('|').Append(LanProtocol.F(countdown)).Append('|')
          .Append(alive).Append('|').Append(remaining).Append('|').Append(boss).Append('|')
          .Append(gold).Append('|').Append(wood).Append('|').Append(stone).Append('|').Append(LanProtocol.F(moveMult))
          .Append('|').Append(storage).Append('\n');
    }

    private void AppendPlayers(StringBuilder sb)
    {
        Vector3 hp = hostTransform.position;
        sb.Append("P|0|").Append(LanProtocol.F3(hp.x)).Append('|').Append(LanProtocol.F3(hp.y)).Append('|')
          .Append(LanProtocol.F3(hp.z)).Append('|').Append(LanProtocol.F(hostTransform.eulerAngles.y)).Append('|')
          .Append(hostHealth.CurrentHealth).Append('|').Append(hostHealth.EffectiveMaxHealth).Append('|')
          .Append(hostHealth.IsDead ? 1 : 0).Append('|').Append(LanProtocol.F(hostRespawnActive ? hostRespawnTimer : 0f))
          .Append('|').Append(hostKills).Append('|').Append(WeaponStyle(hostWeapons)).Append('|')
          .Append(hostMoving ? 1 : 0);
        AppendWeaponFields(sb, hostWeapons);
        sb.Append('\n');

        foreach (KeyValuePair<int, LanRemotePlayer> kv in remotes)
        {
            LanRemotePlayer r = kv.Value;
            if (r == null) continue;
            Vector3 p = r.transform.position;
            sb.Append("P|").Append(r.Id).Append('|').Append(LanProtocol.F3(p.x)).Append('|').Append(LanProtocol.F3(p.y)).Append('|')
              .Append(LanProtocol.F3(p.z)).Append('|').Append(LanProtocol.F(r.Yaw)).Append('|')
              .Append(r.Hp).Append('|').Append(r.MaxHp).Append('|').Append(r.IsDead ? 1 : 0).Append('|')
              .Append(LanProtocol.F(r.IsDead ? r.RespawnTimer : 0f)).Append('|').Append(r.Kills).Append('|')
              .Append(WeaponStyle(r.Weapons)).Append('|').Append(r.Moving ? 1 : 0);
            AppendWeaponFields(sb, r.Weapons);
            sb.Append('\n');
        }
    }

    private static int WeaponStyle(WeaponSystem weapons)
    {
        return weapons != null ? (int)weapons.AttackStyle : 0;
    }

    private static void AppendWeaponFields(StringBuilder sb, WeaponSystem weapons)
    {
        int branch = weapons != null ? (int)weapons.CurrentBranch : 0;
        int tier = weapons != null ? weapons.CurrentTier : 1;
        int chosen = weapons != null && weapons.BranchChosen ? 1 : 0;
        sb.Append('|').Append(branch).Append('|').Append(tier).Append('|').Append(chosen);
    }

    private void AppendEnemies(StringBuilder sb)
    {
        IReadOnlyList<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth e = enemies[i];
            if (e == null || e.IsDead) continue;

            EnemyTrack track = GetEnemyTrack(e);
            Vector3 p = e.transform.position;
            ZombieVariant variant = e.GetComponent<ZombieVariant>();
            int arch = variant != null ? (int)variant.Type : 0;
            float speed = track.Ai != null ? track.Ai.CurrentSpeed01 : 0f;
            int attackSeq = track.Ai != null ? track.Ai.AttackSequence : 0;

            sb.Append("E|").Append(track.Id).Append('|').Append(arch).Append('|')
              .Append(LanProtocol.F3(p.x)).Append('|').Append(LanProtocol.F3(p.y)).Append('|').Append(LanProtocol.F3(p.z)).Append('|')
              .Append(LanProtocol.F(e.transform.eulerAngles.y)).Append('|')
              .Append(Mathf.RoundToInt(e.CurrentHealth)).Append('|').Append(Mathf.RoundToInt(e.MaxHealth)).Append('|')
              .Append(LanProtocol.F(speed)).Append('|').Append(attackSeq).Append('|')
              .Append(LanProtocol.F(e.transform.localScale.x)).Append('|').Append(e.IsBoss ? 1 : 0).Append('\n');
        }
    }

    private void AppendBuildings(StringBuilder sb)
    {
        IReadOnlyList<BuildingHealth> buildings = BuildingHealth.ActiveBuildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingHealth b = buildings[i];
            if (b == null || b.IsDestroyed) continue;

            int id;
            if (!buildingIds.TryGetValue(b, out id))
            {
                id = nextBuildingId++;
                buildingIds[b] = id;
            }

            Vector3 p = b.transform.position;
            sb.Append("B|").Append(id).Append('|').Append((int)b.Kind).Append('|').Append(b.Level).Append('|')
              .Append(LanProtocol.F3(p.x)).Append('|').Append(LanProtocol.F3(p.y)).Append('|').Append(LanProtocol.F3(p.z)).Append('|')
              .Append(LanProtocol.F(b.transform.eulerAngles.y)).Append('|')
              .Append(Mathf.RoundToInt(b.CurrentHealth)).Append('|').Append(Mathf.RoundToInt(b.MaxHealth)).Append('\n');
        }

        buildingRemoveScratch.Clear();
        foreach (KeyValuePair<BuildingHealth, int> kv in buildingIds)
        {
            if (kv.Key == null || kv.Key.IsDestroyed) buildingRemoveScratch.Add(kv.Key);
        }
        for (int i = 0; i < buildingRemoveScratch.Count; i++) buildingIds.Remove(buildingRemoveScratch[i]);
    }

    private void AppendZones(StringBuilder sb)
    {
        IReadOnlyList<BuildZone> zones = BuildZone.ActiveZones;
        for (int i = 0; i < zones.Count; i++)
        {
            BuildZone z = zones[i];
            if (z == null) continue;
            Vector3 c = z.Center;
            sb.Append("Z|").Append((int)z.Kind).Append('|').Append(LanProtocol.F3(c.x)).Append('|')
              .Append(LanProtocol.F3(c.z)).Append('|').Append(LanProtocol.F(z.HalfSize)).Append('\n');
        }
    }

    private EnemyTrack GetEnemyTrack(EnemyHealth e)
    {
        EnemyTrack track;
        if (enemyTracks.TryGetValue(e, out track)) return track;

        track = new EnemyTrack
        {
            Id = nextEnemyId++,
            LastHp = e.CurrentHealth,
            Ai = e.GetComponent<ZombieAI>()
        };
        enemyTracks[e] = track;
        return track;
    }

    private void CollectEnemyHits()
    {
        removeScratch.Clear();
        foreach (KeyValuePair<EnemyHealth, EnemyTrack> kv in enemyTracks)
        {
            EnemyHealth e = kv.Key;
            EnemyTrack track = kv.Value;
            if (e == null)
            {
                removeScratch.Add(e);
                continue;
            }

            float hp = e.CurrentHealth;
            float lost = track.LastHp - hp;
            if (lost >= 0.5f)
            {
                Vector3 p = e.transform.position;
                events.Add(LanProtocol.Event(LanEventType.EnemyHit, track.Id, Mathf.RoundToInt(lost), 0, 0, p.x, p.z));
            }
            track.LastHp = hp;

            if (e.IsDead) removeScratch.Add(e);
        }

        for (int i = 0; i < removeScratch.Count; i++) enemyTracks.Remove(removeScratch[i]);
    }

    private void CleanupCredits()
    {
        if (credits.Count == 0) return;
        creditRemoveScratch.Clear();
        foreach (KeyValuePair<EnemyHealth, Credit> kv in credits)
        {
            if (kv.Key == null || Time.time - kv.Value.Time > LanProtocol.KillCreditWindow) creditRemoveScratch.Add(kv.Key);
        }
        for (int i = 0; i < creditRemoveScratch.Count; i++) credits.Remove(creditRemoveScratch[i]);
    }

    // ------------------------------------------------------------ волны и события

    private void OnWaveCompleted(int wave)
    {
        events.Add(LanProtocol.Event(LanEventType.WaveComplete, wave, 0, 0, 0, 0f, 0f));
    }

    private void DetectWaveStart()
    {
        WaveManager waves = WaveManager.Instance;
        if (waves == null) return;
        if (waves.CurrentWave == lastWave) return;

        lastWave = waves.CurrentWave;
        if (lastWave > 0)
        {
            events.Add(LanProtocol.Event(LanEventType.WaveStart, lastWave, waves.IsBossWave ? 1 : 0, 0, 0, 0f, 0f));
        }
    }

    // ------------------------------------------------------------ хост

    private void UpdateHostRespawn(float dt)
    {
        if (!hostRespawnActive) return;

        hostRespawnTimer -= dt;
        if (hostRespawnTimer > 0f) return;

        hostRespawnActive = false;
        if (hostHealth != null && hostHealth.IsDead)
        {
            hostHealth.Revive(false);
            events.Add(LanProtocol.Event(LanEventType.PlayerRevived, 0, 0, 0, 0, 0f, 0f));
        }
    }

    private void UpdateHostMoving()
    {
        Vector3 p = hostTransform.position;
        hostMoving = (p - hostLastPosition).sqrMagnitude > 0.0004f;
        hostLastPosition = p;
    }

    private void OnEnemyKilled(EnemyHealth enemy, int gold)
    {
        int killer = 0;
        Credit credit;
        if (credits.TryGetValue(enemy, out credit))
        {
            if (Time.time - credit.Time <= LanProtocol.KillCreditWindow) killer = credit.Id;
            credits.Remove(enemy);
        }

        if (killer == 0)
        {
            hostKills++;
        }
        else
        {
            LanRemotePlayer remote;
            if (remotes.TryGetValue(killer, out remote) && remote != null) remote.Kills++;
        }

        int arch = 0;
        ZombieVariant variant = enemy.GetComponent<ZombieVariant>();
        if (variant != null) arch = (int)variant.Type;

        Vector3 p = enemy.transform.position;
        events.Add(LanProtocol.Event(LanEventType.Kill, killer, gold, arch, enemy.IsBoss ? 1 : 0, p.x, p.z));
    }

    private void ApplyRemoteDamage(LanRemotePlayer remote, int damage)
    {
        if (remote == null || remote.IsDead || damage <= 0) return;
        if (Time.time < remote.InvulnerableUntil) return;

        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(damage * (1f - Mathf.Clamp(UpgradeSystem.PlayerDamageResistance, 0f, 0.75f))));
        remote.Hp = Mathf.Max(0, remote.Hp - finalDamage);
        remote.LastDamageTime = Time.time;
        remote.RegenTimer = 0f;

        Vector3 p = remote.transform.position;
        events.Add(LanProtocol.Event(LanEventType.PlayerHit, remote.Id, finalDamage, 0, 0, p.x, p.z));

        if (remote.Hp <= 0) KillRemote(remote);
    }

    private void KillRemote(LanRemotePlayer remote)
    {
        remote.IsDead = true;
        remote.Hp = 0;
        remote.RespawnTimer = LanProtocol.RespawnTime;
        remote.Attack = false;
        remote.MoveInput = Vector2.zero;
        if (remote.Anim != null) remote.Anim.TriggerDeath();
        events.Add(LanProtocol.Event(LanEventType.PlayerDied, remote.Id, 0, 0, 0, LanProtocol.RespawnTime, 0f));
    }

    private void RespawnRemote(LanRemotePlayer remote)
    {
        remote.IsDead = false;
        remote.Hp = remote.MaxHp;
        remote.RespawnTimer = 0f;
        remote.RegenTimer = 0f;
        remote.LastDamageTime = -999f;
        remote.InvulnerableUntil = Time.time + 3f;
        remote.transform.position = SpawnPointFor(remote.Id);
        if (remote.Anim != null) remote.Anim.ResetForRevive();
        events.Add(LanProtocol.Event(LanEventType.PlayerRevived, remote.Id, 0, 0, 0, 0f, 0f));
    }

    private void UpdateRemotes(float dt)
    {
        if (remotes.Count == 0) return;
        if (GameTime.IsPaused) return;

        int maxHp = hostHealth != null ? hostHealth.EffectiveMaxHealth : 150;
        remoteScratch.Clear();
        foreach (KeyValuePair<int, LanRemotePlayer> kv in remotes)
        {
            if (kv.Value != null) remoteScratch.Add(kv.Value);
        }

        for (int i = 0; i < remoteScratch.Count; i++)
        {
            LanRemotePlayer r = remoteScratch[i];

            if (r.MaxHp != maxHp)
            {
                if (maxHp > r.MaxHp) r.Hp += maxHp - r.MaxHp;
                r.MaxHp = maxHp;
                r.Hp = Mathf.Min(r.Hp, r.MaxHp);
            }

            if (r.IsDead)
            {
                r.RespawnTimer -= dt;
                if (r.RespawnTimer <= 0f) RespawnRemote(r);
                continue;
            }

            if (hostHealth != null && r.Hp < r.MaxHp && Time.time - r.LastDamageTime >= hostHealth.regenDelay)
            {
                float rate = Mathf.Max(0.01f, hostHealth.healthRegenRate * UpgradeSystem.RegenMultiplier);
                r.RegenTimer += dt;
                if (r.RegenTimer >= 1f / rate)
                {
                    r.RegenTimer = 0f;
                    r.Hp = Mathf.Min(r.Hp + 1, r.MaxHp);
                }
            }

            bool moving = r.MoveInput.sqrMagnitude > 0.0025f;
            r.Moving = moving;
            if (moving)
            {
                float speed = LanProtocol.MoveSpeed * (r.Run ? LanProtocol.RunMultiplier : 1f) *
                              Mathf.Max(0.2f, UpgradeSystem.MoveSpeedMultiplier);
                Vector3 delta = new Vector3(r.MoveInput.x, 0f, r.MoveInput.y) * speed * dt;
                MoveWithCollision(r.transform, delta);
            }

            r.transform.rotation = Quaternion.Euler(0f, r.Yaw, 0f);

            if (r.Anim != null)
            {
                r.Anim.SetMovement(moving ? (r.Run ? 1f : 0.5f) : 0f, r.Run && moving);
            }

            if (r.Attack && Time.time >= r.NextAttackTime) PerformRemoteAttack(r);
        }
    }

    private void PerformRemoteAttack(LanRemotePlayer remote)
    {
        WeaponSystem weapons = remote.Weapons;
        if (weapons == null || weapons.CurrentWeapon == null || !weapons.BranchChosen) return;

        WeaponSystem.WeaponDefinition definition = weapons.CurrentWeapon;
        int comboLength = Mathf.Max(1, weapons.ComboLength);
        int step = Time.time - remote.LastComboTime <= weapons.ComboResetWindow
            ? (remote.ComboStep + 1) % comboLength
            : 0;
        WeaponComboStep comboStep = weapons.GetComboStep(step);
        bool finisher = weapons.IsFinisherStep(step);
        bool spin = weapons.ShouldSpin(step);
        float spinDuration = weapons.CurrentSpinDuration;
        PlayerAnimation.AttackStyle style = weapons.AttackStyle;
        bool bow = style == PlayerAnimation.AttackStyle.Bow || definition.ranged;

        remote.ComboStep = step;
        remote.LastComboTime = Time.time;
        float cooldown = weapons.GetStepCooldown(step);
        if (bow) cooldown = Mathf.Max(0.72f, cooldown);
        remote.NextAttackTime = Time.time + Mathf.Max(0.1f, cooldown);

        events.Add(LanProtocol.Event(LanEventType.Attack, remote.Id, step, (int)style, spin ? 1 : 0, spinDuration, 0f));
        if (remote.Anim != null) remote.Anim.TriggerCombo(style, step, spin, spinDuration);

        PlayerBuffs buffs = PlayerBuffs.Instance;
        float damage = definition.damage * UpgradeSystem.DamageMultiplier *
                       (buffs != null ? Mathf.Max(1f, buffs.DamageMultiplier) : 1f);
        if (buffs != null && buffs.DualWieldActive && !definition.ranged) damage *= 2f;
        damage *= Mathf.Max(0.35f, comboStep.damageMultiplier);
        if (finisher) damage *= weapons.CurrentFinisherDamageMultiplier;

        float radius = bow ? 9f : weapons.GetEffectiveRadius(weapons.CurrentIndex) * Mathf.Max(0.35f, comboStep.radiusMultiplier);
        float arc = bow ? 40f : Mathf.Clamp(definition.attackArc * Mathf.Max(0.35f, comboStep.arcMultiplier), 30f, 360f);
        if (spin) arc = 360f;
        int maxTargets = bow ? 1 : weapons.GetEffectiveMaxTargets(weapons.CurrentIndex);

        DamageType type = weapons.CurrentDamageType;
        if (buffs != null && buffs.FireWeaponActive) type = DamageType.Fire;

        Vector3 origin = remote.transform.position;
        Vector3 forward = Quaternion.Euler(0f, remote.Yaw, 0f) * Vector3.forward;

        candidates.Clear();
        IReadOnlyList<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth e = enemies[i];
            if (e == null || e.IsDead) continue;

            Vector3 to = e.AimPoint - origin;
            if (to.magnitude > radius) continue;

            Vector3 flat = new Vector3(to.x, 0f, to.z);
            if (arc < 359f && flat.sqrMagnitude > 0.0001f && Vector3.Angle(forward, flat) > arc * 0.5f) continue;

            candidates.Add(e);
        }

        candidates.Sort((a, b) => (a.AimPoint - origin).sqrMagnitude.CompareTo((b.AimPoint - origin).sqrMagnitude));
        int limit = maxTargets > 0 ? Mathf.Min(maxTargets, candidates.Count) : candidates.Count;

        GameBalanceConfig balance = GameBalanceConfig.Load();
        bool greatsword = definition.damageType == DamageType.Slashing && definition.maxTargets >= 5;
        bool hammer = definition.damageType == DamageType.Blunt && definition.spinAttack;

        for (int i = 0; i < limit; i++)
        {
            EnemyHealth e = candidates[i];
            if (e == null || e.IsDead) continue;

            float finalDamage = damage;
            if (greatsword && e.IsSlowed) finalDamage *= 1f + Mathf.Max(0f, balance.greatswordTrapBonus);
            if (hammer && e.IsStunned) finalDamage *= 1f + Mathf.Max(0f, balance.hammerStunnedBonus);

            Vector3 dir = e.AimPoint - origin;
            credits[e] = new Credit { Id = remote.Id, Time = Time.time };
            e.TakeDamage(new DamageInfo
            {
                amount = finalDamage,
                type = type,
                point = e.AimPoint,
                direction = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up,
                armorPierce = weapons.CurrentArmorPierce,
                shieldPierce = weapons.CurrentShieldPierce,
                staggerMultiplier = Mathf.Max(0.35f, comboStep.staggerMultiplier),
                isFinisher = finisher
            });

            if (buffs != null && buffs.FrostWeaponActive) e.Freeze(buffs.FrostHitFreezeDuration);
        }
    }

    // ------------------------------------------------------------ геометрия

    private Vector3 SpawnPointFor(int id)
    {
        float angle = id * 1.7f;
        Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.8f;
        return hostSpawn + offset;
    }

    private static int BuildBlockMask()
    {
        int mask = ~0;
        string[] ignored = { "Player", "Ragdoll", "Enemy", "UI", "Ignore Raycast" };
        for (int i = 0; i < ignored.Length; i++)
        {
            int layer = LayerMask.NameToLayer(ignored[i]);
            if (layer >= 0) mask &= ~(1 << layer);
        }
        return mask;
    }

    private void MoveWithCollision(Transform t, Vector3 delta)
    {
        if (delta.sqrMagnitude < 1e-8f) return;

        if (!Blocked(t.position, delta))
        {
            t.position += delta;
            return;
        }

        Vector3 dx = new Vector3(delta.x, 0f, 0f);
        if (!Blocked(t.position, dx)) t.position += dx;

        Vector3 dz = new Vector3(0f, 0f, delta.z);
        if (!Blocked(t.position, dz)) t.position += dz;
    }

    private bool Blocked(Vector3 position, Vector3 delta)
    {
        float dist = delta.magnitude;
        if (dist < 1e-5f) return false;
        Vector3 origin = position + Vector3.down * 0.35f;
        return Physics.SphereCast(origin, 0.35f, delta / dist, out RaycastHit hit, dist + 0.02f, blockMask,
            QueryTriggerInteraction.Ignore);
    }
}
