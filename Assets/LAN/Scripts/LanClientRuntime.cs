using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>
/// WebGL-клиент LAN-кооператива. Работает в настоящей сцене Main: отключает
/// игровые системы хоста, управляет локальным персонажем (предсказание движения),
/// показывает зомби, постройки и других игроков по снапшотам хоста и выводит LAN-HUD.
/// Оружие и строительство личные: клиент присылает команды, хост их проверяет.
/// </summary>
public class LanClientRuntime : MonoBehaviour
{
    private const float RetryDelay = 2.5f;
    private const float AttackCadence = 0.5f;
    private const float FacingLockTime = 0.55f;
    private const int MaxFloaters = 48;
    private const int BranchButtons = 4;
    private const int BuildButtons = 6;

    private sealed class PlayerRec
    {
        public int Id;
        public Vector3 Pos;
        public float Yaw;
        public int Hp;
        public int MaxHp;
        public bool Dead;
        public float Respawn;
        public int Kills;
        public int Style;
        public bool Moving;
        public int Branch;
        public int Tier = 1;
        public bool Chosen;
    }

    private sealed class AvatarView
    {
        public GameObject Root;
        public PlayerAnimation Anim;
        public WeaponSystem Weapons;
        public Vector3 Target;
        public float TargetYaw;
        public bool Dead;
    }

    private sealed class EnemyView
    {
        public GameObject Root;
        public Animator Anim;
        public int Type;
        public bool Boss;
        public float Hp;
        public float MaxHp;
        public Vector3 Target;
        public float TargetYaw;
        public float Speed;
        public int AttackSeq;
        public float Scale;
    }

    private sealed class BuildingView
    {
        public GameObject Root;
        public int Kind;
        public int Level;
        public float Hp;
        public float MaxHp;
        public Vector3 Pos;
        public float Yaw;
    }

    private sealed class Floater
    {
        public Vector3 World;
        public string Text;
        public Color Color;
        public float Age;
        public float Life;
    }

    public static void Setup()
    {
        DisableAll<WaveManager>();
        DisableAll<EnemySpawner>();
        DisableAll<GridZoneSpawner>();
        DisableAll<BuildManager>();
        DisableAll<EconomyManager>();
        DisableAll<PlayerController>();
        DisableAll<PlayerHealth>();
        DisableAll<ThrowingKnifeSystem>();
        DisableAll<KnifeDropSystem>();
        DisableAll<MeleeWeapon>();
        DisableAll<SwordTriggerDamage>();
        DisableAll<AnimationEventReceiver>();

        WeaponSystem[] weaponSystems = UnityEngine.Object.FindObjectsByType<WeaponSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < weaponSystems.Length; i++)
        {
            if (weaponSystems[i] != null) weaponSystems[i].IsRemote = true;
        }

        GameObject holder = new GameObject("LanClientRuntime");
        holder.AddComponent<LanClientRuntime>();
    }

    private static void DisableAll<T>() where T : Behaviour
    {
        T[] items = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] != null) items[i].enabled = false;
        }
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void LanWs_Connect(string url);
    [DllImport("__Internal")] private static extern int LanWs_State();
    [DllImport("__Internal")] private static extern int LanWs_Send(string msg);
    [DllImport("__Internal")] private static extern string LanWs_Poll();
#endif

    private readonly Dictionary<int, PlayerRec> players = new Dictionary<int, PlayerRec>();
    private readonly Dictionary<int, AvatarView> avatars = new Dictionary<int, AvatarView>();
    private readonly Dictionary<int, EnemyView> enemies = new Dictionary<int, EnemyView>();
    private readonly Dictionary<int, BuildingView> buildings = new Dictionary<int, BuildingView>();
    private readonly List<Floater> floaters = new List<Floater>();
    private readonly HashSet<int> seenPlayers = new HashSet<int>();
    private readonly HashSet<int> seenEnemies = new HashSet<int>();
    private readonly HashSet<int> seenBuildings = new HashSet<int>();
    private readonly List<int> removeScratch = new List<int>();
    private readonly List<Rect> uiRects = new List<Rect>();
    private BuildZone[] clientZones = new BuildZone[0];

    private string wsUrl = "";
    private int wsState;
    private float retryTimer;
    private int localId = -1;
    private bool hasState;
    private string statusText = "Подключение...";

    private int wave;
    private int phase;
    private float countdown;
    private int alive;
    private int remaining;
    private bool bossWave;
    private int gold;
    private int wood;
    private int stone;
    private int storageTier;
    private float moveMult = 1f;

    private GameObject localRoot;
    private PlayerAnimation localAnim;
    private WeaponSystem localWeapons;
    private CameraFollow follow;
    private Camera cam;
    private Vector3 predicted;
    private float predictedYaw;
    private bool predictionReady;
    private bool localWasDead;
    private int localCombo = -1;
    private float localComboTime = -999f;
    private float nextLocalAttack;
    private float facingLockUntil;
    private float sendTimer;
    private bool lastSentAttack;

    private Vector2 moveInput;
    private Vector3 worldMove;
    private bool runHeld;
    private bool runToggle;
    private bool attackHeld;
    private bool touchMode;
    private int moveFinger = -1;
    private Vector2 moveAnchor;
    private int lookFinger = -1;

    private bool buildMode;
    private int buildKind;
    private float buildYaw;
    private GameObject ghost;
    private int ghostKind = -1;
    private Vector3 ghostPos;
    private bool ghostOk;
    private string ghostReason;
    private bool touchPlaceRequested;
    private Vector2 touchPointer;
    private bool touchPointerValid;
    private bool mousePointerSeen;
    private Vector3 lastMousePosition;
    private MaterialPropertyBlock tintBlock;

    private string banner = "";
    private float bannerTime;
    private string feed = "Волновая оборона: держитесь вместе!";
    private float feedTime = 5f;
    private float hitVignette;

    private GUIStyle titleStyle;
    private GUIStyle textStyle;
    private GUIStyle smallStyle;
    private GUIStyle boldStyle;
    private GUIStyle bannerStyle;
    private GUIStyle buttonStyle;
    private GUIStyle wrapStyle;
    private Texture2D panelTexture;
    private Texture2D whiteTexture;
    private Texture2D buttonTexture;
    private Texture2D buttonActiveTexture;
    private Font hudFont;
    private float fontScale = 1f;

    private void Awake()
    {
        Application.targetFrameRate = 60;
        Application.runInBackground = true;
        touchMode = Input.touchSupported;
    }

    private void Start()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            localRoot = player;
            localAnim = player.GetComponent<PlayerAnimation>();
            localWeapons = player.GetComponent<WeaponSystem>();
            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null) rb.isKinematic = true;
            predicted = player.transform.position;
            predictedYaw = player.transform.eulerAngles.y;
        }

        follow = FindFirstObjectByType<CameraFollow>();
        cam = Camera.main;
        lastMousePosition = Input.mousePosition;
        clientZones = UnityEngine.Object.FindObjectsByType<BuildZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);

#if UNITY_WEBGL && !UNITY_EDITOR
        wsUrl = ResolveWebSocketUrl();
        statusText = "Подключение: " + wsUrl;
        LanWs_Connect(wsUrl);
#else
        statusText = "LAN-клиент работает только в WebGL-сборке";
#endif
    }

    private void OnDestroy()
    {
        if (panelTexture != null) Destroy(panelTexture);
        if (whiteTexture != null) Destroy(whiteTexture);
        if (buttonTexture != null) Destroy(buttonTexture);
        if (buttonActiveTexture != null) Destroy(buttonActiveTexture);
        DestroyGhost();
        BuildZone.ClientPreviewKind = BuildZoneKind.None;
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        float gameDt = Mathf.Min(Time.deltaTime, 0.1f);

        if (cam == null) cam = Camera.main;
        if (follow == null) follow = FindFirstObjectByType<CameraFollow>();

        PollSocket(dt);
        ReadInput(gameDt);
        HandleHotkeys();
        UpdateLocalPlayer(gameDt);
        UpdateBuildGhost();
        SendInput(dt);
        UpdateAvatars(gameDt);
        UpdateEnemies(gameDt);
        UpdateBuildings(gameDt);
        UpdateFloaters(dt);
        UpdateTimers(dt);
    }

    // ------------------------------------------------------------ сеть

    private void PollSocket(float dt)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        wsState = LanWs_State();
        if (wsState == 1)
        {
            statusText = "Подключено к хосту";
            int processed = 0;
            while (processed < 128)
            {
                string message = LanWs_Poll();
                if (string.IsNullOrEmpty(message)) break;
                HandleMessage(message);
                processed++;
            }
        }
        else
        {
            statusText = wsState == 0 ? "Подключение к хосту..." : "Связь потеряна, переподключение...";
            retryTimer -= dt;
            if (wsState == 2 && retryTimer <= 0f)
            {
                retryTimer = RetryDelay;
                LanWs_Connect(wsUrl);
            }
        }
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    private static string ResolveWebSocketUrl()
    {
        string page = Application.absoluteURL;
        if (!string.IsNullOrEmpty(page))
        {
            try
            {
                System.Uri uri = new System.Uri(page);
                string scheme = uri.Scheme == "https" ? "wss" : "ws";
                return scheme + "://" + uri.Authority + "/ws";
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LAN] absoluteURL parse failed: " + e.Message);
            }
        }
        return "ws://127.0.0.1:8080/ws";
    }
