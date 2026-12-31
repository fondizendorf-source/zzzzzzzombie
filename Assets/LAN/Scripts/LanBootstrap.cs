using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.IO;
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace LanPrototype
{
    /// <summary>
    /// LAN-кооператив: Windows exe — хост (HTTP + WebSocket + авторитетная симуляция),
    /// WebGL-клиенты в браузере подключаются по локальной сети и играют в волны зомби.
    /// </summary>
    public class LanBootstrap : MonoBehaviour
    {
        private const float SendInterval = 1f / 30f;
        private const int BtnAttack = 1;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private LanGameView view;
        private readonly GameSnapshot snapshot = new GameSnapshot();
        private readonly List<LanEvent> hostEvents = new List<LanEvent>(16);
        private bool hasSnapshot;
        private bool isHost;
        private int localId = -1;
        private string roleTitle = "";
        private string statusText = "Запуск...";
        private string connectText = "";
        private float sendTimer;
        private float reconnectTimer;
        private string wsUrl = "";
        private bool lastSentAttack;

        // Локальный ввод и предсказание собственного персонажа.
        private Vector2 moveInput;
        private bool attackHeld;
        private bool ownFound;
        private PlayerState ownState;
        private Vector3 predictedPos;
        private float predictedYaw;
        private bool predictionInit;
        private bool wasDead;
        private bool localHasPrediction;
        private bool localMoving;
        private int moveFingerId = -1;
        private Vector2 touchAnchor;

        // HUD.
        private GUIStyle panelStyle;
        private GUIStyle titleStyle;
        private GUIStyle textStyle;
        private GUIStyle smallStyle;
        private GUIStyle hintStyle;
        private GUIStyle feedStyle;
        private GUIStyle bannerStyle;
        private GUIStyle buttonStyle;
        private GUIStyle smallBoldStyle;
        private Texture2D panelTexture;
        private Texture2D whiteTexture;
        private Texture2D buttonTexture;
        private Texture2D buttonActiveTexture;
        private Font hudFont;
        private string bannerText = "";
        private float bannerTime;
        private string feedText = "Волновая оборона: продержитесь как можно дольше!";
        private float feedTime = 5f;
        private float hitVignette;

#if !UNITY_WEBGL || UNITY_EDITOR
        private LanHostServer server;
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void LanWs_Connect(string url);
        [DllImport("__Internal")] private static extern int LanWs_State();
        [DllImport("__Internal")] private static extern int LanWs_Send(string msg);
        [DllImport("__Internal")] private static extern string LanWs_Poll();
#endif

        private void Awake()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            view = new LanGameView();
            view.Initialize();
        }

        private void Start()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            isHost = false;
            roleTitle = "КЛИЕНТ";
            wsUrl = ResolveWebSocketUrl();
            connectText = "";
            statusText = "Подключение: " + wsUrl;
            localId = -1;
            LanWs_Connect(wsUrl);
            Debug.Log("[LAN] client connect -> " + wsUrl);
#else
            isHost = true;
            roleTitle = "ХОСТ";
            localId = 0;
            int basePort = 8080;
            int startWave = 1;
            string[] args = Environment.GetCommandLineArgs();
            string argPort = GetArg(args, "-lanport");
            if (!string.IsNullOrEmpty(argPort)) int.TryParse(argPort, NumberStyles.Integer, Inv, out basePort);
            string argWave = GetArg(args, "-lanwave");
            if (!string.IsNullOrEmpty(argWave)) int.TryParse(argWave, NumberStyles.Integer, Inv, out startWave);
            if (startWave < 1) startWave = 1;
            string webRoot = ResolveWebRoot();
            server = new LanHostServer(webRoot, basePort, 10, startWave);
            int actualPort = server.Start();
            if (actualPort > 0)
            {
                statusText = "HTTP+WebSocket сервер: порт " + actualPort;
                string info = server.GetConnectInfo();
                connectText = "Открой в браузере: " + info;
                Debug.Log("[LAN] host started port=" + actualPort + " webRoot=" + webRoot + " info=" + info + " startWave=" + startWave);
            }
            else
            {
                statusText = "Не удалось занять порт " + basePort + ".." + (basePort + 9);
                connectText = "";
                Debug.LogError("[LAN] host failed to start on ports " + basePort + ".." + (basePort + 9));
            }
#endif
        }

        private void OnDestroy()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (server != null) { server.Stop(); server = null; }
