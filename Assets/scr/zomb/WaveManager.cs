using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using YandexGames;

/// <summary>
/// Система волн: зомби набегают волнами, между волнами передышка.
/// Каждая 5-я волна приводит мини-босса. Игра бесконечная: сложность растёт,
/// после каждой волны выдаётся награда, после каждой 10-й можно сменить оружие.
/// </summary>
public class WaveManager : MonoBehaviour
{
    public static WaveManager Instance { get; private set; }

    public enum Phase { Intermission, Spawning, Fighting, Stopped }

    /// <summary>Волна отбита. Аргумент — номер завершённой волны.</summary>
    public event Action<int> WaveCompleted;

    [Header("Префабы")]
    [SerializeField] private GameObject zombiePrefab;
    [SerializeField] private GameObject bossPrefab;

    [Header("Архетипы зомби")]
    [Tooltip("Включает разных зомби: бегунов, щитоносцев, бронников, плювунов и бомберов")]
    [SerializeField] private bool useArchetypes = true;
    [Tooltip("Настройки архетипов. Пустой массив заполняется значениями по умолчанию")]
    [SerializeField] private ZombieArchetypeConfig[] archetypes = new ZombieArchetypeConfig[0];

    [Header("Тайминги")]
    [Tooltip("Задержка перед самой первой волной")]
    [SerializeField] private float firstWaveDelay = 12f;
    [Tooltip("Пауза между волнами")]
    [SerializeField] private float timeBetweenWaves = 20f;
    [Tooltip("Интервал между появлением зомби внутри волны")]
    [SerializeField] private float spawnInterval = 0.7f;

    [Header("Количество зомби")]
    [SerializeField] private int baseZombieCount = 4;
    [SerializeField] private int zombiesPerWave = 2;
    [SerializeField] private int maxZombiesPerWave = 40;
    [Tooltip("Сколько зомби может быть живо одновременно")]
    [SerializeField] private int maxAlive = 25;

    [Header("Точки появления")]
    [SerializeField] private float spawnRadiusMin = 17f;
    [SerializeField] private float spawnRadiusMax = 26f;

    [Header("Сложность")]
    [Tooltip("Прибавка HP зомби за каждую волну (0.18 = +18%)")]
    [SerializeField] private float healthPerWave = 0.18f;
    [Tooltip("Прибавка урона зомби за каждую волну")]
    [SerializeField] private float damagePerWave = 0.12f;
    [Tooltip("Прибавка скорости зомби за каждую волну (0.004 = +0.4%)")]
    [SerializeField] private float speedPerWave = 0.004f;
    [Tooltip("Предел прибавки скорости, чтобы зомби не обгоняли игрока")]
    [SerializeField] private float maxSpeedMultiplier = 1.35f;

    [Header("Награда и рекорд")]
    [Tooltip("Дополнительные секунды передышки после каждой 10-й волны")]
    [SerializeField] private float weaponSwapBonusTime = 12f;

    public int BestWave { get; private set; }
    public bool NewRecord { get; private set; }

    /// <summary>После каждой 10-й волны в перерыве можно сменить оружие.</summary>
    public bool IsWeaponSwapWindow =>
        phase == Phase.Intermission && CurrentWave > 0 && CurrentWave % 10 == 0;

    [Header("Мини-босс")]
    [Tooltip("Каждая N-я волна — с мини-боссом")]
    [SerializeField] private int bossEveryNWaves = 5;
    [SerializeField] private float bossHealthMultiplier = 5f;
    [SerializeField] private float bossDamageMultiplier = 2.2f;
    [SerializeField] private float bossScale = 1.7f;

    [Header("HUD")]
    [SerializeField] private bool showHud = true;

    public int CurrentWave { get; private set; }
    public int AliveCount => alive.Count;
    public int RemainingToSpawn => toSpawn;
    public float Countdown => countdown;
    public Phase CurrentPhase => phase;
    public bool IsBossWave { get; private set; }
    public int NextBossWave => Mathf.Max(1, ((CurrentWave / Mathf.Max(1, bossEveryNWaves)) + 1) * Mathf.Max(1, bossEveryNWaves));

    private Phase phase = Phase.Intermission;
    private float countdown;
    private float spawnTimer;
    private float currentSpawnInterval = 0.62f;
    private int toSpawn;

    private readonly List<EnemyHealth> alive = new List<EnemyHealth>();

    private static GameBalanceConfig Balance => GameBalanceConfig.Load();

    public float CurrentSpawnInterval => currentSpawnInterval;