#endif

    private void SendCommand(string msg)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (wsState == 1) LanWs_Send(msg);
#endif
    }

    private void HandleMessage(string message)
    {
        string[] lines = message.Split('\n');
        bool snapshot = false;
        seenPlayers.Clear();
        seenEnemies.Clear();
        seenBuildings.Clear();

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            if (line.Length < 3) continue;
            switch (line[0])
            {
                case 'W':
                    HandleWelcome(line);
                    break;
                case 'S':
                    ParseState(line);
                    snapshot = true;
                    break;
                case 'P':
                    ParsePlayer(line);
                    break;
                case 'E':
                    ParseEnemy(line);
                    break;
                case 'B':
                    ParseBuilding(line);
                    break;
                case 'Z':
                    ParseZone(line);
                    break;
                case 'V':
                    ParseEvent(line);
                    break;
                case 'M':
                    SetFeed(line.Substring(2));
                    break;
            }
        }

        if (snapshot)
        {
            hasState = true;
            RemoveMissingPlayers();
            RemoveMissing(enemies, seenEnemies, DestroyEnemy);
            RemoveMissing(buildings, seenBuildings, DestroyBuilding);
        }
    }

    private void HandleWelcome(string line)
    {
        string[] parts = line.Split('|');
        int id;
        if (parts.Length < 2 || !LanProtocol.TryI(parts[1], out id)) return;

        localId = id;
        predictionReady = false;
        Debug.Log("[LAN] welcome id=" + id);
    }

    private void ParseState(string line)
    {
        string[] f = line.Split('|');
        if (f.Length < 11) return;
        LanProtocol.TryI(f[1], out wave);
        LanProtocol.TryI(f[2], out phase);
        LanProtocol.TryF(f[3], out countdown);
        LanProtocol.TryI(f[4], out alive);
        LanProtocol.TryI(f[5], out remaining);
        int boss;
        if (LanProtocol.TryI(f[6], out boss)) bossWave = boss != 0;
        LanProtocol.TryI(f[7], out gold);
        LanProtocol.TryI(f[8], out wood);
        LanProtocol.TryI(f[9], out stone);
        LanProtocol.TryF(f[10], out moveMult);
        if (f.Length > 11) LanProtocol.TryI(f[11], out storageTier);
    }

    private void ParsePlayer(string line)
    {
        string[] f = line.Split('|');
        if (f.Length < 13) return;

        int id;
        if (!LanProtocol.TryI(f[1], out id)) return;

        PlayerRec rec;
        if (!players.TryGetValue(id, out rec))
        {
            rec = new PlayerRec { Id = id };
            players[id] = rec;
        }

        float x, y, z, yaw, respawn;
        int hp, maxHp, dead, kills, style, moving;
        if (!LanProtocol.TryF(f[2], out x) || !LanProtocol.TryF(f[3], out y) || !LanProtocol.TryF(f[4], out z) ||
            !LanProtocol.TryF(f[5], out yaw) || !LanProtocol.TryI(f[6], out hp) || !LanProtocol.TryI(f[7], out maxHp) ||
            !LanProtocol.TryI(f[8], out dead) || !LanProtocol.TryF(f[9], out respawn) ||
            !LanProtocol.TryI(f[10], out kills) || !LanProtocol.TryI(f[11], out style) ||
            !LanProtocol.TryI(f[12], out moving)) return;

        rec.Pos = new Vector3(x, y, z);
        rec.Yaw = yaw;
        rec.Hp = hp;
        rec.MaxHp = Mathf.Max(1, maxHp);
        rec.Dead = dead != 0;
        rec.Respawn = respawn;
        rec.Kills = kills;
        rec.Style = style;
        rec.Moving = moving != 0;

        if (f.Length >= 16)
        {
            int branch, tier, chosen;
            if (LanProtocol.TryI(f[13], out branch)) rec.Branch = branch;
            if (LanProtocol.TryI(f[14], out tier)) rec.Tier = Mathf.Clamp(tier, 1, WeaponProgression.MaxTier);
            if (LanProtocol.TryI(f[15], out chosen)) rec.Chosen = chosen != 0;
        }

        seenPlayers.Add(id);
    }

    private void ParseEnemy(string line)
    {
        string[] f = line.Split('|');
        if (f.Length < 13) return;

        int id, arch, hp, maxHp, attackSeq, boss;
        float x, y, z, yaw, speed, scale;
        if (!LanProtocol.TryI(f[1], out id) || !LanProtocol.TryI(f[2], out arch) ||
            !LanProtocol.TryF(f[3], out x) || !LanProtocol.TryF(f[4], out y) || !LanProtocol.TryF(f[5], out z) ||
            !LanProtocol.TryF(f[6], out yaw) || !LanProtocol.TryI(f[7], out hp) || !LanProtocol.TryI(f[8], out maxHp) ||
            !LanProtocol.TryF(f[9], out speed) || !LanProtocol.TryI(f[10], out attackSeq) ||
            !LanProtocol.TryF(f[11], out scale) || !LanProtocol.TryI(f[12], out boss)) return;

        seenEnemies.Add(id);
        EnemyView view;
        Vector3 pos = new Vector3(x, y, z);
        if (!enemies.TryGetValue(id, out view))
        {
            view = CreateEnemyView(arch, boss != 0, pos, yaw, scale);
            if (view == null) return;
            view.AttackSeq = attackSeq;
            enemies[id] = view;
        }

        view.Type = arch;
        view.Boss = boss != 0;
        view.Hp = hp;
        view.MaxHp = Mathf.Max(1, maxHp);
        view.Target = pos;
        view.TargetYaw = yaw;
        view.Speed = speed;
        view.Scale = scale;

        if (attackSeq > view.AttackSeq)
        {
            view.AttackSeq = attackSeq;
            if (view.Anim != null) view.Anim.SetTrigger("Attack");
        }
    }

    private void ParseBuilding(string line)
    {
        string[] f = line.Split('|');
        if (f.Length < 10) return;

        int id, kind, level, hp, maxHp;
        float x, y, z, yaw;
        if (!LanProtocol.TryI(f[1], out id) || !LanProtocol.TryI(f[2], out kind) || !LanProtocol.TryI(f[3], out level) ||
            !LanProtocol.TryF(f[4], out x) || !LanProtocol.TryF(f[5], out y) || !LanProtocol.TryF(f[6], out z) ||
            !LanProtocol.TryF(f[7], out yaw) || !LanProtocol.TryI(f[8], out hp) || !LanProtocol.TryI(f[9], out maxHp)) return;

        seenBuildings.Add(id);
        BuildingView view;
        Vector3 pos = new Vector3(x, y, z);
        if (buildings.TryGetValue(id, out view) && (view.Kind != kind || view.Level != level))
        {
            DestroyBuilding(view);
            buildings.Remove(id);
            view = null;
        }

        if (view == null)
        {
            view = new BuildingView { Kind = kind, Level = level, Pos = pos, Yaw = yaw };
            view.Root = CreateBuildingRoot(kind, level, pos, yaw);
            buildings[id] = view;
        }

        view.Pos = pos;
        view.Yaw = yaw;
        view.Hp = hp;
        view.MaxHp = Mathf.Max(1, maxHp);
    }

    private void ParseZone(string line)
    {
        string[] f = line.Split('|');
        if (f.Length < 4) return;

        int kind;
        float x, z;
        if (!LanProtocol.TryI(f[1], out kind) || !LanProtocol.TryF(f[2], out x) || !LanProtocol.TryF(f[3], out z)) return;
        if (kind < 1 || kind > 2) return;

        // Сопоставляем по ближайшей зоне того же типа: порядок объектов на клиенте
        // и хосте может отличаться, а повторные снапшоты не должны множить сдвиги.
        BuildZone best = null;
        float bestSqr = float.MaxValue;
        for (int i = 0; i < clientZones.Length; i++)
        {
            BuildZone zone = clientZones[i];
            if (zone == null || (int)zone.Kind != kind) continue;

            Vector3 p = zone.transform.position;
            float dx = p.x - x;
            float dz = p.z - z;
            float sqr = dx * dx + dz * dz;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = zone;
            }
        }

        if (best != null)
        {
            Vector3 p = best.transform.position;
            best.transform.position = new Vector3(x, p.y, z);
        }
    }

    private void ParseEvent(string line)
    {
        string[] f = line.Split('|');
        if (f.Length < 8) return;

        char type = f[1].Length > 0 ? f[1][0] : '?';
        int a, b, c, d;
        float x, z;
        LanProtocol.TryI(f[2], out a);
        LanProtocol.TryI(f[3], out b);
        LanProtocol.TryI(f[4], out c);
        LanProtocol.TryI(f[5], out d);
        LanProtocol.TryF(f[6], out x);
        LanProtocol.TryF(f[7], out z);

        switch (type)
        {
            case LanEventType.WaveStart:
                banner = b != 0 ? "ВОЛНА " + a + " — МИНИ-БОСС!" : "ВОЛНА " + a;
                bannerTime = 2.4f;
                SetFeed("Волна " + a + " началась!");
                break;
            case LanEventType.WaveComplete:
                banner = "ВОЛНА " + a + " ОТБИТА";
                bannerTime = 2.2f;
                SetFeed("Передышка: оружие и постройки — между волнами");
                break;
            case LanEventType.PlayerDied:
                if (a == localId)
                {
                    SetFeed("Вы погибли • возрождение через " + Mathf.CeilToInt(x) + " с");
                }
                else
                {
                    SetFeed("Игрок " + a + " погиб • возрождение через " + Mathf.CeilToInt(x) + " с");
                }
                break;
            case LanEventType.PlayerRevived:
                SetFeed(a == localId ? "Вы вернулись в бой" : "Игрок " + a + " вернулся в бой");
                break;
            case LanEventType.Kill:
                AddFloater(x, z, "+" + b + " зол.", new Color(0.55f, 1f, 0.65f, 1f));
                if (a == localId) SetFeed("Вы убили: " + ZombieName(c, d != 0) + " • +" + b + " зол.");
                else if (a == 0) SetFeed("Хост убил: " + ZombieName(c, d != 0) + " • +" + b + " зол.");
                else SetFeed("Игрок " + a + " убил: " + ZombieName(c, d != 0) + " • +" + b + " зол.");
                break;
            case LanEventType.Attack:
                if (a != localId)
                {
                    AvatarView av;
                    if (avatars.TryGetValue(a, out av) && av.Anim != null)
                    {
                        av.Anim.TriggerCombo((PlayerAnimation.AttackStyle)Mathf.Clamp(c, 0, 3), b, d != 0, Mathf.Max(0.2f, x));
                    }
                }
                break;
            case LanEventType.EnemyHit:
                if (b > 0) AddFloater(x, z, "-" + b, new Color(1f, 0.86f, 0.35f, 1f));
                break;
            case LanEventType.PlayerHit:
                if (b > 0) AddFloater(x, z, "-" + b, new Color(1f, 0.42f, 0.36f, 1f));
                if (a == localId) hitVignette = 0.85f;
                break;
        }
    }

    private static string ZombieName(int arch, bool boss)
    {
        if (boss) return "Мини-босс";
        return ZombieArchetypeInfo.Name((ZombieArchetype)Mathf.Clamp(arch, 0, 6));
    }

    private void SetFeed(string text)
    {
        feed = text;
        feedTime = 4f;
    }

    private void AddFloater(float x, float z, string text, Color color)
    {
        floaters.Add(new Floater
        {
            World = new Vector3(x, 1.8f, z),
            Text = text,
            Color = color,
            Age = 0f,
            Life = 1f
        });
        if (floaters.Count > MaxFloaters) floaters.RemoveAt(0);
    }

    private void SendInput(float dt)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (wsState != 1 || localId < 0) return;

        sendTimer -= dt;
        bool attackEdge = attackHeld && !lastSentAttack;
        if (sendTimer > 0f && !attackEdge) return;

        sendTimer = LanProtocol.InputInterval;
        lastSentAttack = attackHeld;
        string msg = "I|" + LanProtocol.F3(worldMove.x) + "|" + LanProtocol.F3(worldMove.z) + "|" +
                     (runHeld ? 1 : 0) + "|" + (attackHeld ? 1 : 0) + "|" + LanProtocol.F(predictedYaw);
        LanWs_Send(msg);