#endif
            if (panelTexture != null) Destroy(panelTexture);
            if (whiteTexture != null) Destroy(whiteTexture);
            if (buttonTexture != null) Destroy(buttonTexture);
            if (buttonActiveTexture != null) Destroy(buttonActiveTexture);
        }

        private static string GetArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return null;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (bannerTime > 0f) bannerTime -= dt;
            if (feedTime > 0f) feedTime -= dt;
            if (hitVignette > 0f) hitVignette = Mathf.Max(0f, hitVignette - dt * 2.5f);

#if UNITY_WEBGL && !UNITY_EDITOR
            UpdateClient(dt);
#else
            if (isHost && server != null) UpdateHost(dt);
#endif
            UpdateLocalPredictionAndView(dt);
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        private void UpdateHost(float dt)
        {
            Vector2 move;
            bool attack;
            ReadHostInput(out move, out attack);
            moveInput = move;
            attackHeld = attack;

            server.SetInput(localId, moveInput.x, moveInput.y, attackHeld ? BtnAttack : 0);
            server.Tick(dt);

            hostEvents.Clear();
            server.DrainHostEvents(hostEvents);
            for (int i = 0; i < hostEvents.Count; i++) ProcessEvent(hostEvents[i]);
            if (server.Port > 0)
            {
                statusText = "HTTP+WebSocket порт " + server.Port + "  •  клиентов: " + server.ClientCount;
            }
            GameSnapshot fresh = server.GetLatestSnapshot();
            CopySnapshot(fresh, snapshot);
            hasSnapshot = true;
            ownFound = false;
            for (int i = 0; i < snapshot.Players.Count; i++)
            {
                if (snapshot.Players[i].Id == localId) { ownState = snapshot.Players[i]; ownFound = true; break; }
            }
        }

        private static void CopySnapshot(GameSnapshot from, GameSnapshot to)
        {
            to.Wave = from.Wave;
            to.Phase = from.Phase;
            to.PhaseTime = from.PhaseTime;
            to.TeamScore = from.TeamScore;
            to.AliveEnemies = from.AliveEnemies;
            to.SpawnRemaining = from.SpawnRemaining;
            to.Players.Clear();
            to.Players.AddRange(from.Players);
            to.Enemies.Clear();
            to.Enemies.AddRange(from.Enemies);
        }
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
        private void UpdateClient(float dt)
        {
            bool connected = false;
            int wsState = LanWs_State();
            if (wsState == 1)
            {
                connected = true;
                statusText = "WebSocket: подключено";
                int processed = 0;
                while (processed < 128)
                {
                    string message = LanWs_Poll();
                    if (string.IsNullOrEmpty(message)) break;
                    HandleServerMessage(message);
                    processed++;
                }
                ReadClientInput(out moveInput, out attackHeld);
                sendTimer -= dt;
                bool attackEdge = attackHeld && !lastSentAttack;
                if (sendTimer <= 0f || attackEdge)
                {
                    sendTimer = SendInterval;
                    lastSentAttack = attackHeld;
                    string msg = "I|" + moveInput.x.ToString("F3", Inv) + "|" + moveInput.y.ToString("F3", Inv) + "|" +
                                 (attackHeld ? BtnAttack : 0);
                    LanWs_Send(msg);
                }
            }
            else
            {
                moveInput = Vector2.zero;
                attackHeld = false;
                lastSentAttack = false;
                if (wsState == 0)
                {
                    statusText = "WebSocket: подключение...";
                }
                else
                {
                    statusText = "WebSocket: нет связи, переподключение...";
                    reconnectTimer -= dt;
                    if (reconnectTimer <= 0f)
                    {
                        reconnectTimer = 3f;
                        LanWs_Connect(wsUrl);
                    }
                }
            }
            // Если сообщения пришли в этом кадре, but connected false branch is skipped; nothing else needed.
            if (connected)
            {
                ownFound = false;
                for (int i = 0; i < snapshot.Players.Count; i++)
                {
                    if (snapshot.Players[i].Id == localId) { ownState = snapshot.Players[i]; ownFound = true; break; }
                }
            }
            else
            {
                // На обрыве связи не двигаем персонажа предсказанием.
                ownFound = ownFound && false;
            }
        }

        private void HandleServerMessage(string msg)
        {
            if (string.IsNullOrEmpty(msg) || msg.Length < 2) return;
            if (msg[0] == 'W' && msg[1] == '|')
            {
                int id;
                if (int.TryParse(msg.Substring(2).Trim(), NumberStyles.Integer, Inv, out id))
                {
                    if (localId != id)
                    {
                        localId = id;
                        predictionInit = false;
                        wasDead = false;
                    }
                    Debug.Log("[LAN] welcome id=" + id);
                }
                return;
            }
            if (msg[0] == 'G' && msg[1] == '|')
            {
                if (LanSnapshotCodec.TryDecode(msg, snapshot))
                {
                    hasSnapshot = true;
                    ownFound = false;
                    for (int i = 0; i < snapshot.Players.Count; i++)
                    {
                        if (snapshot.Players[i].Id == localId) { ownState = snapshot.Players[i]; ownFound = true; break; }
                    }
                }
                return;
            }
            if (msg[0] == 'V' && msg[1] == '|')
            {
                LanEvent ev;
                if (LanSnapshotCodec.TryDecodeEvent(msg, out ev)) ProcessEvent(ev);
            }
        }