    public int CalculateWaveCount(int wave)
    {
        GameBalanceConfig c = Balance;
        return Mathf.Min(c.waveMaxCount, c.waveBaseCount + Mathf.Max(0, wave - 1) * c.waveZombiesPerWave);
    }

    public float CalculateSpawnInterval(int wave)
    {
        GameBalanceConfig c = Balance;
        float interval = c.waveSpawnInterval - c.waveSpawnIntervalDecayPerWave * Mathf.Max(0, wave - 1);
        return Mathf.Max(c.waveMinSpawnInterval, interval);
    }

    public float CalculateHealthMultiplier(int wave)
    {
        return 1f + Balance.waveHealthPerWave * Mathf.Max(0, wave - 1);
    }

    public float CalculateDamageMultiplier(int wave)
    {
        return 1f + Balance.waveDamagePerWave * Mathf.Max(0, wave - 1);
    }

    public float CalculateSpeedMultiplier(int wave)
    {
        GameBalanceConfig c = Balance;
        return Mathf.Min(c.waveMaxSpeedMultiplier, 1f + c.waveSpeedPerWave * Mathf.Max(0, wave - 1));
    }

    // HUD
    private Font uiFont;
    private Text titleText;
    private Text infoText;
    private Image titleBackground;

    private static readonly Color NormalColor = new Color(0.06f, 0.07f, 0.09f, 0.72f);
    private static readonly Color BossColor = new Color(0.42f, 0.05f, 0.05f, 0.82f);

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);

        if (archetypes == null || archetypes.Length == 0)
        {
            archetypes = ZombieArchetypeInfo.CreateDefaultConfigs();
        }

        bossEveryNWaves = Mathf.Max(1, Balance.waveBossEvery);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        CurrentWave = 0;
        countdown = Balance.waveFirstDelay;
        currentSpawnInterval = Balance.waveSpawnInterval;
        phase = Phase.Intermission;
        NewRecord = false;

        BestWave = PlayerPrefs.GetInt(UpgradeSystem.BestWaveKey, 0);

        if (showHud) BuildHud();
        RefreshHud();
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (holdForTests) return;
#endif
        switch (phase)
        {
            case Phase.Intermission:
                countdown -= Time.deltaTime;
                if (countdown <= 0f) StartWave();
                break;

            case Phase.Spawning:
                spawnTimer -= Time.deltaTime;
                if (spawnTimer <= 0f)
                {
                    spawnTimer = currentSpawnInterval;
                    if (toSpawn > 0) SpawnOne();
                }

                if (toSpawn <= 0)
                {
                    phase = Phase.Fighting;
                }
                break;

            case Phase.Fighting:
                PruneDead();
                if (alive.Count == 0 && toSpawn == 0)
                {
                    FinishWave();
                }
                break;
        }

        RefreshHud();
    }

    // ==========================================================
    // Волны
    // ==========================================================

    private void StartWave()
    {
        CurrentWave++;
        bossEveryNWaves = Mathf.Max(1, Balance.waveBossEvery);
        IsBossWave = CurrentWave % Mathf.Max(1, bossEveryNWaves) == 0;

        toSpawn = CalculateWaveCount(CurrentWave);
        currentSpawnInterval = CalculateSpawnInterval(CurrentWave);
        phase = Phase.Spawning;
        spawnTimer = 0.5f;
        countdown = 0f;

        Debug.Log($"[Волны] Волна {CurrentWave} началась. Зомби: {toSpawn}" + (IsBossWave ? " + МИНИ-БОСС" : ""));

        GameAudio.PlayWaveStart();
        if (IsBossWave) SpawnBoss();
    }

    private void FinishWave()
    {
        phase = Phase.Intermission;

        bool milestone = CurrentWave > 0 && CurrentWave % 10 == 0;
        countdown = Balance.waveBetweenDelay + (milestone ? Mathf.Max(0f, weaponSwapBonusTime) : 0f);

        if (CurrentWave > BestWave)
        {
            BestWave = CurrentWave;
            NewRecord = true;
            PlayerPrefs.SetInt(UpgradeSystem.BestWaveKey, BestWave);
            PlayerPrefs.Save();
        }

        Debug.Log($"[Волны] Волна {CurrentWave} отбита. Рекорд: {BestWave}. Следующая через {countdown:0} сек." +
                  (milestone ? " Доступна смена оружия (Z/X/C/V/F)." : ""));

        WaveCompleted?.Invoke(CurrentWave);

        // Analytics, cloud/backend save and the Yandex leaderboard.
        YandexGamesManager.NotifyWaveCompleted(CurrentWave, NewRecord);
    }

    private void SpawnOne()
    {
        if (zombiePrefab == null)
        {
            Debug.LogError("[Волны] Не назначен префаб зомби!");
            toSpawn = 0;
            return;
        }

        if (alive.Count >= Balance.waveMaxAlive)
        {
            // Ждём, пока освободится место
            return;
        }

        if (!TryFindSpawnPosition(out Vector3 position)) return;

        GameObject instance = Instantiate(zombiePrefab, position, Quaternion.identity);

        EnemyHealth health = instance.GetComponent<EnemyHealth>();
        if (health != null)
        {
            ZombieArchetypeConfig config = PickArchetype();

            float hp = 100f * CalculateHealthMultiplier(CurrentWave);
            float dmg = 5f * CalculateDamageMultiplier(CurrentWave);
            float speed = CalculateSpeedMultiplier(CurrentWave);
            float scale = 1f;

            if (config != null)
            {
                hp *= config.healthMultiplier;
                dmg *= config.damageMultiplier;
                speed *= config.speedMultiplier;
                scale = Mathf.Max(0.5f, config.scaleMultiplier);
            }

            health.Configure(hp, dmg, scale, false, speed);
            ApplyArchetype(instance, config);
            alive.Add(health);
        }

        toSpawn--;
    }

    /// <summary>Применяет внешний вид и специальные компоненты архетипа.</summary>
    private void ApplyArchetype(GameObject instance, ZombieArchetypeConfig config)
    {
        if (instance == null || config == null) return;

        ZombieVariant variant = instance.GetComponent<ZombieVariant>();
        if (variant == null) variant = instance.AddComponent<ZombieVariant>();

        variant.Apply(config);
    }

    /// <summary>Взвешенный выбор архетипа, доступного на текущей волне.</summary>
    private ZombieArchetypeConfig PickArchetype()
    {
        if (!useArchetypes || archetypes == null || archetypes.Length == 0) return null;

        float totalWeight = 0f;
        for (int i = 0; i < archetypes.Length; i++)
        {
            ZombieArchetypeConfig config = archetypes[i];
            if (config == null || config.unlockWave > CurrentWave) continue;
            totalWeight += Mathf.Max(0f, config.weight);
        }

        if (totalWeight <= 0.01f) return null;

        float roll = UnityEngine.Random.value * totalWeight;
        for (int i = 0; i < archetypes.Length; i++)
        {
            ZombieArchetypeConfig config = archetypes[i];
            if (config == null || config.unlockWave > CurrentWave) continue;

            float weight = Mathf.Max(0f, config.weight);
            if (roll < weight) return config;
            roll -= weight;
        }

        return archetypes[archetypes.Length - 1];
    }

    /// <summary>Конфигурация архетипа по типу — для HUD и автотестов.</summary>
    public ZombieArchetypeConfig GetArchetypeConfig(ZombieArchetype type)
    {
        if (archetypes != null)
        {
            foreach (ZombieArchetypeConfig config in archetypes)
            {
                if (config != null && config.type == type) return config;
            }
        }

        return null;
    }

    public bool UseArchetypes => useArchetypes;

    public GameObject ZombiePrefab => zombiePrefab;
    public GameObject BossPrefab => bossPrefab;

    private void SpawnBoss()
    {
        GameObject prefab = bossPrefab != null ? bossPrefab : zombiePrefab;
        if (prefab == null) return;

        if (!TryFindSpawnPosition(out Vector3 position)) return;

        GameObject instance = Instantiate(prefab, position, Quaternion.identity);

        EnemyHealth health = instance.GetComponent<EnemyHealth>();
        if (health != null)
        {
            GameBalanceConfig c = Balance;
            float hp = 100f * CalculateHealthMultiplier(CurrentWave) * c.waveBossHealthMultiplier;
            float dmg = 5f * CalculateDamageMultiplier(CurrentWave) * c.waveBossDamageMultiplier;
            float speed = CalculateSpeedMultiplier(CurrentWave);
            health.Configure(hp, dmg, c.waveBossScale, true, speed);
            alive.Add(health);
        }

        Debug.Log($"[Волны] Мини-босс появился на волне {CurrentWave}!");
    }

    private bool TryFindSpawnPosition(out Vector3 position)
    {
        position = Vector3.zero;

        Vector3 center = transform.position;
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null) center = player.transform.position;

        for (int attempt = 0; attempt < 8; attempt++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float radius = UnityEngine.Random.Range(spawnRadiusMin, spawnRadiusMax);

            Vector3 candidate = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius) + Vector3.up;

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 6f, NavMesh.AllAreas))
            {
                position = hit.position + Vector3.up * 0.1f;
                return true;
            }
        }

        return false;
    }

    private void PruneDead()
    {
        for (int i = alive.Count - 1; i >= 0; i--)
        {
            EnemyHealth zombie = alive[i];
            if (zombie == null || zombie.IsDead)
            {
                alive.RemoveAt(i);
            }
        }
    }

    // ==========================================================
    // Внешние вызовы
    // ==========================================================

    public void OnZombieKilled(EnemyHealth zombie)
    {
        alive.Remove(zombie);
    }

    /// <summary>
    /// Применяет рекорд, загруженный из облака или бэкенда. Не понижает
    /// локальный рекорд и обновляет HUD.
    /// </summary>
    public void ApplyExternalBestWave(int wave)
    {
        if (wave <= BestWave) return;

        BestWave = wave;
        PlayerPrefs.SetInt(UpgradeSystem.BestWaveKey, BestWave);
        PlayerPrefs.Save();
        RefreshHud();

        Debug.Log("[Волны] Внешний рекорд применён: " + BestWave);
    }

    /// <summary>Устаревшее имя, сохранено для совместимости.</summary>
    public void ApplyCloudBestWave(int wave)
    {
        ApplyExternalBestWave(wave);
    }

    public void StopWaves()
    {
        phase = Phase.Stopped;
        toSpawn = 0;

        Debug.Log("[Волны] Остановлены.");
    }

    public void StartWaves(bool resetRecord = false)
    {
        if (phase != Phase.Stopped) return;

        alive.Clear();
        toSpawn = 0;
        phase = Phase.Intermission;
        countdown = 5f;
        if (resetRecord) NewRecord = false;

        Debug.Log("[Волны] Перезапуск.");
    }

