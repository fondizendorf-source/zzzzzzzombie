using System;
using UnityEngine;

/// <summary>
/// Метка цели по G. Помеченный зомби получает приоритет у башен и баллист,
/// а баллиста наносит по нему повышенный урон. Работает без подсказок и
/// не блокирует бой.
/// </summary>
[DefaultExecutionOrder(-180)]
public class TargetMarkSystem : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        if (FindFirstObjectByType<TargetMarkSystem>() != null) return;

        GameObject holder = new GameObject("TargetMarkSystem");
        DontDestroyOnLoad(holder);
        holder.AddComponent<TargetMarkSystem>();
    }

    private static TargetMarkSystem instance;
    private static EnemyHealth marked;
    private static float markedUntil;

    private GameObject ringObject;
    private LineRenderer ring;
    private Material ringMaterial;

    public static EnemyHealth MarkedEnemy => IsMarked(marked) ? marked : null;
    public static float MarkedTimeRemaining => marked != null ? Mathf.Max(0f, markedUntil - Time.time) : 0f;
    public static bool HasMark => MarkedEnemy != null;

    public static event Action<EnemyHealth> MarkChanged;

    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    private void Awake()
    {
        instance = this;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (ringObject != null) Destroy(ringObject);
    }

    private void Update()
    {
        if (marked != null && (marked.IsDead || Time.time >= markedUntil))
        {
            ClearMark();
        }

        if (GameTime.IsPaused) return;

        if (Input.GetKeyDown(KeyCode.G) && CanUseHotkey())
        {
            TryMarkFromAim();
        }

        UpdateRing();
    }

    private static bool CanUseHotkey()
    {
        if (BuildRadialMenu.IsOpen) return false;
        if (BuildManager.Instance != null && BuildManager.Instance.IsPlacing) return false;
        if (PauseMenuUI.IsOpen) return false;
        if (UpgradeUI.IsOpen) return false;
        return true;
    }

    /// <summary>Помечает ближайшего к прицелу зомби в радиусе действия метки.</summary>
    public static bool TryMarkFromAim()
    {
        float range = Mathf.Max(1f, Config.markRange);
        Camera cam = Camera.main;
        Transform player = null;
        PlayerHealth playerHealth = FindFirstObjectByType<PlayerHealth>();
        if (playerHealth != null) player = playerHealth.transform;

        Vector3 origin = player != null ? player.position : (cam != null ? cam.transform.position : Vector3.zero);
        Vector3 aimPoint = origin + (cam != null ? cam.transform.forward : Vector3.forward) * range;

        EnemyHealth best = null;
        float bestScore = float.MaxValue;

        var enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth enemy = enemies[i];
            if (enemy == null || enemy.IsDead) continue;

            Vector3 pos = enemy.AimPoint;
            if (Vector3.Distance(origin, pos) > range) continue;

            float score;
            if (cam != null)
            {
                Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                Vector3 toEnemy = pos - ray.origin;
                float along = Vector3.Dot(toEnemy, ray.direction);
                if (along < 0f) continue;
                Vector3 closest = ray.origin + ray.direction * along;
                score = Vector3.Distance(closest, pos);
                // Небольшой бонус ближайшим к игроку.
                score += Vector3.Distance(origin, pos) * 0.01f;
            }
            else
            {
                score = Vector3.Distance(aimPoint, pos);
            }

            if (score < bestScore)
            {
                bestScore = score;
                best = enemy;
            }
        }

        if (best == null) return false;
        Mark(best);
        return true;
    }

    public static bool Mark(EnemyHealth enemy)
    {
        if (enemy == null || enemy.IsDead) return false;
        marked = enemy;
        markedUntil = Time.time + Mathf.Max(0.5f, Config.markDuration);
        MarkChanged?.Invoke(marked);
        EnsureRing();
        return true;
    }

    public static void ClearMark()
    {
        if (marked == null && markedUntil <= 0f) return;
        marked = null;
        markedUntil = 0f;
        MarkChanged?.Invoke(null);
    }

    public static bool IsMarked(EnemyHealth enemy)
    {
        return enemy != null && marked == enemy && !enemy.IsDead && Time.time < markedUntil;
    }

    public static bool IsAnyMarked => IsMarked(marked);

    private static void EnsureRing()
    {
        if (instance == null)
        {
            GameObject holder = new GameObject("TargetMarkSystem");
            instance = holder.AddComponent<TargetMarkSystem>();
        }

        instance.CreateRingIfNeeded();
    }

    private void CreateRingIfNeeded()
    {
        if (ringObject != null) return;

        ringObject = new GameObject("TargetMark_Ring");
        ring = ringObject.AddComponent<LineRenderer>();
        ring.useWorldSpace = true;
        ring.loop = true;
        ring.widthMultiplier = 0.12f;
        ring.positionCount = 36;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader != null)
        {
            ringMaterial = new Material(shader) { name = "TargetMark_Runtime", hideFlags = HideFlags.HideAndDontSave };
            ring.material = ringMaterial;
        }

        ringObject.SetActive(false);
    }

    private void UpdateRing()
    {
        if (ringObject == null) return;

        EnemyHealth current = MarkedEnemy;
        if (current == null)
        {
            if (ringObject.activeSelf) ringObject.SetActive(false);
            return;
        }

        if (!ringObject.activeSelf) ringObject.SetActive(true);

        float radius = Mathf.Max(0.6f, current.transform.localScale.x * 0.75f);
        float pulse = 1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.08f;
        Vector3 center = new Vector3(current.transform.position.x, current.transform.position.y + 0.08f, current.transform.position.z);

        Color color = new Color(1f, 0.32f, 0.16f, 0.95f);
        if (ringMaterial != null) ringMaterial.color = color;
        ring.startColor = color;
        ring.endColor = color;

        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = (i / (float)ring.positionCount) * Mathf.PI * 2f;
            ring.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius * pulse, 0f, Mathf.Sin(angle) * radius * pulse));
        }
    }

#if UNITY_EDITOR
    public static void ClearForTests()
    {
        ClearMark();
    }

    public static void MarkForTests(EnemyHealth enemy)
    {
        Mark(enemy);
    }
#endif
}