#endif

        private void UpdateLocalPredictionAndView(float dt)
        {
            if (!hasSnapshot) { ownFound = false; }
            localHasPrediction = false;
            localMoving = false;
            Vector3 predicted = predictedPos;
            float yaw = predictedYaw;

            if (ownFound)
            {
                Vector3 serverPos = new Vector3(ownState.X, 0f, ownState.Z);
                if (ownState.Dead)
                {
                    localHasPrediction = false;
                    localMoving = false;
                    wasDead = true;
                    predictionInit = false;
                    predictedPos = serverPos;
                    predictedYaw = ownState.Yaw;
                }
                else
                {
                    if (!predictionInit || wasDead)
                    {
                        predictedPos = serverPos;
                        predictedYaw = ownState.Yaw;
                        predictionInit = true;
                        wasDead = false;
                    }
                    Vector2 mv = moveInput;
                    float len = Mathf.Sqrt(mv.x * mv.x + mv.y * mv.y);
                    localMoving = len > 0.05f;
                    if (localMoving)
                    {
                        if (len > 1f) { mv.x /= len; mv.y /= len; }
                        predictedPos.x = Mathf.Clamp(predictedPos.x + mv.x * LanGameRules.PlayerMoveSpeed * dt,
                            -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                        predictedPos.z = Mathf.Clamp(predictedPos.z + mv.y * LanGameRules.PlayerMoveSpeed * dt,
                            -LanGameRules.ArenaHalf, LanGameRules.ArenaHalf);
                        float targetYaw = Mathf.Atan2(mv.x, mv.y) * Mathf.Rad2Deg;
                        predictedYaw = Mathf.MoveTowardsAngle(predictedYaw, targetYaw, 900f * dt);
                    }
                    else
                    {
                        predictedYaw = Mathf.MoveTowardsAngle(predictedYaw, ownState.Yaw, 900f * dt);
                    }

                    // Мягкая коррекция по серверу: без рывков и без «магнитного» торможения в движении.
                    float ex = serverPos.x - predictedPos.x;
                    float ez = serverPos.z - predictedPos.z;
                    float err = Mathf.Sqrt(ex * ex + ez * ez);
                    if (err > 2.2f)
                    {
                        predictedPos = serverPos;
                    }
                    else if (!localMoving && err > 0.01f)
                    {
                        float k = 1f - Mathf.Exp(-12f * dt);
                        predictedPos.x += ex * k;
                        predictedPos.z += ez * k;
                    }
                    else if (err > 0.75f)
                    {
                        float k = 1f - Mathf.Exp(-2.5f * dt);
                        predictedPos.x += ex * k;
                        predictedPos.z += ez * k;
                    }
                    localHasPrediction = true;
                }
            }
            else
            {
                localHasPrediction = false;
                localMoving = false;
                predictionInit = false;
                wasDead = false;
            }

            predicted = predictedPos;
            yaw = predictedYaw;
            view.UpdateView(snapshot, localId, dt, localHasPrediction && hasSnapshot, predicted, yaw, localMoving);

            Vector3 focus = Vector3.zero;
            LanGameView.PlayerView ownView;
            if (localId >= 0 && view.Players.TryGetValue(localId, out ownView) && ownView.Root != null)
            {
                focus = ownView.Root.transform.position;
            }
            view.UpdateCamera(focus, dt);
        }

        private static Vector2 ReadKeyboardMove()
        {
            float x = 0f, z = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) z -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) z += 1f;
            Vector2 v = new Vector2(x, z);
            if (v.sqrMagnitude > 1f) v.Normalize();
            return v;
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        private static void ReadHostInput(out Vector2 move, out bool attack)
        {
            move = ReadKeyboardMove();
            attack = Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.J) || Input.GetKey(KeyCode.K) ||
                     Input.GetMouseButton(0);
        }
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
        private bool TouchInAttackZone(Vector2 pos)
        {
            float size = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.34f, 104f, 156f);
            // Input/touch координаты идут снизу вверх, кнопка нарисована в правом нижнем углу.
            return pos.x >= Screen.width - size - 40f && pos.y >= 8f && pos.y <= size + 40f;
        }

        private void ReadClientInput(out Vector2 move, out bool attack)
        {
            move = ReadKeyboardMove();
            attack = Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.J) || Input.GetKey(KeyCode.K);
            int touchCount = Input.touchCount;
            if (touchCount > 0)
            {
                bool activeFound = false;
                for (int i = 0; i < touchCount; i++)
                {
                    Touch t = Input.GetTouch(i);
                    if (t.fingerId != moveFingerId) continue;
                    activeFound = true;
                    float radius = Mathf.Max(55f, Mathf.Min(Screen.width, Screen.height) * 0.15f);
                    Vector2 d = (t.position - touchAnchor) / radius;
                    if (d.magnitude > 1f) d.Normalize();
                    if (d.magnitude > 0.12f) move += new Vector2(d.x, d.y);
                }
                if (!activeFound) moveFingerId = -1;
                for (int i = 0; i < touchCount; i++)
                {
                    Touch t = Input.GetTouch(i);
                    if (t.fingerId == moveFingerId) continue;
                    if (TouchInAttackZone(t.position))
                    {
                        attack = true;
                    }
                    else if (moveFingerId < 0)
                    {
                        moveFingerId = t.fingerId;
                        touchAnchor = t.position;
                    }
                }
            }
            else
            {
                moveFingerId = -1;
                if (Input.GetMouseButton(0)) attack = true;
            }
            if (move.sqrMagnitude > 1f) move.Normalize();
        }
