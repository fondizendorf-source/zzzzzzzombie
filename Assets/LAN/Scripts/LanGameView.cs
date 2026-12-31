using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LanPrototype
{
    /// <summary>Визуальная часть LAN-арены: окружение, персонажи, анимации, всплывающий урон.</summary>
    public class LanGameView
    {
        public Camera WorldCamera { get; private set; }
        public Transform WorldRoot { get; private set; }
        public readonly Dictionary<int, PlayerView> Players = new Dictionary<int, PlayerView>();
        public readonly List<EnemyView> Enemies = new List<EnemyView>();
        public readonly List<FloatingText> Floaters = new List<FloatingText>();

        private readonly Dictionary<int, EnemyView> enemyMap = new Dictionary<int, EnemyView>();
        private readonly HashSet<int> presentPlayers = new HashSet<int>();
        private readonly HashSet<int> presentEnemies = new HashSet<int>();
        private readonly List<int> removeScratch = new List<int>();
        private Material cubeMat;
        private Material groundMat;
        private Material stoneMat;
        private Material woodMat;
        private Material foliageMat;
        private Material emberMat;
        private Material bladeMat;
        private Material darkMat;
        private Material dirtMat;
        private GameObject playerPrefab;
        private GameObject zombiePrefab;
        private RuntimeAnimatorController playerController;
        private RuntimeAnimatorController zombieController;
        private Light sunLight;

        public class PlayerView
        {
            public int Id;
            public GameObject Root;
            public Transform Visual;
            public Animator Animator;
            public Renderer[] Renderers;
            public Color BaseColor;
            public Vector3 TargetPos;
            public float TargetYaw;
            public int LastAttackSeq;
            public bool DeadVisual;
            public bool MovingHold;
            public float MoveHoldTimer;
            public float Flash;
            public float Hp;
            public float MaxHp;
            public int Score;
            public int Kills;
            public float Respawn;
            public Collider Collider;
        }

        public class EnemyView
        {
            public int Id;
            public int Type;
            public int State;
            public GameObject Root;
            public Transform Visual;
            public Animator Animator;
            public Renderer[] Renderers;
            public Color BaseColor;
            public Vector3 TargetPos;
            public float TargetYaw;
            public int LastAttackSeq;
            public bool DeathTriggered;
            public bool MovingHold;
            public float MoveHoldTimer;
            public float Flash;
            public float Hp;
            public float MaxHp;
            public float Scale;
            public Collider Collider;
        }

        public class FloatingText
        {
            public Vector3 World;
            public string Text;
            public Color Color;
            public float Age;
            public float Life;
        }

        public void Initialize()
        {
            GameObject root = new GameObject("LanWorld");
            WorldRoot = root.transform;

            cubeMat = LoadMat("Cube");
            groundMat = LoadMat("Ground");
            stoneMat = LoadMat("Stone");
            woodMat = LoadMat("Wood");
            foliageMat = LoadMat("Foliage");
            emberMat = LoadMat("Ember");
            bladeMat = LoadMat("Blade");
            darkMat = LoadMat("Dark");
            dirtMat = LoadMat("Dirt");
            playerPrefab = Resources.Load<GameObject>("LanPrefabs/LanPlayer");
            zombiePrefab = Resources.Load<GameObject>("LanPrefabs/LanZombie");
            playerController = Resources.Load<RuntimeAnimatorController>("LanAnim/PlayerCombat");
            zombieController = Resources.Load<RuntimeAnimatorController>("LanAnim/Zombie");
            Debug.Log("[LAN] view assets: player=" + (playerPrefab != null) + " zombie=" + (zombiePrefab != null) +
                      " playerAnim=" + (playerController != null) + " zombieAnim=" + (zombieController != null));

            BuildEnvironment();
        }

        private Material LoadMat(string name)
        {
            Material m = Resources.Load<Material>("LanMaterials/" + name);
            if (m == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                m = new Material(shader);
                m.name = name + "_Runtime";
            }
            return m;
        }

        private void BuildEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.38f, 0.42f, 0.50f, 1f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.08f, 0.11f, 0.16f, 1f);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 90f;

            // Земля и мощёная арена.
            // Запас по размеру: на широких экранах камера у края арены видит землю дальше 36 м от центра.
            Primitive("Ground", PrimitiveType.Cube, new Vector3(0f, -0.35f, 0f), new Vector3(200f, 0.6f, 200f), Quaternion.identity, groundMat);
            Primitive("ArenaFloor", PrimitiveType.Cube, new Vector3(0f, -0.04f, 0f), new Vector3(36.6f, 0.12f, 36.6f), Quaternion.identity, dirtMat);
            // Кубы вместо Cylinder: примитив Cylinder в WebGL-сборке пытается добавить вырезанный CapsuleCollider.
            Primitive("ArenaInlay", PrimitiveType.Cube, new Vector3(0f, 0.028f, 0f), new Vector3(6.8f, 0.02f, 6.8f), Quaternion.identity, stoneMat);
            Primitive("ArenaInlayCenter", PrimitiveType.Cube, new Vector3(0f, 0.036f, 0f), new Vector3(4.8f, 0.02f, 4.8f), Quaternion.Euler(0f, 45f, 0f), dirtMat);

            // Невысокая каменная стена по периметру (игровая граница чуть внутри неё).
            float wall = 18.45f;
            float wallLen = 37.9f;
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                float sign = (side % 2 == 0) ? 1f : -1f;
                Vector3 pos = alongX ? new Vector3(0f, 0.38f, sign * wall) : new Vector3(sign * wall, 0.38f, 0f);
                Vector3 scale = alongX ? new Vector3(wallLen, 0.76f, 0.55f) : new Vector3(0.55f, 0.76f, wallLen);
                Primitive("Wall", PrimitiveType.Cube, pos, scale, Quaternion.identity, stoneMat);
                Vector3 topPos = alongX ? new Vector3(0f, 0.82f, sign * wall) : new Vector3(sign * wall, 0.82f, 0f);
                Vector3 topScale = alongX ? new Vector3(wallLen + 0.15f, 0.14f, 0.75f) : new Vector3(0.75f, 0.14f, wallLen + 0.15f);
                Primitive("WallCap", PrimitiveType.Cube, topPos, topScale, Quaternion.identity, darkMat);
            }

            // Угловые башни-факелы.
            float[] signs = { -1f, 1f };
            for (int xi = 0; xi < 2; xi++)
            {
                for (int zi = 0; zi < 2; zi++)
                {
                    Vector3 c = new Vector3(signs[xi] * wall, 0f, signs[zi] * wall);
                    Primitive("CornerPillar", PrimitiveType.Cube, c + new Vector3(0f, 1.15f, 0f), new Vector3(1.15f, 2.3f, 1.15f), Quaternion.identity, stoneMat);
                    Primitive("CornerCap", PrimitiveType.Cube, c + new Vector3(0f, 2.38f, 0f), new Vector3(1.4f, 0.2f, 1.4f), Quaternion.identity, darkMat);
                    Primitive("Brazier", PrimitiveType.Cube, c + new Vector3(0f, 2.7f, 0f), new Vector3(0.62f, 0.36f, 0.62f), Quaternion.Euler(0f, 45f, 0f), darkMat);
                    GameObject flame = Primitive("Flame", PrimitiveType.Cube, c + new Vector3(0f, 3.15f, 0f), new Vector3(0.42f, 0.62f, 0.42f), Quaternion.Euler(45f, 45f, 45f), emberMat);
                    flame.transform.localScale = new Vector3(0.42f, 0.62f, 0.42f);
                    GameObject lightGo = new GameObject("TorchLight");
                    lightGo.transform.SetParent(WorldRoot, false);
                    lightGo.transform.position = c + new Vector3(0f, 3.2f, 0f);
                    Light l = lightGo.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = new Color(1f, 0.58f, 0.22f, 1f);
                    l.intensity = 9f;
                    l.range = 11f;
                    l.shadows = LightShadows.None;
                    if (lightGo.GetComponent<UniversalAdditionalLightData>() == null)
                        lightGo.AddComponent<UniversalAdditionalLightData>();
                }
            }

            // Деревья и камни за пределами арены.
            Vector3[] treeSpots =
            {
                new Vector3(-23f, 0f, -21f), new Vector3(-25f, 0f, -12f), new Vector3(-24f, 0f, 12f), new Vector3(-22f, 0f, 22f),
                new Vector3(23f, 0f, -22f), new Vector3(25f, 0f, -11f), new Vector3(24f, 0f, 13f), new Vector3(22f, 0f, 23f),
                new Vector3(-9f, 0f, -24f), new Vector3(9f, 0f, -25f), new Vector3(-10f, 0f, 25f), new Vector3(10f, 0f, 24f)
            };
            for (int i = 0; i < treeSpots.Length; i++)
            {
                float s = 0.85f + (i % 3) * 0.12f;
                BuildTree(treeSpots[i], s, i * 37f);
            }
            Vector3[] rockSpots =
            {
                new Vector3(-20.5f, 0f, 19.5f), new Vector3(20.2f, 0f, -20.4f), new Vector3(-20.8f, 0f, -5f),
                new Vector3(20.6f, 0f, 7f), new Vector3(5f, 0f, 21f), new Vector3(-6f, 0f, -21f)
            };
            for (int i = 0; i < rockSpots.Length; i++)
            {
                float s = 1.1f + (i % 2) * 0.5f;
                Primitive("Rock", PrimitiveType.Cube, rockSpots[i] + new Vector3(0f, s * 0.35f, 0f),
                    new Vector3(s * 1.3f, s * 0.8f, s), Quaternion.Euler(i * 13f, i * 29f, i * 7f), stoneMat);
            }

            // Пара ящиков у стены для атмосферы.
            Vector3[] crateSpots =
            {
                new Vector3(-16.4f, 0f, -16.5f), new Vector3(16.6f, 0f, -16.2f),
                new Vector3(-16.5f, 0f, 16.4f), new Vector3(16.3f, 0f, 16.6f)
            };
            for (int i = 0; i < crateSpots.Length; i++)
            {
                BuildCrate(crateSpots[i], 0.95f, i * 22f);
                BuildCrate(crateSpots[i] + new Vector3(1.15f, 0f, 0.25f), 0.7f, i * 17f + 15f);
            }

            // Свет и камера.
            GameObject sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(WorldRoot, false);
            sunGo.transform.rotation = Quaternion.Euler(52f, -32f, 0f);
            sunLight = sunGo.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.color = new Color(1f, 0.94f, 0.82f, 1f);
            sunLight.intensity = 1.35f;
            sunLight.shadows = LightShadows.Soft;
            if (sunGo.GetComponent<UniversalAdditionalLightData>() == null)
                sunGo.AddComponent<UniversalAdditionalLightData>();

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            WorldCamera = camGo.AddComponent<Camera>();
            WorldCamera.clearFlags = CameraClearFlags.SolidColor;
            WorldCamera.backgroundColor = new Color(0.055f, 0.075f, 0.11f, 1f);
            WorldCamera.fieldOfView = 52f;
            WorldCamera.nearClipPlane = 0.1f;
            WorldCamera.farClipPlane = 160f;
            camGo.transform.position = new Vector3(0f, 13.5f, -15.5f);
            camGo.transform.rotation = Quaternion.Euler(43f, 0f, 0f);
            camGo.AddComponent<AudioListener>();
            UniversalAdditionalCameraData camData = camGo.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null) camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = false;
        }

        private void BuildTree(Vector3 basePos, float scale, float yaw)
        {
            Transform parent = new GameObject("Tree").transform;
            parent.SetParent(WorldRoot, false);
            parent.position = basePos;
            Primitive("Trunk", PrimitiveType.Cube, basePos + new Vector3(0f, 1.55f * scale, 0f),
                new Vector3(0.42f * scale, 3.1f * scale, 0.42f * scale), Quaternion.Euler(0f, yaw + 45f, 0f), woodMat, parent);
            Primitive("Crown1", PrimitiveType.Cube, basePos + new Vector3(0f, 3.5f * scale, 0f),
                new Vector3(3.4f, 1.7f, 3.4f) * scale, Quaternion.Euler(0f, yaw + 45f, 0f), foliageMat, parent);
            Primitive("Crown2", PrimitiveType.Cube, basePos + new Vector3(0f, 4.7f * scale, 0f),
                new Vector3(2.6f, 1.5f, 2.6f) * scale, Quaternion.Euler(0f, yaw + 20f, 0f), foliageMat, parent);
            Primitive("Crown3", PrimitiveType.Cube, basePos + new Vector3(0f, 5.75f * scale, 0f),
                new Vector3(1.7f, 1.2f, 1.7f) * scale, Quaternion.Euler(0f, yaw + 55f, 0f), foliageMat, parent);
        }

        private void BuildCrate(Vector3 basePos, float size, float yaw)
        {
            Transform parent = new GameObject("Crate").transform;
            parent.SetParent(WorldRoot, false);
            parent.position = basePos;
            parent.rotation = Quaternion.Euler(0f, yaw, 0f);
            Primitive("Box", PrimitiveType.Cube, basePos + new Vector3(0f, size * 0.5f, 0f),
                new Vector3(size, size, size), Quaternion.Euler(0f, yaw, 0f), woodMat, parent);
            Primitive("Band", PrimitiveType.Cube, basePos + new Vector3(0f, size * 0.5f, 0f),
                new Vector3(size * 1.04f, size * 0.14f, size * 1.04f), Quaternion.Euler(0f, yaw, 0f), darkMat, parent);
        }

        private GameObject Primitive(string name, PrimitiveType type, Vector3 position, Vector3 scale, Quaternion rotation,
            Material material, Transform parent = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) DestroyNow(col);
            go.transform.SetParent(parent != null ? parent : WorldRoot, false);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && material != null)
            {
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            return go;
        }

        private static void DestroyNow(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        public void UpdateView(GameSnapshot snapshot, int localId, float dt, bool localHasPrediction,
            Vector3 localPredictedPos, float localPredictedYaw, bool localMoving)
        {
            if (snapshot == null) return;
            presentPlayers.Clear();
            for (int i = 0; i < snapshot.Players.Count; i++)
            {
                PlayerState s = snapshot.Players[i];
                presentPlayers.Add(s.Id);
                PlayerView pv;
                if (!Players.TryGetValue(s.Id, out pv))
                {
                    pv = CreatePlayerVisual(s);
                    Players[s.Id] = pv;
                }
                UpdatePlayerVisual(pv, s, s.Id == localId && localHasPrediction, localPredictedPos,
                    localPredictedYaw, localMoving, dt);
            }
            removeScratch.Clear();
            foreach (KeyValuePair<int, PlayerView> kv in Players)
            {
                if (!presentPlayers.Contains(kv.Key)) removeScratch.Add(kv.Key);
            }
            for (int i = 0; i < removeScratch.Count; i++)
            {
                PlayerView pv = Players[removeScratch[i]];
                if (pv.Root != null) DestroyNow(pv.Root);
                Players.Remove(removeScratch[i]);
            }

            presentEnemies.Clear();
            for (int i = 0; i < snapshot.Enemies.Count; i++)
            {
                EnemyState s = snapshot.Enemies[i];
                presentEnemies.Add(s.Id);
                EnemyView ev;
                if (!enemyMap.TryGetValue(s.Id, out ev))
                {
                    ev = CreateEnemyVisual(s);
                    enemyMap[s.Id] = ev;
                    Enemies.Add(ev);
                }
                UpdateEnemyVisual(ev, s, dt);
            }
            removeScratch.Clear();
            foreach (KeyValuePair<int, EnemyView> kv in enemyMap)
            {
                if (!presentEnemies.Contains(kv.Key)) removeScratch.Add(kv.Key);
            }
            for (int i = 0; i < removeScratch.Count; i++)
            {
                EnemyView ev = enemyMap[removeScratch[i]];
                if (ev.Root != null) DestroyNow(ev.Root);
                enemyMap.Remove(removeScratch[i]);
                Enemies.Remove(ev);
            }

            for (int i = Floaters.Count - 1; i >= 0; i--)
            {
                FloatingText f = Floaters[i];
                f.Age += dt;
                if (f.Age >= f.Life) Floaters.RemoveAt(i);
            }
        }

        public void ClearActors()
        {
            foreach (KeyValuePair<int, PlayerView> kv in Players)
                if (kv.Value.Root != null) DestroyNow(kv.Value.Root);
            Players.Clear();
            for (int i = 0; i < Enemies.Count; i++)
                if (Enemies[i].Root != null) DestroyNow(Enemies[i].Root);
            Enemies.Clear();
            enemyMap.Clear();
        }

        private static Color ColorForId(int id)
        {
            if (id == 0) return new Color(0.20f, 0.90f, 0.38f, 1f);
            if (id < 0) return new Color(1f, 0.65f, 0.15f, 1f);
            float h = Mathf.Repeat(0.54f + id * 0.13f, 1f);
            return Color.HSVToRGB(h, 0.70f, 0.98f);
        }

        private PlayerView CreatePlayerVisual(PlayerState s)
        {
            PlayerView pv = new PlayerView();
            pv.Id = s.Id;
            pv.BaseColor = ColorForId(s.Id);
            GameObject root = new GameObject("Player_" + s.Id);
            root.transform.SetParent(WorldRoot, false);
            root.transform.position = new Vector3(s.X, 0f, s.Z);
            root.transform.rotation = Quaternion.Euler(0f, s.Yaw, 0f);
            pv.Root = root;

            GameObject visual;
            if (playerPrefab != null)
            {
                visual = Object.Instantiate(playerPrefab, root.transform);
                visual.name = "KnightVisual";
                visual.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;
            }
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.name = "FallbackPlayer";
                Collider c = visual.GetComponent<Collider>();
                if (c != null) DestroyNow(c);
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            }
            pv.Visual = visual.transform;
            pv.Collider = visual.GetComponentInChildren<Collider>();
            if (pv.Collider != null) DestroyNow(pv.Collider);
            pv.Animator = visual.GetComponentInChildren<Animator>();
            if (pv.Animator != null)
            {
                if (playerController != null) pv.Animator.runtimeAnimatorController = playerController;
                pv.Animator.applyRootMotion = false;
                pv.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            pv.Renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < pv.Renderers.Length; i++)
            {
                Renderer r = pv.Renderers[i];
                if (r.sharedMaterial == null || r.sharedMaterial.shader == null ||
                    r.sharedMaterial.shader.name.Contains("InternalError"))
                {
                    r.sharedMaterial = cubeMat;
                }
                r.shadowCastingMode = ShadowCastingMode.On;
            }
            ApplyTint(pv.Renderers, pv.BaseColor, 0f);
            AttachSword(pv);
            pv.TargetPos = new Vector3(s.X, 0f, s.Z);
            pv.TargetYaw = s.Yaw;
            pv.LastAttackSeq = s.AttackSeq;
            pv.DeadVisual = s.Dead;
            if (s.Dead && pv.Animator != null) Trigger(pv.Animator, "Death");
            return pv;
        }

        private void AttachSword(PlayerView pv)
        {
            if (pv.Animator == null || !pv.Animator.isHuman) return;
            Transform hand = pv.Animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null) return;
            GameObject swordRoot = new GameObject("Sword");
            swordRoot.transform.SetParent(hand, false);
            // Ориентация под кисть Humanoid-рига: клинок продолжают пальцы/предплечье.
            swordRoot.transform.localPosition = new Vector3(0f, 0.07f, 0f);
            swordRoot.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            swordRoot.transform.localScale = Vector3.one;
            Transform t = swordRoot.transform;

            PrimitiveChild("Grip", PrimitiveType.Cube, t, new Vector3(0f, 0f, 0f), new Vector3(0.045f, 0.2f, 0.045f), woodMat);
            PrimitiveChild("Pommel", PrimitiveType.Cube, t, new Vector3(0f, -0.11f, 0f), new Vector3(0.075f, 0.07f, 0.075f), bladeMat);
            PrimitiveChild("Guard", PrimitiveType.Cube, t, new Vector3(0f, 0.11f, 0f), new Vector3(0.3f, 0.055f, 0.065f), bladeMat);
            PrimitiveChild("Blade", PrimitiveType.Cube, t, new Vector3(0f, 0.55f, 0f), new Vector3(0.075f, 0.82f, 0.025f), bladeMat);
            PrimitiveChild("Tip", PrimitiveType.Cube, t, new Vector3(0f, 0.99f, 0f), new Vector3(0.045f, 0.12f, 0.022f), bladeMat);
        }

        private GameObject PrimitiveChild(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) DestroyNow(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        private void UpdatePlayerVisual(PlayerView pv, PlayerState s, bool isLocalPredicted,
            Vector3 predictedPos, float predictedYaw, bool localMoving, float dt)
        {
            bool becameDead = s.Dead && !pv.DeadVisual;
            bool becameAlive = !s.Dead && pv.DeadVisual;
            if (becameDead && pv.Animator != null) Trigger(pv.Animator, "Death");
            if (becameAlive && pv.Animator != null)
            {
                pv.Animator.Rebind();
                pv.Animator.Update(0f);
            }
            if (becameAlive)
            {
                pv.Root.transform.position = new Vector3(s.X, 0f, s.Z);
                pv.Root.transform.rotation = Quaternion.Euler(0f, s.Yaw, 0f);
            }
            pv.DeadVisual = s.Dead;

            if (isLocalPredicted && !s.Dead)
            {
                pv.Root.transform.position = new Vector3(predictedPos.x, 0f, predictedPos.z);
                pv.Root.transform.rotation = Quaternion.Euler(0f, predictedYaw, 0f);
                pv.TargetPos = new Vector3(s.X, 0f, s.Z);
                pv.TargetYaw = predictedYaw;
                pv.MoveHoldTimer = localMoving ? 0.12f : 0f;
            }
            else
            {
                Vector3 target = new Vector3(s.X, 0f, s.Z);
                if (!pv.DeadVisual)
                {
                    Vector3 delta = target - pv.TargetPos;
                    if (delta.sqrMagnitude > 0.0004f)
                    {
                        pv.MoveHoldTimer = 0.14f;
                        pv.TargetPos = target;
                        pv.TargetYaw = s.Yaw;
                    }
                    float k = 1f - Mathf.Exp(-18f * dt);
                    pv.Root.transform.position = Vector3.Lerp(pv.Root.transform.position, target, k);
                    float yaw = Mathf.LerpAngle(pv.Root.transform.eulerAngles.y, pv.TargetYaw, 1f - Mathf.Exp(-16f * dt));
                    pv.Root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                }
                else
                {
                    pv.Root.transform.position = target;
                }
            }

            if (pv.MoveHoldTimer > 0f) pv.MoveHoldTimer -= dt;
            pv.MovingHold = pv.MoveHoldTimer > 0f;

            if (pv.Animator != null && pv.Animator.runtimeAnimatorController != null && !pv.DeadVisual)
            {
                pv.Animator.SetFloat("Speed", pv.MovingHold ? 1f : 0f);
                pv.Animator.SetBool("IsRunning", true);
            }

            if (!s.Dead && s.AttackSeq > pv.LastAttackSeq && pv.Animator != null)
            {
                Trigger(pv.Animator, "Attack");
            }
            pv.LastAttackSeq = s.AttackSeq;
            pv.Hp = s.Hp;
            pv.MaxHp = s.MaxHp;
            pv.Score = s.Score;
            pv.Kills = s.Kills;
            pv.Respawn = s.Respawn;

            if (pv.Flash > 0f)
            {
                pv.Flash -= dt;
                float f = Mathf.Clamp01(pv.Flash / 0.14f);
                ApplyTint(pv.Renderers, pv.BaseColor, f);
            }
        }

        private EnemyView CreateEnemyVisual(EnemyState s)
        {
            EnemyView ev = new EnemyView();
            ev.Id = s.Id;
            ev.Type = s.Type;
            ev.Scale = TypeScale(s.Type);
            ev.BaseColor = TypeColor(s.Type);
            GameObject root = new GameObject("Enemy_" + s.Id + "_" + LanGameRules.EnemyName(s.Type));
            root.transform.SetParent(WorldRoot, false);
            root.transform.position = new Vector3(s.X, 0f, s.Z);
            root.transform.rotation = Quaternion.Euler(0f, s.Yaw, 0f);
            root.transform.localScale = Vector3.one * ev.Scale;
            ev.Root = root;

            GameObject visual;
            if (zombiePrefab != null)
            {
                visual = Object.Instantiate(zombiePrefab, root.transform);
                visual.name = "ZombieVisual";
                visual.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;
            }
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.name = "FallbackZombie";
                Collider c = visual.GetComponent<Collider>();
                if (c != null) DestroyNow(c);
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            }
            ev.Visual = visual.transform;
            ev.Collider = visual.GetComponentInChildren<Collider>();
            if (ev.Collider != null) DestroyNow(ev.Collider);
            ev.Animator = visual.GetComponentInChildren<Animator>();
            if (ev.Animator != null)
            {
                if (zombieController != null) ev.Animator.runtimeAnimatorController = zombieController;
                ev.Animator.applyRootMotion = false;
                ev.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            ev.Renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < ev.Renderers.Length; i++)
            {
                Renderer r = ev.Renderers[i];
                if (r.sharedMaterial == null || r.sharedMaterial.shader == null ||
                    r.sharedMaterial.shader.name.Contains("InternalError"))
                {
                    r.sharedMaterial = cubeMat;
                }
                r.shadowCastingMode = ShadowCastingMode.On;
            }
            ApplyTint(ev.Renderers, ev.BaseColor, 0f);
            ev.TargetPos = new Vector3(s.X, 0f, s.Z);
            ev.TargetYaw = s.Yaw;
            ev.LastAttackSeq = s.AttackSeq;
            ev.State = s.State;
            ev.DeathTriggered = s.State == 2;
            if (s.State == 2 && ev.Animator != null) Trigger(ev.Animator, "Death");
            return ev;
        }

        private static float TypeScale(int type)
        {
            switch (type)
            {
                case 1: return 0.88f;
                case 2: return 1.35f;
                case 3: return 1.85f;
                default: return 1.0f;
            }
        }

        private static Color TypeColor(int type)
        {
            switch (type)
            {
                case 1: return new Color(1.0f, 0.72f, 0.38f, 1f);
                case 2: return new Color(1.0f, 0.48f, 0.42f, 1f);
                case 3: return new Color(0.78f, 0.42f, 1.0f, 1f);
                default: return new Color(0.82f, 1.0f, 0.80f, 1f);
            }
        }

        private void UpdateEnemyVisual(EnemyView ev, EnemyState s, float dt)
        {
            Vector3 target = new Vector3(s.X, 0f, s.Z);
            ev.TargetPos = target;
            ev.TargetYaw = s.Yaw;
            Vector3 delta = target - ev.Root.transform.position;
            if (delta.sqrMagnitude > 0.0006f) ev.MoveHoldTimer = 0.16f;
            if (ev.MoveHoldTimer > 0f) ev.MoveHoldTimer -= dt;
            ev.MovingHold = ev.MoveHoldTimer > 0f && s.State == 0;

            float k = 1f - Mathf.Exp(-18f * dt);
            ev.Root.transform.position = Vector3.Lerp(ev.Root.transform.position, target, k);
            float yaw = Mathf.LerpAngle(ev.Root.transform.eulerAngles.y, s.Yaw, 1f - Mathf.Exp(-14f * dt));
            ev.Root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            if (!ev.DeathTriggered && s.State == 2)
            {
                ev.DeathTriggered = true;
                if (ev.Animator != null) Trigger(ev.Animator, "Death");
            }
            if (s.State == 1 && s.AttackSeq > ev.LastAttackSeq)
            {
                if (ev.Animator != null) Trigger(ev.Animator, "Attack");
            }
            if (ev.Animator != null && ev.Animator.runtimeAnimatorController != null && s.State != 2)
            {
                float speed = 0f;
                if (s.State == 0 && ev.MovingHold) speed = (s.Type == 1 || s.Type == 3) ? 0.85f : 0.5f;
                ev.Animator.SetFloat("Speed", speed);
            }
            ev.LastAttackSeq = s.AttackSeq;
            ev.State = s.State;
            ev.Hp = s.Hp;
            ev.MaxHp = s.MaxHp;

            if (ev.Flash > 0f)
            {
                ev.Flash -= dt;
                float f = Mathf.Clamp01(ev.Flash / 0.14f);
                ApplyTint(ev.Renderers, ev.BaseColor, f);
            }
        }

        private static void Trigger(Animator animator, string trigger)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            animator.SetTrigger(trigger);
        }

        private static void ApplyTint(Renderer[] renderers, Color baseColor, float flash)
        {
            Color c = flash > 0f ? Color.Lerp(baseColor, Color.white, flash * 0.85f) : baseColor;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                Material m = r.sharedMaterial;
                if (m != null && m.name.StartsWith("Eyes")) continue;
                r.GetPropertyBlock(block);
                if (m != null && m.HasProperty("_BaseColor")) block.SetColor("_BaseColor", c);
                else if (m != null && m.HasProperty("_Color")) block.SetColor("_Color", c);
                r.SetPropertyBlock(block);
            }
        }

        public void FlashEnemy(int enemyId)
        {
            EnemyView ev;
            if (enemyMap.TryGetValue(enemyId, out ev))
            {
                ev.Flash = 0.14f;
                ApplyTint(ev.Renderers, ev.BaseColor, 0.8f);
            }
        }

        public void FlashPlayer(int playerId)
        {
            PlayerView pv;
            if (Players.TryGetValue(playerId, out pv))
            {
                pv.Flash = 0.14f;
                ApplyTint(pv.Renderers, pv.BaseColor, 0.8f);
            }
        }

        public void AddFloater(float x, float z, float height, string text, Color color)
        {
            FloatingText f = new FloatingText();
            f.World = new Vector3(x, height, z);
            f.Text = text;
            f.Color = color;
            f.Life = 0.9f;
            Floaters.Add(f);
            if (Floaters.Count > 40) Floaters.RemoveAt(0);
        }

        public void UpdateCamera(Vector3 focus, float dt)
        {
            if (WorldCamera == null) return;
            Transform t = WorldCamera.transform;
            Vector3 desired = new Vector3(focus.x, 0f, focus.z) + new Vector3(0f, 13.5f, -12.5f);
            float k = 1f - Mathf.Exp(-7f * dt);
            Vector3 p = Vector3.Lerp(t.position, desired, k);
            t.position = p;
            t.rotation = Quaternion.Euler(43f, 0f, 0f);
        }
    }
}
