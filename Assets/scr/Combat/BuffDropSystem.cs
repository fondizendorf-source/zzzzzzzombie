using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Редкие баффы с зомби. Обычный зомби даёт маленький шанс, босс — большой.
/// Не чаще одного баффа за волну и не чаще, чем раз в несколько волн;
/// если бафф не выпадал долго, срабатывает гарантированный дроп.
/// </summary>
public class BuffDropSystem : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachToPlayer();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        AttachToPlayer();
    }

    private static void AttachToPlayer()
    {
        if (FindFirstObjectByType<BuffDropSystem>() != null) return;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;

        player.AddComponent<BuffDropSystem>();
    }

    [Header("Шансы")]
    [Tooltip("Шанс баффа с обычного зомби")]
    [Range(0f, 1f)] public float dropChance = 0.02f;
    [Tooltip("Шанс баффа с мини-босса")]
    [Range(0f, 1f)] public float bossDropChance = 0.5f;

    [Header("Правила")]
    [Tooltip("С какой волны могут выпадать баффы")]
    public int minWave = 2;
    [Tooltip("Минимум волн между двумя баффами")]
    public int minWavesBetweenDrops = 2;
    [Tooltip("После стольких волн без баффа следующий дроп гарантирован")]
    public int pityWaves = 6;
    [Tooltip("Сколько баффов может лежать на земле одновременно")]
    public int maxPickups = 1;

    private int lastDropWave;
    private int lastSeenWave = -1;
    private bool droppedThisWave;

    public int LastDropWave => lastDropWave;

    private void Start()
    {
        EnemyHealth.AnyZombieKilled -= OnZombieKilled;
        EnemyHealth.AnyZombieKilled += OnZombieKilled;
    }

    private void OnDestroy()
    {
        EnemyHealth.AnyZombieKilled -= OnZombieKilled;
    }

    private void Update()
    {
        int wave = WaveManager.Instance != null ? WaveManager.Instance.CurrentWave : 0;
        if (wave != lastSeenWave)
        {
            lastSeenWave = wave;
            droppedThisWave = false;
        }
    }

    private void OnZombieKilled(EnemyHealth zombie)
    {
        if (zombie == null) return;

        int wave = WaveManager.Instance != null ? WaveManager.Instance.CurrentWave : 1;
        if (wave < Mathf.Max(1, minWave)) return;
        if (droppedThisWave) return;
        if (wave - lastDropWave < Mathf.Max(1, minWavesBetweenDrops)) return;
        if (CountPickups() >= Mathf.Max(1, maxPickups)) return;

        bool pity = wave - lastDropWave >= Mathf.Max(1, pityWaves);
        float chance = zombie.IsBoss ? bossDropChance : dropChance;

        if (!pity && Random.value > chance) return;

        lastDropWave = wave;
        droppedThisWave = true;

        BuffType type = PlayerBuffs.RandomType();
        BuffPickup.Spawn(zombie.transform.position + Vector3.up * 0.8f, type);

        Debug.Log($"[BuffDrop] Волна {wave}: выпал бафф «{PlayerBuffs.GetDisplayName(type)}»" +
                  (pity ? " (гарантированный)" : string.Empty));
    }

    /// <summary>Принудительный дроп — для тестов и отладки.</summary>
    public BuffPickup DropFrom(EnemyHealth zombie, BuffType type)
    {
        if (zombie == null) return null;

        lastDropWave = WaveManager.Instance != null ? WaveManager.Instance.CurrentWave : 1;
        droppedThisWave = true;
        return BuffPickup.Spawn(zombie.transform.position + Vector3.up * 0.8f, type);
    }

    private static int CountPickups()
    {
        BuffPickup[] pickups = FindObjectsByType<BuffPickup>(FindObjectsSortMode.None);
        return pickups != null ? pickups.Length : 0;
    }
}