#endif

        private void ProcessEvent(LanEvent e)
        {
            switch (e.Type)
            {
                case 'W':
                    bannerText = "ВОЛНА " + e.A;
                    bannerTime = 2.3f;
                    SetFeed("Волна " + e.A + " началась!");
                    break;
                case 'C':
                    bannerText = "ВОЛНА " + e.A + " ПРОЙДЕНА!";
                    bannerTime = 2.2f;
                    SetFeed("Передышка " + LanGameRules.PrepNextWave.ToString("F0", Inv) + " с • +" + (20 * e.A) + " к командному счёту");
                    break;
                case 'H':
                    view.FlashEnemy(e.A);
                    if (e.B > 0) view.AddFloater(e.X, e.Z, 2.45f, "-" + e.B, new Color(1f, 0.86f, 0.35f, 1f));
                    break;
                case 'K':
                    view.AddFloater(e.X, e.Z, 2.9f, "+" + e.C, new Color(0.55f, 1f, 0.65f, 1f));
                    if (e.B == localId) SetFeed("Вы убили: " + LanGameRules.EnemyName(e.D) + "  +" + e.C);
                    else if (e.B >= 0) SetFeed("Игрок " + e.B + " убил: " + LanGameRules.EnemyName(e.D) + "  +" + e.C);
                    break;
                case 'S':
                    if (e.B == 3)
                    {
                        SetFeed("БОСС НА АРЕНЕ! Держитесь вместе!");
                        bannerText = "БОСС!";
                        bannerTime = 1.8f;
                    }
                    break;
                case 'P':
                    view.FlashPlayer(e.A);
                    if (e.B > 0) view.AddFloater(e.X, e.Z, 2.4f, "-" + e.B, new Color(1f, 0.42f, 0.36f, 1f));
                    if (e.A == localId) hitVignette = 0.85f;
                    break;
                case 'D':
                    SetFeed("Игрок " + e.A + " погиб • возрождение через " + LanGameRules.PlayerRespawnTime.ToString("F0", Inv) + " с");
                    break;
                case 'R':
                    SetFeed("Игрок " + e.A + " вернулся в бой");
                    break;
            }
        }

        private void SetFeed(string text)
        {
            feedText = text;
            feedTime = 3.5f;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private static string ResolveWebSocketUrl()
        {
            string page = Application.absoluteURL;
            if (!string.IsNullOrEmpty(page))
            {
                try
                {
                    Uri uri = new Uri(page);
                    string overrideHost = null;
                    string query = uri.Query;
                    if (!string.IsNullOrEmpty(query))
                    {
                        string q = query.TrimStart('?');
                        foreach (string part in q.Split('&'))
                        {
                            if (part.StartsWith("host=", StringComparison.OrdinalIgnoreCase))
                            {
                                overrideHost = Uri.UnescapeDataString(part.Substring(5));
                            }
                        }
                    }
                    string scheme = uri.Scheme == "https" ? "wss" : "ws";
                    string authority = string.IsNullOrEmpty(overrideHost) ? uri.Authority : overrideHost;
                    return scheme + "://" + authority + "/ws";
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[LAN] absoluteURL parse failed: " + page + " / " + e.Message);
                }
            }
            return "ws://127.0.0.1:8080/ws";
        }
#endif

#if !UNITY_WEBGL || UNITY_EDITOR
        private static string ResolveWebRoot()
        {
            string dataPath = Application.dataPath;
            string appDir = Path.GetDirectoryName(dataPath);
            string[] candidates = new string[]
            {
                Path.Combine(appDir, "webclient"),
                Path.Combine(dataPath, "webclient"),
                Path.Combine(Directory.GetCurrentDirectory(), "Builds", "LanWebClient"),
                Path.Combine(Directory.GetCurrentDirectory(), "Builds", "LanHost", "webclient")
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                string c = candidates[i];
                if (Directory.Exists(c) && File.Exists(Path.Combine(c, "index.html")))
                {
                    return Path.GetFullPath(c);
                }
            }
            return Path.Combine(appDir, "webclient");
        }
#endif

        // ------------------------------------------------------------------ HUD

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
            if (panelStyle != null) return;
            hudFont = Resources.Load<Font>("Fonts/Inter-Regular");
            panelTexture = MakeTexture(new Color(0.035f, 0.05f, 0.075f, 0.86f));
            whiteTexture = MakeTexture(Color.white);
            buttonTexture = MakeTexture(new Color(0.72f, 0.24f, 0.12f, 0.84f));
            buttonActiveTexture = MakeTexture(new Color(1f, 0.58f, 0.16f, 0.96f));

            panelStyle = new GUIStyle(GUI.skin.box);
            panelStyle.normal.background = panelTexture;
            panelStyle.border = new RectOffset(0, 0, 0, 0);

            titleStyle = new GUIStyle(GUI.skin.label);
            titleStyle.fontStyle = FontStyle.Bold;
            titleStyle.normal.textColor = new Color(0.55f, 1f, 0.68f, 1f);
            titleStyle.clipping = TextClipping.Clip;
            titleStyle.wordWrap = false;

            textStyle = new GUIStyle(GUI.skin.label);
            textStyle.normal.textColor = new Color(0.91f, 0.94f, 0.97f, 1f);
            textStyle.clipping = TextClipping.Clip;
            textStyle.wordWrap = false;

            smallStyle = new GUIStyle(GUI.skin.label);
            smallStyle.normal.textColor = new Color(0.80f, 0.86f, 0.92f, 1f);
            smallStyle.clipping = TextClipping.Clip;
            smallStyle.wordWrap = false;

            smallBoldStyle = new GUIStyle(smallStyle);
            smallBoldStyle.fontStyle = FontStyle.Bold;
            smallBoldStyle.normal.textColor = new Color(0.62f, 0.86f, 0.98f, 1f);

            hintStyle = new GUIStyle(GUI.skin.label);
            hintStyle.normal.textColor = new Color(0.62f, 0.72f, 0.82f, 1f);
            hintStyle.clipping = TextClipping.Clip;
            hintStyle.wordWrap = false;

            feedStyle = new GUIStyle(GUI.skin.label);
            feedStyle.fontStyle = FontStyle.Bold;
            feedStyle.normal.textColor = new Color(1f, 0.84f, 0.42f, 1f);
            feedStyle.clipping = TextClipping.Clip;
            feedStyle.wordWrap = false;

            bannerStyle = new GUIStyle(GUI.skin.label);
            bannerStyle.fontStyle = FontStyle.Bold;
            bannerStyle.alignment = TextAnchor.MiddleCenter;
            bannerStyle.normal.textColor = Color.white;

            buttonStyle = new GUIStyle(GUI.skin.label);
            buttonStyle.fontStyle = FontStyle.Bold;
            buttonStyle.alignment = TextAnchor.MiddleCenter;
            buttonStyle.normal.textColor = Color.white;

            if (hudFont != null)
            {
                titleStyle.font = hudFont;
                textStyle.font = hudFont;
                smallStyle.font = hudFont;
                smallBoldStyle.font = hudFont;
                hintStyle.font = hudFont;
                feedStyle.font = hudFont;
                bannerStyle.font = hudFont;
                buttonStyle.font = hudFont;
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
            float scale = Mathf.Clamp(Screen.height / 720f, 0.72f, 1.2f);
            float pad = 14f * scale;
            float x0 = 12f;
            float y0 = 12f;
            int fsTitle = Mathf.Clamp(Mathf.RoundToInt(26f * scale), 15, 32);
            int fsText = Mathf.Clamp(Mathf.RoundToInt(17f * scale), 11, 22);
            int fsSmall = Mathf.Clamp(Mathf.RoundToInt(14f * scale), 10, 18);
            int fsHint = Mathf.Clamp(Mathf.RoundToInt(13f * scale), 9, 16);
            titleStyle.fontSize = fsTitle;
            textStyle.fontSize = fsText;
            smallStyle.fontSize = fsSmall;
            smallBoldStyle.fontSize = fsSmall;
            hintStyle.fontSize = fsHint;
            feedStyle.fontSize = fsText;
            buttonStyle.fontSize = fsHint;

            float lineH = fsText + 7f * scale;
            float smallH = fsSmall + 6f * scale;
            float titleH = fsTitle + 8f * scale;
            float hpBarH = 8f * scale;
            float panelW = Mathf.Min(Screen.width - 24f, 620f);
            bool showConnect = isHost && !string.IsNullOrEmpty(connectText);
            int playerRows = Mathf.Min(snapshot.Players.Count, 7);

            // Лёгкая красная виньетка при получении урона.
            float lowHpAlpha = 0f;
            if (ownFound && !ownState.Dead)
            {
                float hpFrac = ownState.MaxHp > 0 ? (float)ownState.Hp / ownState.MaxHp : 1f;
                if (hpFrac < 0.4f) lowHpAlpha = (0.4f - hpFrac) * 0.35f;
            }
            float vignette = Mathf.Max(hitVignette * 0.22f, lowHpAlpha);
            if (vignette > 0.005f)
            {
                GUI.color = new Color(0.85f, 0.08f, 0.06f, vignette);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), whiteTexture);
                GUI.color = Color.white;
            }

            DrawWorldBars(scale);

            float panelH = pad * 2f + titleH + lineH * (5f + (showConnect ? 1f : 0f) + 1f) + hpBarH + 6f * scale +
                           smallH * (1f + playerRows) + 6f * scale;
            Rect panel = new Rect(x0, y0, panelW, panelH);
            GUI.Box(panel, GUIContent.none, panelStyle);

            float x = panel.x + pad;
            float y = panel.y + pad * 0.8f;
            float innerW = panelW - pad * 2f;

            GUI.Label(new Rect(x, y, innerW, titleH), "ZOMBIEWAVES LAN  •  " + roleTitle, titleStyle);
            y += titleH;
            GUI.Label(new Rect(x, y, innerW, lineH), statusText, textStyle);
            y += lineH;
            if (showConnect)
            {
                GUI.Label(new Rect(x, y, innerW, lineH), connectText, textStyle);
                y += lineH;
            }

            string waveLine;
            if (snapshot.Phase == 0)
            {
                int next = snapshot.Wave + 1;
                waveLine = "Волна " + next + " через " + Mathf.Max(0f, snapshot.PhaseTime).ToString("F1", Inv) + " с  •  Командный счёт: " + snapshot.TeamScore;
            }
            else
            {
                waveLine = "Волна " + snapshot.Wave + "  •  БОЙ  •  Командный счёт: " + snapshot.TeamScore;
            }
            GUI.Label(new Rect(x, y, innerW, lineH), waveLine, textStyle);
            y += lineH;

            string enemyLine = "Врагов на арене: " + snapshot.AliveEnemies;
            if (snapshot.SpawnRemaining > 0) enemyLine += "  (+" + snapshot.SpawnRemaining + " в очереди)";
            GUI.Label(new Rect(x, y, innerW, lineH), enemyLine, textStyle);
            y += lineH;

            string ownLine;
            if (ownFound)
            {
                if (ownState.Dead)
                    ownLine = "Вы (игрок " + ownState.Id + ") погибли  •  возрождение через " + Mathf.Max(0f, ownState.Respawn).ToString("F1", Inv) + " с  •  счёт " + ownState.Score;
                else
                    ownLine = "Вы (игрок " + ownState.Id + "):  HP " + ownState.Hp + "/" + ownState.MaxHp + "  •  счёт " + ownState.Score + "  •  убийств " + ownState.Kills;
            }
            else
            {
                ownLine = isHost ? "Ожидание симуляции..." : "Ожидание подключения к хосту...";
            }
            GUI.Label(new Rect(x, y, innerW, lineH), ownLine, textStyle);
            y += lineH;

            // Полоса здоровья своего персонажа.
            float hpFracBar = 0f;
            if (ownFound && ownState.MaxHp > 0) hpFracBar = Mathf.Clamp01((float)ownState.Hp / ownState.MaxHp);
            GUI.color = new Color(0.12f, 0.14f, 0.17f, 0.95f);
            GUI.DrawTexture(new Rect(x, y + 2f * scale, innerW, hpBarH), whiteTexture);
            if (!ownFound || !ownState.Dead)
            {
                Color hpCol = Color.Lerp(new Color(0.92f, 0.22f, 0.18f), new Color(0.30f, 0.86f, 0.40f), hpFracBar);
                GUI.color = hpCol;
                GUI.DrawTexture(new Rect(x, y + 2f * scale, innerW * hpFracBar, hpBarH), whiteTexture);
            }
            GUI.color = Color.white;
            y += hpBarH + 6f * scale;

            string hint = isHost
                ? "WASD / стрелки — движение  •  Пробел / ЛКМ — удар"
                : "WASD / джойстик — движение  •  Пробел / ЛКМ / УДАР — атака";
            GUI.Label(new Rect(x, y, innerW, lineH), hint, hintStyle);
            y += lineH;

            if (feedTime <= 0f) feedText = "Волновая оборона: одна команда, общий счёт";
            feedStyle.normal.textColor = feedTime > 0f ? new Color(1f, 0.84f, 0.42f, 1f) : new Color(0.62f, 0.72f, 0.82f, 1f);
            GUI.Label(new Rect(x, y, innerW, lineH), feedText, feedStyle);
            y += lineH + 3f * scale;

            GUI.Label(new Rect(x, y, innerW, smallH), "Игроки:", smallBoldStyle);
            y += smallH;
            for (int i = 0; i < snapshot.Players.Count && i < 7; i++)
            {
                PlayerState ps = snapshot.Players[i];
                GUI.color = ColorForPlayer(ps.Id);
                float dot = 9f * scale;
                GUI.DrawTexture(new Rect(x, y + (smallH - dot) * 0.5f, dot, dot), whiteTexture);
                GUI.color = Color.white;
                string row = "Игрок " + ps.Id + (ps.Id == localId ? " (вы)" : "") +
                             (ps.Dead
                                 ? "  •  погиб (" + Mathf.Max(0f, ps.Respawn).ToString("F1", Inv) + " с)"
                                 : "  •  HP " + ps.Hp + "/" + ps.MaxHp) +
                             "  •  счёт " + ps.Score + "  •  убийств " + ps.Kills;
                GUI.Label(new Rect(x + dot + 6f * scale, y, innerW - dot - 6f * scale, smallH), row, smallStyle);
                y += smallH;
            }

            // Большой баннер волны.
            if (bannerTime > 0f && !string.IsNullOrEmpty(bannerText))
            {
                float alpha = Mathf.Clamp01(bannerTime / 0.5f);
                int fsBanner = Mathf.Clamp(Mathf.RoundToInt(46f * scale), 24, 62);
                bannerStyle.fontSize = fsBanner;
                float bw = Screen.width;
                float by = Screen.height * 0.16f;
                bannerStyle.normal.textColor = new Color(0f, 0f, 0f, 0.7f * alpha);
                GUI.Label(new Rect(3f, by + 3f, bw, fsBanner + 16f), bannerText, bannerStyle);
                bannerStyle.normal.textColor = new Color(1f, 0.92f, 0.62f, alpha);
                GUI.Label(new Rect(0f, by, bw, fsBanner + 16f), bannerText, bannerStyle);
            }

            DrawFloatingTexts(scale);

