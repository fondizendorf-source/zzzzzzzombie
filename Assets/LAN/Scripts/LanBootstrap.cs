using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.Universal;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.IO;
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace LanPrototype
{
    /// <summary>
    /// Минимальный сетевой прототип: куб-игрок.
    /// Windows exe — хост (HTTP-сервер раздаёт WebGL-клиент + WebSocket-сервер),
    /// WebGL-клиент в браузере подключается по WebSocket и синхронизирует куб.
    /// </summary>
    public class LanBootstrap : MonoBehaviour
    {
        private const float MoveSpeed = 6f;
        private const float ArenaHalf = 15f;
        private const float SendInterval = 1f / 15f;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private class RemoteCube
        {
            public Transform Transform;
            public Vector3 Target;
        }

        private Transform localCube;
        private readonly Dictionary<int, RemoteCube> remoteCubes = new Dictionary<int, RemoteCube>();
        private readonly List<int> removeBuffer = new List<int>();
        private Material cubeMaterialTemplate;
        private bool isHost;
        private int localId = -1;
        private string roleTitle = "";
        private string statusText = "Запуск...";
        private string connectText = "";
        private float sendTimer;
        private float reconnectTimer;
        private string wsUrl = "";
        private int lastSnapshotPlayers;
        private GUIStyle panelStyle;
        private GUIStyle titleStyle;
        private GUIStyle textStyle;
        private Texture2D panelTexture;
        private Font hudFont;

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
            BuildEnvironment();
        }

        private void Start()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            isHost = false;
            roleTitle = "LAN-КЛИЕНТ (браузер)";
            wsUrl = ResolveWebSocketUrl();
            connectText = "Подключение: " + wsUrl;
            localId = -1;
            localCube = CreateCube(-1, Vector3.zero);
            SetCubeColor(localCube.gameObject, new Color(1f, 0.65f, 0.15f));
            LanWs_Connect(wsUrl);
            Debug.Log("[LAN] client connect -> " + wsUrl);
#else
            isHost = true;
            roleTitle = "ХОСТ (ПК)";
            localId = 0;
            localCube = CreateCube(0, new Vector3(-3f, 0.5f, 0f));
            int basePort = 8080;
            string argPort = GetArg(Environment.GetCommandLineArgs(), "-lanport");
            if (!string.IsNullOrEmpty(argPort)) int.TryParse(argPort, out basePort);
            string webRoot = ResolveWebRoot();
            server = new LanHostServer(webRoot, basePort, 10);
            int actualPort = server.Start();
            if (actualPort > 0)
            {
                statusText = "HTTP+WebSocket сервер: порт " + actualPort;
                connectText = "Открой в браузере: " + server.GetConnectInfo();
                Debug.Log("[LAN] host started port=" + actualPort + " webRoot=" + webRoot + " info=" + server.GetConnectInfo());
            }
            else
            {
                statusText = "Не удалось занять порт " + basePort + ".." + (basePort + 9);
                Debug.LogError("[LAN] host failed to start on ports " + basePort + ".." + (basePort + 9));
            }
            server.SetState(0, localCube.position);
#endif
        }

        private void OnDestroy()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (server != null) { server.Stop(); server = null; }
#endif
            if (panelTexture != null) Destroy(panelTexture);
        }

        private static string GetArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return null;
        }

        private void BuildEnvironment()
        {
            cubeMaterialTemplate = Resources.Load<Material>("LanMaterials/Cube");
            Material groundTemplate = Resources.Load<Material>("LanMaterials/Ground");

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -0.1f, 0f);
            ground.transform.localScale = new Vector3(40f, 0.2f, 40f);
            Collider groundCollider = ground.GetComponent<Collider>();
            if (groundCollider != null) Destroy(groundCollider);
            SetCubeColor(ground, new Color(0.22f, 0.38f, 0.20f), groundTemplate);

            GameObject lightGo = new GameObject("Sun");
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.86f);
            light.intensity = 1.3f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            if (lightGo.GetComponent<UniversalAdditionalLightData>() == null) lightGo.AddComponent<UniversalAdditionalLightData>();

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.10f, 0.15f, 1f);
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            camGo.transform.position = new Vector3(0f, 11f, -13f);
            camGo.transform.rotation = Quaternion.Euler(38f, 0f, 0f);
            camGo.AddComponent<AudioListener>();
            if (camGo.GetComponent<UniversalAdditionalCameraData>() == null) camGo.AddComponent<UniversalAdditionalCameraData>();
        }

        private void SetCubeColor(GameObject go, Color color, Material template = null)
        {
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer == null) return;
            Material source = template != null ? template : cubeMaterialTemplate;
            Material mat = source != null ? new Material(source) : renderer.material;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            mat.color = color;
            renderer.material = mat;
        }

        private static Color ColorForId(int id)
        {
            if (id == 0) return new Color(0.20f, 0.90f, 0.35f);
            if (id < 0) return new Color(1f, 0.65f, 0.15f);
            float h = Mathf.Repeat(0.55f + id * 0.11f, 1f);
            return Color.HSVToRGB(h, 0.65f, 0.95f);
        }

        private Transform CreateCube(int id, Vector3 pos)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = id < 0 ? "LocalPlayer" : "Player_" + id;
            go.transform.position = pos;
            go.transform.localScale = Vector3.one;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            SetCubeColor(go, ColorForId(id));
            return go.transform;
        }

        private void Update()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            UpdateClient();