#if UNITY_EDITOR
    private bool holdForTests;

    /// <summary>Только для автоматических Play Mode проверок: замораживает авто-ход волн.</summary>
    public void HoldForTests(bool hold)
    {
        holdForTests = hold;
    }

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public void SetStateForTests(int wave, Phase newPhase)
    {
        CurrentWave = wave;
        bossEveryNWaves = Mathf.Max(1, Balance.waveBossEvery);
        IsBossWave = wave > 0 && wave % Mathf.Max(1, bossEveryNWaves) == 0;
        currentSpawnInterval = CalculateSpawnInterval(Mathf.Max(1, wave));
        phase = newPhase;
        toSpawn = 0;
        alive.Clear();
        countdown = 999f;
    }

    /// <summary>Только для автоматических Play Mode проверок.</summary>
    public void FinishWaveForTests()
    {
        FinishWave();
    }

    /// <summary>Только для автоматических Play Mode проверок: спавнит одного зомби.</summary>
    public EnemyHealth SpawnZombieForTests()
    {
        if (zombiePrefab == null) return null;
        if (!TryFindSpawnPosition(out Vector3 position)) return null;

        GameObject instance = Instantiate(zombiePrefab, position, Quaternion.identity);
        EnemyHealth health = instance.GetComponent<EnemyHealth>();
        if (health != null) health.Configure(100f, 5f, 1f, false, 1f);
        return health;
    }

    /// <summary>Только для автотестов: спавнит зомби конкретного архетипа.</summary>
    public EnemyHealth SpawnZombieForTests(ZombieArchetype type)
    {
        if (zombiePrefab == null) return null;
        if (!TryFindSpawnPosition(out Vector3 position)) return null;

        GameObject instance = Instantiate(zombiePrefab, position, Quaternion.identity);
        EnemyHealth health = instance.GetComponent<EnemyHealth>();
        if (health == null) return null;

        ZombieArchetypeConfig config = GetArchetypeConfig(type);
        if (config == null)
        {
            config = ZombieArchetypeInfo.CreateDefaultConfigs()[(int)type];
        }

        float speed = Mathf.Max(0.5f, config.speedMultiplier);
        float healthValue = 100f * Mathf.Max(0.1f, config.healthMultiplier);
        float damageValue = 5f * Mathf.Max(0.1f, config.damageMultiplier);

        health.Configure(healthValue, damageValue,
            Mathf.Max(0.5f, config.scaleMultiplier), false, speed);
        ApplyArchetype(instance, config);
        return health;
    }