#endif
    }

    private void RemoveMissingPlayers()
    {
        removeScratch.Clear();
        foreach (KeyValuePair<int, PlayerRec> kv in players)
        {
            if (!seenPlayers.Contains(kv.Key)) removeScratch.Add(kv.Key);
        }
        for (int i = 0; i < removeScratch.Count; i++)
        {
            players.Remove(removeScratch[i]);
            AvatarView av;
            if (avatars.TryGetValue(removeScratch[i], out av))
            {
                if (av.Root != null) Destroy(av.Root);
                avatars.Remove(removeScratch[i]);
            }
        }
    }

    private static void RemoveMissing<T>(Dictionary<int, T> map, HashSet<int> seen, System.Action<T> destroy)
    {
        List<int> gone = new List<int>();
        foreach (KeyValuePair<int, T> kv in map)
        {
            if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
        }
        for (int i = 0; i < gone.Count; i++)
        {
            destroy(map[gone[i]]);
            map.Remove(gone[i]);
        }
    }

    // ------------------------------------------------------------ ввод

    private void ReadInput(float dt)
    {
        Vector2 mv = Vector2.zero;

        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) mv.y += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) mv.y -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) mv.x += 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) mv.x -= 1f;

        bool run = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) || runToggle;
        bool attack = Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.J) || Input.GetKey(KeyCode.K);

        // Тач-джойстик добавляется к клавиатуре, поэтому гибридные устройства не теряют WASD.
        if (touchMode) ReadTouch(ref mv, ref attack);

        bool touchActiveThisFrame = Input.touchCount > 0;
        if (!buildMode && !touchActiveThisFrame)
        {
            Vector2 mouseGui = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked && !IsOverUi(mouseGui))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (Cursor.lockState == CursorLockMode.Locked && Input.GetMouseButton(0)) attack = true;
        }

        if (buildMode) attack = false;

        PlayerRec attackOwner = OwnRecord();
        if (attack && (attackOwner == null || !attackOwner.Chosen)) attack = false;

        if (mv.sqrMagnitude > 1f) mv.Normalize();
        moveInput = mv;
        runHeld = run;
        attackHeld = attack;

        Vector3 forward = Vector3.forward;
        Vector3 right = Vector3.right;
        if (cam != null)
        {
            forward = cam.transform.forward;
            right = cam.transform.right;
        }
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();
        worldMove = right * mv.x + forward * mv.y;
        if (worldMove.sqrMagnitude > 1f) worldMove.Normalize();
    }

    private void ReadTouch(ref Vector2 mv, ref bool attack)
    {
        float size = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.3f, 96f, 150f);
        Rect attackRect = new Rect(Screen.width - size - 24f, Screen.height - size - 24f, size, size);
        Rect runRect = new Rect(Screen.width - size - 24f, Screen.height - size * 2f - 40f, size * 0.7f, size * 0.5f);
        float radius = Mathf.Max(60f, Mathf.Min(Screen.width, Screen.height) * 0.14f);

        bool moveFound = false;
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch t = Input.GetTouch(i);
            Vector2 guiPos = new Vector2(t.position.x, Screen.height - t.position.y);

            if (t.phase == TouchPhase.Began)
            {
                if (attackRect.Contains(guiPos)) { attack = true; continue; }
                if (runRect.Contains(guiPos)) { runToggle = !runToggle; continue; }
                if (IsOverUi(guiPos)) continue;
                if (moveFinger < 0 && t.position.x < Screen.width * 0.5f)
                {
                    moveFinger = t.fingerId;
                    moveAnchor = t.position;
                    continue;
                }
                if (buildMode)
                {
                    touchPlaceRequested = true;
                    touchPointer = t.position;
                    touchPointerValid = true;
                    continue;
                }
                if (lookFinger < 0) lookFinger = t.fingerId;
            }

            if (t.fingerId == moveFinger)
            {
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                {
                    // В режиме строительства левый джойстик не должен съедать быстрый тап.
                    if (buildMode && Vector2.Distance(t.position, moveAnchor) < 24f * Mathf.Max(0.72f, fontScale))
                    {
                        touchPlaceRequested = true;
                        touchPointer = t.position;
                        touchPointerValid = true;
                    }
                    moveFinger = -1;
                    continue;
                }
                moveFound = true;
                Vector2 d = (t.position - moveAnchor) / radius;
                if (d.magnitude > 1f) d.Normalize();
                if (d.magnitude > 0.12f) mv += d;
                continue;
            }

            if (attackRect.Contains(guiPos) && t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled)
            {
                attack = true;
                continue;
            }

            if (t.fingerId == lookFinger)
            {
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                {
                    lookFinger = -1;
                    continue;
                }
                if (follow != null) follow.AddOrbitForTests(t.deltaPosition.x * 0.22f, -t.deltaPosition.y * 0.22f);
            }
        }

        if (!moveFound && moveFinger >= 0)
        {
            bool stillDown = false;
            for (int i = 0; i < Input.touchCount; i++)
            {
                if (Input.GetTouch(i).fingerId == moveFinger) stillDown = true;
            }
            if (!stillDown) moveFinger = -1;
        }
        if (lookFinger >= 0)
        {
            bool stillDown = false;
            for (int i = 0; i < Input.touchCount; i++)
            {
                if (Input.GetTouch(i).fingerId == lookFinger) stillDown = true;
            }
            if (!stillDown) lookFinger = -1;
        }
    }

    private void HandleHotkeys()
    {
        PlayerRec own = OwnRecord();
        if (own != null && !own.Chosen && !buildMode)
        {
            for (int i = 0; i < BranchButtons; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SendCommand("X|W|" + i);
            }
        }

        if (Input.GetKeyDown(KeyCode.B))
        {
            PlayerRec ownForBuild = OwnRecord();
            if (buildMode) SetBuildMode(false);
            else if (ownForBuild == null || !ownForBuild.Dead) SetBuildMode(true);
            else SetFeed("Строительство недоступно после гибели: дождитесь возрождения");
        }

        if (buildMode)
        {
            for (int i = 0; i < BuildButtons; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) buildKind = i;
            }
            if (Input.GetKeyDown(KeyCode.Q)) buildYaw = Mathf.Repeat(buildYaw - 15f, 360f);
            if (Input.GetKeyDown(KeyCode.E)) buildYaw = Mathf.Repeat(buildYaw + 15f, 360f);
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)) SetBuildMode(false);
        }
        else
        {
            if (Input.GetKeyDown(KeyCode.N)) SendCommand("X|U");
            if (Input.GetKeyDown(KeyCode.R)) ServiceNearest(false);
            if (Input.GetKeyDown(KeyCode.G)) ServiceNearest(true);
            if (Input.GetKeyDown(KeyCode.H)) SendCommand("X|S");
        }
    }

    private void SetBuildMode(bool on)
    {
        buildMode = on;
        touchPlaceRequested = false;
        touchPointerValid = false;
        mousePointerSeen = false;
        if (on)
        {
            PlayerRec own = OwnRecord();
            bool allowedNow = phase != LanProtocol.PhaseFight ||
                              buildKind == (int)BuildManager.BuildingType.Sawmill ||
                              buildKind == (int)BuildManager.BuildingType.Quarry;
            if (!allowedNow) buildKind = (int)BuildManager.BuildingType.Sawmill;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (own != null && own.Dead)
            {
                SetFeed("Строительство недоступно после гибели: дождитесь возрождения");
            }
        }
        else
        {
            DestroyGhost();
            BuildZone.ClientPreviewKind = BuildZoneKind.None;
        }
    }

    private void ServiceNearest(bool upgrade)
    {
        if (localRoot == null) return;

        Vector3 p = localRoot.transform.position;
        int bestId = -1;
        float bestSqr = 64f;
        foreach (KeyValuePair<int, BuildingView> kv in buildings)
        {
            Vector3 b = kv.Value.Pos;
            float dx = b.x - p.x;
            float dz = b.z - p.z;
            float sqr = dx * dx + dz * dz;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                bestId = kv.Key;
            }
        }

        if (bestId < 0)
        {
            SetFeed("Рядом нет построек (ближе 8 м)");
            return;
        }

        SendCommand((upgrade ? "X|G|" : "X|R|") + bestId);
    }

    private PlayerRec OwnRecord()
    {
        PlayerRec own;
        if (localId < 0 || !players.TryGetValue(localId, out own)) return null;
        return own;
    }

    private bool IsOverUi(Vector2 guiPos)
    {
        for (int i = 0; i < uiRects.Count; i++)
        {
            if (uiRects[i].Contains(guiPos)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------ режим строительства

    private void UpdateBuildGhost()
    {
        PlayerRec buildOwner = OwnRecord();
        if (buildMode && buildOwner != null && buildOwner.Dead) SetBuildMode(false);

        if (!buildMode)
        {
            DestroyGhost();
            BuildZone.ClientPreviewKind = BuildZoneKind.None;
            return;
        }

        BuildManager manager = BuildManager.Instance;
        if (manager == null || cam == null) return;

        BuildManager.BuildingType type = (BuildManager.BuildingType)buildKind;
        BuildZone.ClientPreviewKind = ZoneKindFor(type);

        if (ghost == null || ghostKind != buildKind)
        {
            DestroyGhost();
            GameObject prefab = manager.GetPrefab(type);
            if (prefab == null) return;
            ghost = CreateGhostView(prefab);
            ghostKind = buildKind;
        }

        bool requestedTouchPlace = touchPlaceRequested;
        touchPlaceRequested = false;

        Vector3 currentMouse = Input.mousePosition;
        if ((currentMouse - lastMousePosition).sqrMagnitude > 0.5f || Input.GetMouseButtonDown(0)) mousePointerSeen = true;
        lastMousePosition = currentMouse;

        bool useTouchPointer = Input.touchCount > 0 && touchPointerValid;
        Vector2 pointer = useTouchPointer ? touchPointer : (Vector2)currentMouse;
        bool pointerActive = useTouchPointer || mousePointerSeen;

        bool mouseClick = Input.GetMouseButtonDown(0) && Input.touchCount == 0 &&
                          !IsOverUi(new Vector2(currentMouse.x, Screen.height - currentMouse.y));
        bool click = requestedTouchPlace || mouseClick;

        if (!pointerActive)
        {
            ghost.SetActive(false);
            ghostOk = false;
            ghostReason = "Наведите курсор на землю";
            return;
        }

        Ray ray = cam.ScreenPointToRay(pointer);
        bool hit = Physics.Raycast(ray, out RaycastHit info, 300f, BuildRayMask(), QueryTriggerInteraction.Ignore)
                   && info.normal.y >= 0.55f;

        ghost.SetActive(hit);
        if (hit)
        {
            ghostPos = info.point + Vector3.up * 0.02f;
            ghost.transform.SetPositionAndRotation(ghostPos, Quaternion.Euler(0f, buildYaw, 0f));
            ghostReason = CheckPlacement(type, ghostPos);
            ghostOk = ghostReason == null;
            TintGhost(ghost, ghostOk);
        }
        else
        {
            ghostOk = false;
            ghostReason = "Наведите указатель на землю";
        }

        if (click)
        {
            if (!ghostOk || !hit)
            {
                SetFeed(ghostReason ?? "Нельзя здесь");
            }
            else
            {
                SendCommand("X|B|" + buildKind + "|" + LanProtocol.F3(ghostPos.x) + "|" + LanProtocol.F3(ghostPos.y) + "|" +
                            LanProtocol.F3(ghostPos.z) + "|" + LanProtocol.F(buildYaw));
            }
        }
    }

    /// <summary>Проверка места на клиенте только для подсказки: окончательно решает хост.</summary>
    private string CheckPlacement(BuildManager.BuildingType type, Vector3 pos)
    {
        BuildManager manager = BuildManager.Instance;
        if (manager == null) return "Строительство недоступно";

        if (phase == LanProtocol.PhaseFight && type != BuildManager.BuildingType.Sawmill && type != BuildManager.BuildingType.Quarry)
        {
            return "Во время волны можно поставить только лесопилку или каменоломню";
        }

        if (!manager.IsZoneValid(type, pos)) return manager.GetZoneRequirementText(type);

        BuildingCost cost = manager.GetCost(type);
        if (gold < cost.gold || wood < cost.wood || stone < cost.stone)
        {
            return "Не хватает ресурсов: " + manager.GetCostText(type);
        }

        foreach (KeyValuePair<int, BuildingView> kv in buildings)
        {
            Vector3 b = kv.Value.Pos;
            float dx = b.x - pos.x;
            float dz = b.z - pos.z;
            if (dx * dx + dz * dz < 1.6f * 1.6f) return "Здесь уже что-то стоит";
        }

        return null;
    }

    private static BuildZoneKind ZoneKindFor(BuildManager.BuildingType type)
    {
        if (type == BuildManager.BuildingType.Sawmill) return BuildZoneKind.Forest;
        if (type == BuildManager.BuildingType.Quarry) return BuildZoneKind.Rocky;
        return BuildZoneKind.None;
    }

    private GameObject CreateGhostView(GameObject prefab)
    {
        GameObject go = Instantiate(prefab);
        go.name = "BuildGhost";
        foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (Canvas canvas in go.GetComponentsInChildren<Canvas>(true)) canvas.gameObject.SetActive(false);
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        return go;
    }

    private void TintGhost(GameObject go, bool ok)
    {
        if (tintBlock == null) tintBlock = new MaterialPropertyBlock();
        Color color = ok ? new Color(0.35f, 1f, 0.45f, 1f) : new Color(1f, 0.3f, 0.3f, 1f);
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            r.GetPropertyBlock(tintBlock);
            tintBlock.SetColor("_BaseColor", color);
            tintBlock.SetColor("_Color", color);
            r.SetPropertyBlock(tintBlock);
        }
    }

    private void DestroyGhost()
    {
        if (ghost != null) Destroy(ghost);
        ghost = null;
        ghostKind = -1;
    }

    private static int BuildRayMask()
    {
        int mask = ~0;
        string[] ignored = { "Player", "Enemy", "Ragdoll", "UI" };
        for (int i = 0; i < ignored.Length; i++)
        {
            int layer = LayerMask.NameToLayer(ignored[i]);
            if (layer >= 0) mask &= ~(1 << layer);
        }
        return mask;
    }

    // ------------------------------------------------------------ локальный персонаж

    private void UpdateLocalPlayer(float dt)
    {
        if (localRoot == null || localId < 0) return;

        PlayerRec rec;
        if (!players.TryGetValue(localId, out rec) || !hasState)
        {
            return;
        }

        if (localWeapons != null) localWeapons.ApplyRemoteState(rec.Branch, rec.Tier, rec.Chosen);

        Vector3 serverPos = rec.Pos;

        if (rec.Dead)
        {
            if (!localWasDead && localAnim != null) localAnim.TriggerDeath();
            localWasDead = true;
            predictionReady = false;
            localRoot.transform.position = serverPos;
            return;
        }

        if (localWasDead)
        {
            localWasDead = false;
            if (localAnim != null) localAnim.ResetForRevive();
            if (follow != null) follow.SnapToTarget();
            predicted = serverPos;
            predictedYaw = rec.Yaw;
            predictionReady = true;
        }

        if (!predictionReady)
        {
            predicted = serverPos;
            predictedYaw = rec.Yaw;
            predictionReady = true;
        }

        bool moving = moveInput.sqrMagnitude > 0.0025f;
        if (moving)
        {
            float speed = LanProtocol.MoveSpeed * moveMult * (runHeld ? LanProtocol.RunMultiplier : 1f);
            predicted += worldMove * speed * dt;
        }

        if (attackHeld && Time.time >= nextLocalAttack)
        {
            facingLockUntil = Time.time + FacingLockTime;
            int step = Time.time - localComboTime <= 1.6f ? (localCombo + 1) % 3 : 0;
            localCombo = step;
            localComboTime = Time.time;

            float cadence = AttackCadence;
            if (localWeapons != null && localWeapons.BranchChosen)
            {
                cadence = Mathf.Max(0.12f, localWeapons.GetStepCooldown(step));
            }
            nextLocalAttack = Time.time + cadence;

            if (localAnim != null)
            {
                localAnim.TriggerCombo((PlayerAnimation.AttackStyle)Mathf.Clamp(rec.Style, 0, 3), step, false, 0.65f);
            }
        }

        if (cam != null && (touchMode || Time.time < facingLockUntil))
        {
            Vector3 camForward = cam.transform.forward;
            camForward.y = 0f;
            if (camForward.sqrMagnitude > 0.0001f)
            {
                predictedYaw = Mathf.MoveTowardsAngle(predictedYaw,
                    Mathf.Atan2(camForward.x, camForward.z) * Mathf.Rad2Deg, 900f * dt);
            }
        }
        else if (moving)
        {
            float targetYaw = Mathf.Atan2(worldMove.x, worldMove.z) * Mathf.Rad2Deg;
            predictedYaw = Mathf.MoveTowardsAngle(predictedYaw, targetYaw, 900f * dt);
        }

        float ex = serverPos.x - predicted.x;
        float ez = serverPos.z - predicted.z;
        float err = Mathf.Sqrt(ex * ex + ez * ez);
        if (err > 2.2f)
        {
            predicted = serverPos;
        }
        else if (!moving && err > 0.01f)
        {
            float k = 1f - Mathf.Exp(-12f * dt);
            predicted.x += ex * k;
            predicted.z += ez * k;
        }
        else if (err > 0.75f)
        {
            float k = 1f - Mathf.Exp(-2.5f * dt);
            predicted.x += ex * k;
            predicted.z += ez * k;
        }

        localRoot.transform.position = new Vector3(predicted.x, serverPos.y, predicted.z);
        localRoot.transform.rotation = Quaternion.Euler(0f, predictedYaw, 0f);

        if (localAnim != null)
        {
            float speed01 = moving ? (runHeld ? 1f : 0.5f) : 0f;
            localAnim.SetMovement(speed01, runHeld && moving);
        }
    }

    // ------------------------------------------------------------ аватары, зомби, постройки

    private void UpdateAvatars(float dt)
    {
        foreach (KeyValuePair<int, PlayerRec> kv in players)
        {
            PlayerRec rec = kv.Value;
            if (rec.Id == localId) continue;

            AvatarView av;
            if (!avatars.TryGetValue(rec.Id, out av))
            {
                GameObject root = LanAvatarFactory.CreateAvatar("Player_" + rec.Id, rec.Pos, rec.Yaw, null, localWeapons);
                root.SetActive(true);
                av = new AvatarView
                {
                    Root = root,
                    Anim = root.GetComponent<PlayerAnimation>(),
                    Weapons = root.GetComponent<WeaponSystem>(),
                    Target = rec.Pos,
                    TargetYaw = rec.Yaw
                };
                avatars[rec.Id] = av;
            }

            av.Target = rec.Pos;
            av.TargetYaw = rec.Yaw;
            if (av.Root == null) continue;

            if (av.Weapons != null) av.Weapons.ApplyRemoteState(rec.Branch, rec.Tier, rec.Chosen);

            Transform t = av.Root.transform;
            float k = 1f - Mathf.Exp(-16f * dt);
            t.position = Vector3.Lerp(t.position, av.Target, k);
            t.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(t.eulerAngles.y, av.TargetYaw, k), 0f);

            if (rec.Dead && !av.Dead)
            {
                if (av.Anim != null) av.Anim.TriggerDeath();
                av.Dead = true;
            }
            else if (!rec.Dead && av.Dead)
            {
                if (av.Anim != null) av.Anim.ResetForRevive();
                av.Dead = false;
            }

            if (av.Anim != null && !av.Dead)
            {
                av.Anim.SetMovement(rec.Moving ? 0.5f : 0f, false);
            }
        }
    }

    private void UpdateEnemies(float dt)
    {
        foreach (KeyValuePair<int, EnemyView> kv in enemies)
        {
            EnemyView v = kv.Value;
            if (v.Root == null) continue;

            Transform t = v.Root.transform;
            float k = 1f - Mathf.Exp(-18f * dt);
            t.position = Vector3.Lerp(t.position, v.Target, k);
            t.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(t.eulerAngles.y, v.TargetYaw, 1f - Mathf.Exp(-14f * dt)), 0f);

            if (v.Anim != null)
            {
                v.Anim.SetFloat("Speed", v.Speed);
            }
        }
    }

    private void UpdateBuildings(float dt)
    {
        foreach (KeyValuePair<int, BuildingView> kv in buildings)
        {
            BuildingView v = kv.Value;
            if (v.Root == null) continue;
            v.Root.transform.position = v.Pos;
            v.Root.transform.rotation = Quaternion.Euler(0f, v.Yaw, 0f);
        }
    }

    private EnemyView CreateEnemyView(int arch, bool boss, Vector3 pos, float yaw, float scale)
    {
        WaveManager waves = FindFirstObjectByType<WaveManager>(FindObjectsInactive.Include);
        if (waves == null) return null;

        GameObject prefab = boss && waves.BossPrefab != null ? waves.BossPrefab : waves.ZombiePrefab;
        if (prefab == null) return null;

        GameObject go = Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
        go.name = boss ? "ZombieBoss_view" : "Zombie_view";
        go.SetActive(false);
        go.transform.localScale = Vector3.one * Mathf.Max(0.1f, scale);

        if (!boss && arch > 0)
        {
            ZombieArchetype type = (ZombieArchetype)Mathf.Clamp(arch, 0, 6);
            ZombieArchetypeConfig config = waves.GetArchetypeConfig(type);
            if (config == null) config = ZombieArchetypeInfo.CreateDefaultConfigs()[(int)type];
            ZombieVariant variant = go.GetComponent<ZombieVariant>();
            if (variant == null) variant = go.AddComponent<ZombieVariant>();
            variant.Apply(config);
        }

        foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        foreach (UnityEngine.AI.NavMeshAgent agent in go.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) agent.enabled = false;
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true))
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        go.SetActive(true);

        return new EnemyView
        {
            Root = go,
            Anim = go.GetComponentInChildren<Animator>(),
            Type = arch,
            Boss = boss,
            Target = pos,
            TargetYaw = yaw,
            Scale = scale,
            MaxHp = 1f,
            Hp = 1f
        };
    }

    private GameObject CreateBuildingRoot(int kind, int level, Vector3 pos, float yaw)
    {
        BuildManager manager = BuildManager.Instance;
        if (manager == null) return null;

        BuildManager.BuildingType type = (BuildManager.BuildingType)kind;
        GameObject prefab = manager.GetPrefab(type);
        if (prefab == null) return null;

        GameObject go = Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
        go.name = "Building_view";
        go.SetActive(false);

        BuildingHealth health = go.GetComponent<BuildingHealth>();
        if (health != null) health.ConfigureKind(type, level);

        foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        foreach (UnityEngine.AI.NavMeshObstacle obstacle in go.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true)) obstacle.enabled = false;
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;

        go.SetActive(true);
        return go;
    }

    private static void DestroyEnemy(EnemyView view)
    {
        if (view != null && view.Root != null) Destroy(view.Root);
    }

    private static void DestroyBuilding(BuildingView view)
    {
        if (view != null && view.Root != null) Destroy(view.Root);
    }

    private void UpdateFloaters(float dt)
    {
        for (int i = floaters.Count - 1; i >= 0; i--)
        {
            floaters[i].Age += dt;
            if (floaters[i].Age >= floaters[i].Life) floaters.RemoveAt(i);
        }
    }

    private void UpdateTimers(float dt)
    {
        if (bannerTime > 0f) bannerTime -= dt;
        if (feedTime > 0f) feedTime -= dt;
        if (hitVignette > 0f) hitVignette = Mathf.Max(0f, hitVignette - dt * 2.5f);
    }

    // ------------------------------------------------------------ камера и курсор

    private void LateUpdate()
    {
        if (!touchMode && Cursor.lockState == CursorLockMode.Locked && Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    // ------------------------------------------------------------ HUD

    private static Texture2D MakeTexture(Color color)
    {
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, color);
        tex.Apply();
        tex.hideFlags = HideFlags.HideAndDontSave;
        return tex;
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;

        hudFont = Resources.Load<Font>("Fonts/Inter-Regular");
        panelTexture = MakeTexture(new Color(0.035f, 0.05f, 0.075f, 0.86f));
        whiteTexture = MakeTexture(Color.white);
        buttonTexture = MakeTexture(new Color(0.72f, 0.24f, 0.12f, 0.84f));
        buttonActiveTexture = MakeTexture(new Color(1f, 0.58f, 0.16f, 0.96f));

        titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip };
        titleStyle.normal.textColor = new Color(0.55f, 1f, 0.68f, 1f);
        textStyle = new GUIStyle(GUI.skin.label) { wordWrap = false, clipping = TextClipping.Clip };
        textStyle.normal.textColor = new Color(0.91f, 0.94f, 0.97f, 1f);
        smallStyle = new GUIStyle(GUI.skin.label) { wordWrap = false, clipping = TextClipping.Clip };
        smallStyle.normal.textColor = new Color(0.80f, 0.86f, 0.92f, 1f);
        boldStyle = new GUIStyle(smallStyle) { fontStyle = FontStyle.Bold };
        boldStyle.normal.textColor = new Color(0.62f, 0.86f, 0.98f, 1f);
        bannerStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        buttonStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        buttonStyle.normal.textColor = Color.white;
        wrapStyle = new GUIStyle(smallStyle) { wordWrap = true, clipping = TextClipping.Clip };
        wrapStyle.normal.textColor = new Color(0.88f, 0.92f, 0.96f, 1f);

        if (hudFont != null)
        {
            titleStyle.font = hudFont;
            textStyle.font = hudFont;
            smallStyle.font = hudFont;
            boldStyle.font = hudFont;
            bannerStyle.font = hudFont;
            buttonStyle.font = hudFont;
            wrapStyle.font = hudFont;
        }
    }

    private static Color ColorForPlayer(int id)
    {
        if (id == 0) return new Color(0.20f, 0.90f, 0.38f, 1f);
        float h = Mathf.Repeat(0.54f + id * 0.13f, 1f);
        return Color.HSVToRGB(h, 0.70f, 0.98f);
    }

    private void OnGUI()
    {
        EnsureStyles();
        uiRects.Clear();
        fontScale = Mathf.Clamp(Screen.height / 720f, 0.72f, 1.2f);
        float scale = fontScale;
        float pad = 12f * scale;

        titleStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(22f * scale), 14, 28);
        textStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(16f * scale), 11, 20);
        smallStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(13f * scale), 10, 17);
        boldStyle.fontSize = smallStyle.fontSize;
        wrapStyle.fontSize = smallStyle.fontSize;
        bannerStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(44f * scale), 22, 60);
        buttonStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(14f * scale), 10, 22);

        PlayerRec own;
        if (localId < 0 || !players.TryGetValue(localId, out own)) own = null;

        if (hitVignette > 0.005f || (own != null && !own.Dead && own.MaxHp > 0 && own.Hp < own.MaxHp * 0.4f))
        {
            float low = own != null && own.MaxHp > 0 ? Mathf.Max(0f, (0.4f - (float)own.Hp / own.MaxHp) * 0.35f) : 0f;
            float a = Mathf.Max(hitVignette * 0.22f, low);
            GUI.color = new Color(0.85f, 0.08f, 0.06f, a);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), whiteTexture);
            GUI.color = Color.white;
        }

        DrawWorldBars(scale);
        DrawPanel(pad, scale, own);

        float bottomEdge = Screen.height - 10f * scale;
        if (buildMode)
        {
            DrawBuildPanel(scale, own, bottomEdge);
        }
        else
        {
            float weaponHeight = DrawWeaponPanel(scale, own, bottomEdge);
            float buildBottom = bottomEdge - weaponHeight - (weaponHeight > 0f ? 8f * scale : 0f);
            DrawBuildPanel(scale, own, buildBottom);
        }

        DrawBanner();
        DrawFloaters(scale);
        DrawDeathOverlay(own, scale);
        if (touchMode) DrawTouchControls(scale);
    }

    private float BottomPanelWidth(float scale)
    {
        float rightReserve = 0f;
        if (touchMode)
        {
            float touchButton = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.3f, 96f, 150f);
            rightReserve = touchButton + 34f * scale;
        }
        return Mathf.Max(280f * scale, Mathf.Min(700f * scale, Screen.width - 24f * scale - rightReserve));
    }

    private void DrawPanel(float pad, float scale, PlayerRec own)
    {
        float lineH = textStyle.fontSize + 6f * scale;
        float smallH = smallStyle.fontSize + 5f * scale;
        int playerRows = Mathf.Min(players.Count, 6);

        float panelW = Mathf.Min(Screen.width - 24f, 560f * scale + 60f);
        float panelH = pad * 2f + titleStyle.fontSize + lineH * 5f + smallH * (1f + playerRows) + 10f * scale;
        Rect panel = new Rect(12f, 12f, panelW, panelH);
        GUI.Box(panel, GUIContent.none, new GUIStyle(GUI.skin.box) { normal = { background = panelTexture } });
        uiRects.Add(panel);

        float x = panel.x + pad;
        float y = panel.y + pad * 0.7f;
        float innerW = panelW - pad * 2f;

        GUI.Label(new Rect(x, y, innerW, titleStyle.fontSize + 8f), "ZOMBIEWAVES LAN  •  ИГРОК " + localId, titleStyle);
        y += titleStyle.fontSize + 8f;
        GUI.Label(new Rect(x, y, innerW, lineH), statusText, smallStyle);
        y += lineH;

        string waveLine;
        if (!hasState) waveLine = "Ожидание данных хоста...";
        else if (phase == LanProtocol.PhaseStopped) waveLine = "Волны остановлены";
        else if (phase == LanProtocol.PhaseIntermission)
            waveLine = "Волна " + (wave + 1) + (bossWave ? " (босс)" : "") + " через " + Mathf.CeilToInt(Mathf.Max(0f, countdown)) + " с";
        else waveLine = "Волна " + wave + (bossWave ? " • МИНИ-БОСС" : "") + " • зомби: " + alive + (remaining > 0 ? " (+" + remaining + ")" : "");
        GUI.Label(new Rect(x, y, innerW, lineH), waveLine, textStyle);
        y += lineH;

        GUI.Label(new Rect(x, y, innerW, lineH),
            "Общий склад ур. " + storageTier + ":  золото " + gold + "  •  дерево " + wood + "  •  камень " + stone, textStyle);
        y += lineH;

        string own1;
        if (own == null) own1 = "Ожидание игрока...";
        else if (own.Dead) own1 = "Вы погибли • возрождение через " + Mathf.CeilToInt(Mathf.Max(0f, own.Respawn)) + " с";
        else own1 = "HP " + own.Hp + "/" + own.MaxHp + "   •   убийств " + (own.Kills);
        GUI.Label(new Rect(x, y, innerW, lineH), own1, textStyle);
        y += lineH;

        GUI.Label(new Rect(x, y, innerW, lineH), feedTime > 0f ? feed : "Держитесь вместе: общий склад и общая добыча",
            feedTime > 0f ? boldStyle : smallStyle);
        y += lineH;

        int shown = 0;
        foreach (KeyValuePair<int, PlayerRec> kv in players)
        {
            if (shown >= 6) break;
            PlayerRec p = kv.Value;
            GUI.color = ColorForPlayer(p.Id);
            float dot = 9f * scale;
            GUI.DrawTexture(new Rect(x, y + (smallH - dot) * 0.5f, dot, dot), whiteTexture);
            GUI.color = Color.white;
            string name = p.Id == 0 ? "Хост" : "Игрок " + p.Id;
            string weapon = p.Chosen ? WeaponSystem.GetTierDisplayName((WeaponBranch)p.Branch, p.Tier) : "без ветки";
            string row = name + (p.Id == localId ? " (вы)" : "") +
                         (p.Dead ? "  •  погиб" : "  •  HP " + p.Hp + "/" + p.MaxHp) +
                         "  •  " + weapon + " " + p.Tier + "/" + WeaponProgression.MaxTier +
                         "  •  убийств " + p.Kills;
            GUI.Label(new Rect(x + dot + 6f * scale, y, innerW - dot - 6f * scale, smallH), row, smallStyle);
            y += smallH;
            shown++;
        }
    }

    private bool DrawButton(Rect r, string text, bool active)
    {
        GUI.color = active ? new Color(1f, 0.58f, 0.16f, 0.96f) : new Color(0.2f, 0.25f, 0.3f, 0.88f);
        GUI.DrawTexture(r, whiteTexture);
        GUI.color = Color.white;
        GUI.Label(r, text, buttonStyle);
        uiRects.Add(r);
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    private string WeaponUpgradeText(WeaponBranch branch, int nextTier)
    {
        WeaponTierCost cost = WeaponProgression.GetCost(nextTier);
        string next = WeaponSystem.GetTierDisplayName(branch, nextTier);
        string text = "До «" + next + "»: " + cost.gold + " зол. / " + cost.wood + " дер. / " + cost.stone + " кам.";
        if (cost.requiredSawmillLevel > 0) text += " • лесопилка " + cost.requiredSawmillLevel + " ур.";
        if (cost.requiredQuarryLevel > 0) text += " • каменоломня " + cost.requiredQuarryLevel + " ур.";
        if (cost.requiredStorageTier > 0) text += " • склад " + cost.requiredStorageTier + " ур.";
        if (phase == LanProtocol.PhaseFight) text += " • улучшение доступно между волнами";
        return text;
    }

    private float DrawWeaponPanel(float scale, PlayerRec own, float bottom)
    {
        if (own == null || own.Dead) return 0f;

        float lineH = textStyle.fontSize + 5f * scale;
        float btnH = 36f * scale;
        float pad = 10f * scale;
        float gap = 6f * scale;
        float w = BottomPanelWidth(scale);
        float x = 12f;

        float h;
        if (!own.Chosen)
        {
            h = pad * 2f + lineH + gap + btnH;
        }
        else if (own.Tier >= WeaponProgression.MaxTier)
        {
            h = pad * 2f + lineH + gap + lineH;
        }
        else
        {
            WeaponBranch branch0 = (WeaponBranch)Mathf.Clamp(own.Branch, 0, WeaponProgression.BranchCount - 1);
            string costPreview = WeaponUpgradeText(branch0, own.Tier + 1);
            float costH = wrapStyle.CalcHeight(new GUIContent(costPreview), w - pad * 2f);
            h = pad * 2f + lineH + gap + costH + gap + btnH;
        }

        float y = bottom - h;
        Rect box = new Rect(x, y, w, h);
        GUI.DrawTexture(box, panelTexture);
        uiRects.Add(box);

        float innerX = x + pad;
        float innerW = w - pad * 2f;
        float rowY = y + pad;

        if (!own.Chosen)
        {
            GUI.Label(new Rect(innerX, rowY, innerW, lineH), "ВЫБЕРИТЕ ВЕТКУ ОРУЖИЯ (1–4 ИЛИ КНОПКИ)", boldStyle);
            float bw = (innerW - 3f * gap) / BranchButtons;
            float by = rowY + lineH + gap;
            for (int i = 0; i < BranchButtons; i++)
            {
                Rect r = new Rect(innerX + i * (bw + gap), by, bw, btnH);
                string label = (i + 1) + " · " + WeaponProgression.GetBranchName((WeaponBranch)i);
                if (DrawButton(r, label, false)) SendCommand("X|W|" + i);
            }
            return h;
        }

        WeaponBranch branch = (WeaponBranch)Mathf.Clamp(own.Branch, 0, WeaponProgression.BranchCount - 1);
        string current = WeaponSystem.GetTierDisplayName(branch, own.Tier);
        GUI.Label(new Rect(innerX, rowY, innerW, lineH),
            "ОРУЖИЕ: " + current + "  •  " + WeaponProgression.GetBranchName(branch) + "  •  " + own.Tier + "/" + WeaponProgression.MaxTier,
            textStyle);

        if (own.Tier >= WeaponProgression.MaxTier)
        {
            GUI.Label(new Rect(innerX, rowY + lineH + gap, innerW, lineH), "Максимальный тир оружия", smallStyle);
            return h;
        }

        string costText = WeaponUpgradeText(branch, own.Tier + 1);
        float upgradeCostH = wrapStyle.CalcHeight(new GUIContent(costText), innerW);
        float costY = rowY + lineH + gap;
        GUI.Label(new Rect(innerX, costY, innerW, upgradeCostH), costText, wrapStyle);

        Rect upgrade = new Rect(innerX, y + h - pad - btnH, innerW, btnH);
        if (DrawButton(upgrade, "УЛУЧШИТЬ ОРУЖИЕ  [N]", false)) SendCommand("X|U");
        return h;
    }

    private float DrawBuildPanel(float scale, PlayerRec own, float bottom)
    {
        BuildManager manager = BuildManager.Instance;
        if (manager == null || !hasState || own == null || own.Dead) return 0f;

        float lineH = smallStyle.fontSize + 5f * scale;
        float btnH = 46f * scale;
        float pad = 10f * scale;
        float gap = 6f * scale;
        float w = BottomPanelWidth(scale);
        float x = 12f;

        if (!buildMode)
        {
            string hint = "R — ремонт  •  G — улучшить  •  H — склад";
            float hintW = w - 178f * scale - pad * 3f;
            float hintH = wrapStyle.CalcHeight(new GUIContent(hint), Mathf.Max(120f * scale, hintW));
            float barH = Mathf.Max(44f * scale, hintH + 14f * scale);
            float barY = bottom - barH;
            Rect box = new Rect(x, barY, w, barH);
            GUI.DrawTexture(box, panelTexture);
            uiRects.Add(box);

            float toggleW = 168f * scale;
            Rect toggle = new Rect(x + pad, barY + (barH - 38f * scale) * 0.5f, toggleW, 38f * scale);
            if (DrawButton(toggle, "СТРОИТЬ [B]", false)) SetBuildMode(true);
            GUI.Label(new Rect(toggle.xMax + pad, barY + 4f * scale, w - toggleW - pad * 3f, barH - 8f * scale), hint, wrapStyle);
            return barH;
        }

        string status = ghostOk
            ? "ЛКМ/тап — поставить • Q/E — поворот • 1–6 — тип • B/ПКМ — выйти"
            : (ghostReason ?? "Наведите указатель на землю");
        float statusH = wrapStyle.CalcHeight(new GUIContent(status), w - pad * 2f);
        float gridGap = gap;
        float gridH = btnH * 2f + gridGap;
        float h = pad * 2f + statusH + gap + gridH;
        float y = bottom - h;
        Rect panel = new Rect(x, y, w, h);
        GUI.DrawTexture(panel, panelTexture);
        uiRects.Add(panel);

        GUI.Label(new Rect(x + pad, y + pad, w - pad * 2f, statusH), status, ghostOk ? smallStyle : boldStyle);

        float cellW = (w - pad * 2f - gridGap * 2f) / 3f;
        float gridTop = y + pad + statusH + gap;
        for (int i = 0; i < BuildButtons; i++)
        {
            int row = i / 3;
            int col = i % 3;
            BuildManager.BuildingType type = (BuildManager.BuildingType)i;
            Rect r = new Rect(x + pad + col * (cellW + gridGap), gridTop + row * (btnH + gridGap), cellW, btnH);
            string label = (i + 1) + " · " + manager.GetDisplayName(type) + "\n" + manager.GetCostText(type);
            if (DrawButton(r, label, i == buildKind)) buildKind = i;
        }
        return h;
    }

    private void DrawBanner()
    {
        if (bannerTime <= 0f || string.IsNullOrEmpty(banner)) return;
        float alpha = Mathf.Clamp01(bannerTime / 0.5f);
        float by = Screen.height * 0.18f;
        bannerStyle.normal.textColor = new Color(0f, 0f, 0f, 0.7f * alpha);
        GUI.Label(new Rect(3f, by + 3f, Screen.width, bannerStyle.fontSize + 16f), banner, bannerStyle);
        bannerStyle.normal.textColor = new Color(1f, 0.92f, 0.62f, alpha);
        GUI.Label(new Rect(0f, by, Screen.width, bannerStyle.fontSize + 16f), banner, bannerStyle);
    }

    private void DrawDeathOverlay(PlayerRec own, float scale)
    {
        if (own == null || !own.Dead) return;
        GUI.color = new Color(0f, 0f, 0f, 0.35f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), whiteTexture);
        GUI.color = Color.white;
        string text = "ВЫ ПОГИБЛИ\nвозрождение через " + Mathf.CeilToInt(Mathf.Max(0f, own.Respawn)) + " с";
        bannerStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(40f * scale), 22, 56);
        bannerStyle.normal.textColor = new Color(1f, 0.6f, 0.55f, 1f);
        GUI.Label(new Rect(0f, Screen.height * 0.42f, Screen.width, 160f * scale), text, bannerStyle);
    }

    private void DrawWorldBars(float scale)
    {
        if (cam == null) return;
        float w = Mathf.Clamp(58f * scale, 36f, 80f);

        foreach (KeyValuePair<int, EnemyView> kv in enemies)
        {
            EnemyView v = kv.Value;
            if (v.Root == null) continue;
            Vector3 sp = cam.WorldToScreenPoint(v.Root.transform.position + Vector3.up * (2.35f * v.Scale));
            if (sp.z <= 0.5f || sp.x < -80f || sp.x > Screen.width + 80f || sp.y < -40f || sp.y > Screen.height + 40f) continue;
            float bw = v.Boss ? w * 1.8f : (v.Type == 2 ? w * 1.3f : w);
            float frac = Mathf.Clamp01(v.Hp / Mathf.Max(1f, v.MaxHp));
            Color fill = v.Boss ? new Color(0.86f, 0.45f, 1f) : new Color(0.94f, 0.30f, 0.24f);
            DrawScreenBar(sp.x - bw * 0.5f, Screen.height - sp.y, bw, 6f * scale + 1f, frac, fill);
        }

        foreach (KeyValuePair<int, PlayerRec> kv in players)
        {
            PlayerRec p = kv.Value;
            if (p.Id == localId || p.Dead) continue;
            AvatarView av;
            if (!avatars.TryGetValue(p.Id, out av) || av.Root == null) continue;
            Vector3 sp = cam.WorldToScreenPoint(av.Root.transform.position + Vector3.up * 2.35f);
            if (sp.z <= 0.5f || sp.x < -80f || sp.x > Screen.width + 80f || sp.y < -40f || sp.y > Screen.height + 40f) continue;
            float frac = Mathf.Clamp01((float)p.Hp / Mathf.Max(1, p.MaxHp));
            DrawScreenBar(sp.x - w * 0.5f, Screen.height - sp.y, w * 0.95f, 6f * scale + 1f, frac, ColorForPlayer(p.Id));
        }

        foreach (KeyValuePair<int, BuildingView> kv in buildings)
        {
            BuildingView b = kv.Value;
            if (b.Hp >= b.MaxHp - 0.5f) continue;
            Vector3 sp = cam.WorldToScreenPoint(b.Pos + Vector3.up * 2.6f);
            if (sp.z <= 0.5f || sp.x < -80f || sp.x > Screen.width + 80f || sp.y < -40f || sp.y > Screen.height + 40f) continue;
            float frac = Mathf.Clamp01(b.Hp / Mathf.Max(1f, b.MaxHp));
            DrawScreenBar(sp.x - w * 0.5f, Screen.height - sp.y, w, 6f * scale + 1f, frac, new Color(0.55f, 0.85f, 0.45f));
        }
    }

    private void DrawScreenBar(float x, float y, float width, float height, float frac, Color fill)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(x - 1f, y - 1f, width + 2f, height + 2f), whiteTexture);
        GUI.color = new Color(0.16f, 0.12f, 0.13f, 0.92f);
        GUI.DrawTexture(new Rect(x, y, width, height), whiteTexture);
        GUI.color = fill;
        GUI.DrawTexture(new Rect(x, y, width * Mathf.Clamp01(frac), height), whiteTexture);
        GUI.color = Color.white;
    }

    private void DrawFloaters(float scale)
    {
        if (cam == null || floaters.Count == 0) return;
        GUIStyle style = new GUIStyle(textStyle)
        {
            fontSize = Mathf.Clamp(Mathf.RoundToInt(20f * scale), 13, 24),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        for (int i = 0; i < floaters.Count; i++)
        {
            Floater f = floaters[i];
            float t = f.Life > 0f ? Mathf.Clamp01(f.Age / f.Life) : 1f;
            Vector3 sp = cam.WorldToScreenPoint(f.World + Vector3.up * (t * 1.3f));
            if (sp.z <= 0.5f) continue;
            float alpha = t < 0.7f ? 1f : Mathf.Clamp01((1f - t) / 0.3f);
            float gx = sp.x - 90f;
            float gy = Screen.height - sp.y - style.fontSize;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.65f * alpha);
            GUI.Label(new Rect(gx + 1.5f, gy + 1.5f, 180f, style.fontSize + 8f), f.Text, style);
            style.normal.textColor = new Color(f.Color.r, f.Color.g, f.Color.b, alpha);
            GUI.Label(new Rect(gx, gy, 180f, style.fontSize + 8f), f.Text, style);
        }
    }

    private void DrawTouchControls(float scale)
    {
        float size = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.3f, 96f, 150f);
        Rect attackRect = new Rect(Screen.width - size - 24f, Screen.height - size - 24f, size, size);
        GUI.color = new Color(1f, 1f, 1f, attackHeld ? 1f : 0.88f);
        GUI.DrawTexture(attackRect, attackHeld ? buttonActiveTexture : buttonTexture);
        GUI.color = Color.white;
        GUI.Label(attackRect, "УДАР", buttonStyle);
        uiRects.Add(attackRect);

        Rect runRect = new Rect(Screen.width - size - 24f, Screen.height - size * 2f - 40f, size * 0.7f, size * 0.5f);
        GUI.color = runToggle ? new Color(1f, 0.58f, 0.16f, 0.96f) : new Color(0.2f, 0.25f, 0.3f, 0.8f);
        GUI.DrawTexture(runRect, whiteTexture);
        GUI.color = Color.white;
        GUI.Label(runRect, runToggle ? "БЕГ: ВКЛ" : "БЕГ", buttonStyle);
        uiRects.Add(runRect);

        if (moveFinger >= 0)
        {
            Vector2 anchorGui = new Vector2(moveAnchor.x, Screen.height - moveAnchor.y);
            float r = Mathf.Max(60f, Mathf.Min(Screen.width, Screen.height) * 0.14f);
            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            GUI.DrawTexture(new Rect(anchorGui.x - r, anchorGui.y - r, r * 2f, r * 2f), whiteTexture);
            GUI.color = Color.white;
        }
    }

    private void OnApplicationFocus(bool focus)
    {
        if (!focus && !touchMode)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