#else
            if (isHost) UpdateHost();
#endif
            UpdateRemoteCubes();
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        private void UpdateHost()
        {
            float dt = Time.unscaledDeltaTime;
            ApplyMove(localCube, ReadKeyboardMove(), dt);
            if (server == null) { statusText = "Сервер не запущен"; return; }

            server.SetState(0, localCube.position);
            ApplySnapshot(server.GetStatesSnapshot(), 0);
            server.Tick(dt);
            int clients = server.ClientCount;
            if (server.Port > 0)
            {
                statusText = "HTTP+WebSocket порт " + server.Port + "  •  клиентов: " + clients;
            }
        }
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
        private void UpdateClient()
        {
            float dt = Time.unscaledDeltaTime;
            int wsState = LanWs_State();
            if (wsState == 1)
            {
                statusText = "WebSocket: подключено";
                int processed = 0;
                while (processed < 64)
                {
                    string message = LanWs_Poll();
                    if (string.IsNullOrEmpty(message)) break;
                    HandleServerMessage(message);
                    processed++;
                }
                ApplyMove(localCube, ReadClientMove(), dt);
                sendTimer -= dt;
                if (sendTimer <= 0f)
                {
                    sendTimer = SendInterval;
                    Vector3 p = localCube.position;
                    string msg = "P|" + p.x.ToString("F3", Inv) + "|" + p.y.ToString("F3", Inv) + "|" + p.z.ToString("F3", Inv);
                    LanWs_Send(msg);
                }
            }
            else if (wsState == 0)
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
#endif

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

#if UNITY_WEBGL && !UNITY_EDITOR
        private static Vector2 ReadClientMove()
        {
            Vector2 v = ReadKeyboardMove();
            bool hasPointer = false;
            Vector2 pointer = Vector2.zero;
            if (Input.touchCount > 0)
            {
                pointer = Input.GetTouch(0).position;
                hasPointer = true;
            }
            else if (Input.GetMouseButton(0))
            {
                pointer = Input.mousePosition;
                hasPointer = true;
            }
            if (hasPointer)
            {
                Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                float radius = Mathf.Max(40f, Mathf.Min(Screen.width, Screen.height) * 0.22f);
                Vector2 d = (pointer - center) / radius;
                if (d.magnitude > 1f) d.Normalize();
                if (d.magnitude > 0.12f) v += new Vector2(d.x, d.y);
            }
            if (v.sqrMagnitude > 1f) v.Normalize();
            return v;
        }
#endif

        private static void ApplyMove(Transform cube, Vector2 input, float dt)
        {
            if (cube == null || input.sqrMagnitude < 0.0001f) return;
            Vector3 p = cube.position;
            p.x = Mathf.Clamp(p.x + input.x * MoveSpeed * dt, -ArenaHalf, ArenaHalf);
            p.z = Mathf.Clamp(p.z + input.y * MoveSpeed * dt, -ArenaHalf, ArenaHalf);
            p.y = 0.5f;
            cube.position = p;
        }

        private void ApplySnapshot(List<PlayerState> states, int ownId)
        {
            HashSet<int> present = new HashSet<int>();
            for (int i = 0; i < states.Count; i++)
            {
                PlayerState s = states[i];
                if (s.Id == ownId) continue;
                present.Add(s.Id);
                RemoteCube rc;
                if (!remoteCubes.TryGetValue(s.Id, out rc))
                {
                    Vector3 pos = new Vector3(s.X, s.Y, s.Z);
                    rc = new RemoteCube { Transform = CreateCube(s.Id, pos), Target = pos };
                    remoteCubes[s.Id] = rc;
                }
                rc.Target = new Vector3(s.X, s.Y, s.Z);
            }
            removeBuffer.Clear();
            foreach (KeyValuePair<int, RemoteCube> kv in remoteCubes)
            {
                if (!present.Contains(kv.Key)) removeBuffer.Add(kv.Key);
            }
            for (int i = 0; i < removeBuffer.Count; i++)
            {
                int id = removeBuffer[i];
                RemoteCube rc = remoteCubes[id];
                if (rc.Transform != null) Destroy(rc.Transform.gameObject);
                remoteCubes.Remove(id);
            }
            lastSnapshotPlayers = states.Count;
        }

        private void ClearRemoteCubes()
        {
            foreach (KeyValuePair<int, RemoteCube> kv in remoteCubes)
            {
                if (kv.Value.Transform != null) Destroy(kv.Value.Transform.gameObject);
            }
            remoteCubes.Clear();
        }

        private void UpdateRemoteCubes()
        {
            if (remoteCubes.Count == 0) return;
            float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            foreach (KeyValuePair<int, RemoteCube> kv in remoteCubes)
            {
                RemoteCube rc = kv.Value;
                if (rc.Transform != null)
                {
                    rc.Transform.position = Vector3.Lerp(rc.Transform.position, rc.Target, t);
                }
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void HandleServerMessage(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            if (msg.Length > 2 && msg[0] == 'W' && msg[1] == '|')
            {
                int id;
                if (int.TryParse(msg.Substring(2).Trim(), NumberStyles.Integer, Inv, out id))
                {
                    if (localId != id)
                    {
                        ClearRemoteCubes();
                        localId = id;
                        SetCubeColor(localCube.gameObject, ColorForId(id));
                    }
                    Debug.Log("[LAN] welcome id=" + id);
                }
                return;
            }
            if (msg.Length > 2 && msg[0] == 'S' && msg[1] == '|')
            {
                List<PlayerState> parsed = new List<PlayerState>();
                string[] parts = msg.Substring(2).Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    string[] nums = parts[i].Split(',');
                    if (nums.Length < 4) continue;
                    int id;
                    float x, y, z;
                    if (int.TryParse(nums[0], NumberStyles.Integer, Inv, out id) &&
                        float.TryParse(nums[1], NumberStyles.Float, Inv, out x) &&
                        float.TryParse(nums[2], NumberStyles.Float, Inv, out y) &&
                        float.TryParse(nums[3], NumberStyles.Float, Inv, out z))
                    {
                        parsed.Add(new PlayerState { Id = id, X = x, Y = y, Z = z });
                    }
                }
                ApplySnapshot(parsed, localId);
            }
        }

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

        private void EnsureStyles()
        {
            if (panelStyle == null)
            {
                hudFont = Resources.Load<Font>("Fonts/Inter-Regular");
                panelTexture = new Texture2D(1, 1);
                panelTexture.SetPixel(0, 0, new Color(0.04f, 0.06f, 0.09f, 0.84f));
                panelTexture.Apply();
                panelStyle = new GUIStyle(GUI.skin.box);
                panelStyle.normal.background = panelTexture;
                titleStyle = new GUIStyle(GUI.skin.label);
                titleStyle.fontStyle = FontStyle.Bold;
                titleStyle.normal.textColor = new Color(0.55f, 1f, 0.65f, 1f);
                textStyle = new GUIStyle(GUI.skin.label);
                textStyle.normal.textColor = Color.white;
                if (hudFont != null)
                {
                    // Встроенный шрифт WebGL без кириллицы — берём Inter из Resources.
                    titleStyle.font = hudFont;
                    textStyle.font = hudFont;
                }
            }
            titleStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.05f), 15, 32);
            textStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.036f), 11, 24);
        }

        private void OnGUI()
        {
            EnsureStyles();
            float w = Mathf.Min(Screen.width - 24f, 760f);
            float pad = 16f;
            float lineH = textStyle.fontSize + 8f;
            float titleH = titleStyle.fontSize + 10f;
            float panelH = pad * 2f + titleH + lineH * 4.5f;
            Rect panel = new Rect(12f, 12f, w, panelH);
            GUI.Box(panel, GUIContent.none, panelStyle);

            float x = panel.x + pad;
            float y = panel.y + pad * 0.7f;
            GUI.Label(new Rect(x, y, w - pad * 2f, titleH), "ZOMBIEWAVES LAN • " + roleTitle, titleStyle);
            y += titleH;
            GUI.Label(new Rect(x, y, w - pad * 2f, lineH), statusText, textStyle);
            y += lineH;
            if (!string.IsNullOrEmpty(connectText))
            {
                GUI.Label(new Rect(x, y, w - pad * 2f, lineH), connectText, textStyle);
            }
            y += lineH;
            string counts;
            if (isHost)
            {
                int c = 0;
#if !UNITY_WEBGL || UNITY_EDITOR
                if (server != null) c = server.ClientCount;
#endif
                counts = "В игре: " + (c + 1) + " (хост + " + c + " кл.)";
            }
            else
            {
                counts = "Игроков в игре: " + Mathf.Max(1, lastSnapshotPlayers);
            }
            GUI.Label(new Rect(x, y, w - pad * 2f, lineH), counts, textStyle);
            y += lineH;
            string hint = isHost
                ? "WASD / стрелки — двигать зелёный куб хоста"
                : "WASD / стрелки или зажми экран — двигать свой куб";
            GUI.Label(new Rect(x, y, w - pad * 2f, lineH), hint, textStyle);
        }
    }
}