#endif

    // ==========================================================
    // HUD
    // ==========================================================

    private void BuildHud()
    {
        uiFont = LoadFont();

        GameObject canvasGo = new GameObject("WaveCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        bool mobile = MobileBuild.IsMobile;

        RectTransform panel = CreateRect("WavePanel", canvasGo.transform);
        panel.anchorMin = new Vector2(0.5f, 1f);
        panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.sizeDelta = mobile ? new Vector2(1140f, 100f) : new Vector2(780f, 96f);
        // На телефоне панель сдвинута правее, чтобы не перекрывать панель ресурсов слева.
        panel.anchoredPosition = mobile ? new Vector2(150f, -18f) : new Vector2(0f, -18f);

        titleBackground = panel.gameObject.AddComponent<Image>();
        titleBackground.color = NormalColor;

        RectTransform titleRect = CreateRect("Title", panel);
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.offsetMin = new Vector2(12f, 0f);
        titleRect.offsetMax = new Vector2(-12f, -6f);
        titleRect.sizeDelta = new Vector2(-24f, 48f);

        titleText = titleRect.gameObject.AddComponent<Text>();
        titleText.font = uiFont;
        titleText.fontSize = mobile ? 40 : 38;
        titleText.fontStyle = FontStyle.Bold;
        titleText.alignment = TextAnchor.MiddleCenter;
        titleText.color = Color.white;

        RectTransform infoRect = CreateRect("Info", panel);
        infoRect.anchorMin = new Vector2(0f, 0f);
        infoRect.anchorMax = new Vector2(1f, 0f);
        infoRect.pivot = new Vector2(0.5f, 0f);
        infoRect.offsetMin = new Vector2(12f, 6f);
        infoRect.offsetMax = new Vector2(-12f, 0f);
        infoRect.sizeDelta = new Vector2(-24f, mobile ? 40f : 38f);

        infoText = infoRect.gameObject.AddComponent<Text>();
        infoText.font = uiFont;
        infoText.fontSize = mobile ? 23 : 21;
        infoText.alignment = TextAnchor.MiddleCenter;
        infoText.color = new Color(0.9f, 0.9f, 0.92f);
    }

    private void RefreshHud()
    {
        if (titleText == null) return;

        if (phase == Phase.Stopped)
        {
            titleText.text = Localization.T("ВОЛНЫ ОСТАНОВЛЕНЫ");
            infoText.text = Localization.T("Рекорд: ") + BestWave;
            titleBackground.color = NormalColor;
            return;
        }

        string record = Localization.T("   •   Рекорд: ") + BestWave;

        if (CurrentWave <= 0)
        {
            titleText.text = Localization.T("ПОДГОТОВЬСЯ");
            infoText.text = Localization.T("Первая волна через ") +
                            Mathf.CeilToInt(Mathf.Max(0f, countdown)) +
                            Localization.T(" сек") + record;
            titleBackground.color = NormalColor;
            return;
        }

        if (IsBossWave)
        {
            titleText.text = Localization.T("ВОЛНА ") + CurrentWave + Localization.T(" — МИНИ-БОСС");
            titleBackground.color = BossColor;
        }
        else if (IsWeaponSwapWindow)
        {
            titleText.text = Localization.T("ВОЛНА ") + CurrentWave + Localization.T(" — СМЕНА ОРУЖИЯ");
            titleBackground.color = new Color(0.18f, 0.30f, 0.45f, 0.85f);
        }
        else
        {
            titleText.text = Localization.T("ВОЛНА ") + CurrentWave;
            titleBackground.color = NormalColor;
        }

        switch (phase)
        {
            case Phase.Intermission:
                infoText.text = Localization.T("Волна отбита! Следующая через ") +
                                Mathf.CeilToInt(Mathf.Max(0f, countdown)) +
                                Localization.T(" сек") +
                                (IsWeaponSwapWindow
                                    ? Localization.T(MobileBuild.IsMobile
                                        ? "   •   Оружие: кнопка справа"
                                        : "   •   Оружие: Z/X/C/V/F")
                                    : "") + record;
                break;
            case Phase.Spawning:
                infoText.text = Localization.T("Зомби идут... Осталось: ") + (alive.Count + toSpawn) + record;
                break;
            case Phase.Fighting:
                infoText.text = Localization.T("Осталось зомби: ") + alive.Count + record;
                break;
        }
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static Font LoadFont()
    {
        return UIFont.Get();
    }
}