#if UNITY_WEBGL && !UNITY_EDITOR
            DrawAttackButton(scale);
#endif
        }

        private void DrawWorldBars(float scale)
        {
            Camera cam = view.WorldCamera;
            if (cam == null) return;
            float w = Mathf.Clamp(58f * scale, 36f, 80f);
            for (int i = 0; i < view.Enemies.Count; i++)
            {
                LanGameView.EnemyView ev = view.Enemies[i];
                if (ev.Root == null || ev.State == 2) continue;
                Vector3 sp = cam.WorldToScreenPoint(ev.Root.transform.position + Vector3.up * (2.35f * ev.Scale));
                if (sp.z <= 0.5f || sp.x < -80f || sp.x > Screen.width + 80f || sp.y < -40f || sp.y > Screen.height + 40f) continue;
                float bw = ev.Type == 3 ? w * 1.8f : (ev.Type == 2 ? w * 1.3f : w);
                float frac = ev.MaxHp > 0f ? Mathf.Clamp01(ev.Hp / ev.MaxHp) : 0f;
                Color fill = ev.Type == 3 ? new Color(0.86f, 0.45f, 1f) : new Color(0.94f, 0.30f, 0.24f);
                DrawScreenBar(sp.x - bw * 0.5f, Screen.height - sp.y, bw, 6f * scale + 1f, frac, fill);
                if (ev.Type == 3)
                {
                    smallBoldStyle.alignment = TextAnchor.MiddleCenter;
                    smallBoldStyle.normal.textColor = new Color(0.92f, 0.78f, 1f, 0.95f);
                    GUI.Label(new Rect(sp.x - 100f, Screen.height - sp.y - 22f * scale, 200f, 20f * scale), "БОСС", smallBoldStyle);
                    smallBoldStyle.alignment = TextAnchor.UpperLeft;
                    smallBoldStyle.normal.textColor = new Color(0.62f, 0.86f, 0.98f, 1f);
                }
            }
            for (int i = 0; i < snapshot.Players.Count; i++)
            {
                PlayerState ps = snapshot.Players[i];
                if (ps.Id == localId) continue;
                LanGameView.PlayerView pv;
                if (!view.Players.TryGetValue(ps.Id, out pv) || pv.Root == null) continue;
                Vector3 sp = cam.WorldToScreenPoint(pv.Root.transform.position + Vector3.up * 2.35f);
                if (sp.z <= 0.5f || sp.x < -80f || sp.x > Screen.width + 80f || sp.y < -40f || sp.y > Screen.height + 40f) continue;
                float bw = w * 0.95f;
                float frac = ps.MaxHp > 0 ? Mathf.Clamp01((float)ps.Hp / ps.MaxHp) : 0f;
                DrawScreenBar(sp.x - bw * 0.5f, Screen.height - sp.y, bw, 6f * scale + 1f, frac, ColorForPlayer(ps.Id));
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

        private void DrawFloatingTexts(float scale)
        {
            Camera cam = view.WorldCamera;
            if (cam == null || view.Floaters.Count == 0) return;
            int fs = Mathf.Clamp(Mathf.RoundToInt(20f * scale), 13, 24);
            GUIStyle style = new GUIStyle(textStyle);
            style.fontSize = fs;
            style.fontStyle = FontStyle.Bold;
            style.alignment = TextAnchor.MiddleCenter;
            for (int i = 0; i < view.Floaters.Count; i++)
            {
                LanGameView.FloatingText f = view.Floaters[i];
                float t = f.Life > 0f ? Mathf.Clamp01(f.Age / f.Life) : 1f;
                Vector3 world = f.World + Vector3.up * (t * 1.3f);
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0.5f) continue;
                float alpha = t < 0.7f ? 1f : Mathf.Clamp01((1f - t) / 0.3f);
                float gx = sp.x - 90f;
                float gy = Screen.height - sp.y - fs;
                style.normal.textColor = new Color(0f, 0f, 0f, 0.65f * alpha);
                GUI.Label(new Rect(gx + 1.5f, gy + 1.5f, 180f, fs + 8f), f.Text, style);
                style.normal.textColor = new Color(f.Color.r, f.Color.g, f.Color.b, alpha);
                GUI.Label(new Rect(gx, gy, 180f, fs + 8f), f.Text, style);
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void DrawAttackButton(float scale)
        {
            float size = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.34f, 104f, 156f);
            Rect rect = new Rect(Screen.width - size - 24f, Screen.height - size - 24f, size, size);
            Texture2D tex = attackHeld ? buttonActiveTexture : buttonTexture;
            GUI.color = new Color(1f, 1f, 1f, attackHeld ? 1f : 0.88f);
            GUI.DrawTexture(rect, tex);
            GUI.color = Color.white;
            GUI.Box(rect, GUIContent.none, GUIStyle.none);
            buttonStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(size * 0.19f), 14, 28);
            buttonStyle.normal.textColor = Color.white;
            GUI.Label(rect, "УДАР", buttonStyle);
        }
#endif
    }
}
