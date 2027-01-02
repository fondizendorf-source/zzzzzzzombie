using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Случайный бафф, который выпадает с зомби.</summary>
public enum BuffType
{
    None = 0,
    DualWield = 1,
    Immortality = 2,
    Fire = 3,
    Frost = 4
}

/// <summary>
/// Активный бафф игрока. Одновременно действует только один бафф; новый
/// заменяет старый. Здесь же собраны длительности и числовые эффекты.
/// </summary>
public class PlayerBuffs : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (LanMode.Client) return;
        // AfterSceneLoad вызывается только при старте игры. Подписка нужна,
        // чтобы баффы снова появились у игрока после рестарта сцены.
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
        if (FindFirstObjectByType<PlayerBuffs>() != null) return;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;

        player.AddComponent<PlayerBuffs>();
    }

    public static PlayerBuffs Instance { get; private set; }

    /// <summary>Растёт при каждом изменении баффа: HUD и оружие обновляются по нему.</summary>
    public static int Version { get; private set; }

    [Header("Длительности")]
    public float dualWieldDuration = 30f;
    public float immortalityDuration = 15f;
    public float fireDuration = 30f;
    public float frostDuration = 20f;

    [Header("Двойное оружие")]
    public float dualWieldAttackSpeed = 1.35f;
    [Tooltip("Множитель основной зоны. Урон удваивается второй зоной, а не множителем")]
    public float dualWieldDamage = 1f;
    public int dualWieldBonusTargets = 2;

    [Header("Заморозка")]
    public float frostFreezeDuration = 5f;
    public float frostHitFreezeDuration = 2.5f;

    [Header("Огонь")]
    [Range(0f, 1f)] public float fireBurnFraction = 0.35f;

    public BuffType ActiveType { get; private set; }
    public float RemainingTime { get; private set; }
    public float Duration { get; private set; }

    public bool HasBuff => ActiveType != BuffType.None && RemainingTime > 0f;
    public bool DualWieldActive => ActiveType == BuffType.DualWield && RemainingTime > 0f;
    public bool ImmortalityActive => ActiveType == BuffType.Immortality && RemainingTime > 0f;
    public bool FireWeaponActive => ActiveType == BuffType.Fire && RemainingTime > 0f;
    public bool FrostWeaponActive => ActiveType == BuffType.Frost && RemainingTime > 0f;

    public bool IsImmortal => ImmortalityActive;

    public float FrostFreezeDuration => Mathf.Max(0f, frostFreezeDuration);
    public float FrostHitFreezeDuration => Mathf.Max(0f, frostHitFreezeDuration);

    public float AttackSpeedMultiplier =>
        DualWieldActive ? Mathf.Max(1f, dualWieldAttackSpeed) : 1f;

    public float DamageMultiplier =>
        DualWieldActive ? Mathf.Max(1f, dualWieldDamage) : 1f;

    public int BonusTargets =>
        DualWieldActive ? Mathf.Max(0, dualWieldBonusTargets) : 0;

    public event Action<BuffType> BuffStarted;
    public event Action BuffEnded;

    private WeaponSystem weaponSystem;
    private PlayerHealth playerHealth;
    private GameObject aura;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        weaponSystem = GetComponent<WeaponSystem>();
        playerHealth = GetComponent<PlayerHealth>();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (aura != null) Destroy(aura);
    }

    private void Update()
    {
        if (!HasBuff) return;

        RemainingTime -= Time.deltaTime;
        if (RemainingTime <= 0f)
        {
            ClearBuff();
        }
    }

    /// <summary>Выдаёт бафф, заменяя предыдущий. Повторный бафф обновляет время.</summary>
    public bool ApplyBuff(BuffType type)
    {
        if (type == BuffType.None) return false;

        ActiveType = type;
        Duration = GetDuration(type);
        RemainingTime = Duration;
        Version++;

        if (weaponSystem == null) weaponSystem = GetComponent<WeaponSystem>();
        if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>();

        if (type == BuffType.Frost)
        {
            FreezeAllEnemies();
        }

        RebuildAura();

        if (weaponSystem != null) weaponSystem.RefreshBuffEffects();

        BuffStarted?.Invoke(type);
        return true;
    }

    /// <summary>Снимает активный бафф и возвращает обычные характеристики.</summary>
    public void ClearBuff()
    {
        if (ActiveType == BuffType.None) return;

        ActiveType = BuffType.None;
        RemainingTime = 0f;
        Duration = 0f;
        Version++;

        if (aura != null)
        {
            Destroy(aura);
            aura = null;
        }

        if (weaponSystem != null) weaponSystem.RefreshBuffEffects();

        BuffEnded?.Invoke();
    }

    public float GetDuration(BuffType type)
    {
        switch (type)
        {
            case BuffType.DualWield: return Mathf.Max(1f, dualWieldDuration);
            case BuffType.Immortality: return Mathf.Max(1f, immortalityDuration);
            case BuffType.Fire: return Mathf.Max(1f, fireDuration);
            case BuffType.Frost: return Mathf.Max(1f, frostDuration);
            default: return 0f;
        }
    }

    public static BuffType RandomType()
    {
        return (BuffType)UnityEngine.Random.Range(1, 5);
    }

    public static string GetDisplayName(BuffType type)
    {
        switch (type)
        {
            case BuffType.DualWield: return "Двойное оружие";
            case BuffType.Immortality: return "Бессмертие";
            case BuffType.Fire: return "Огненное оружие";
            case BuffType.Frost: return "Заморозка";
            default: return "Бафф";
        }
    }

    public static string GetDescription(BuffType type)
    {
        switch (type)
        {
            case BuffType.DualWield:
                return "Вторая рука наносит удар вторым оружием: суммарный урон x2, +35% скорость атаки и +2 цели.";
            case BuffType.Immortality:
                return "Урон по игроку не проходит, пока действует бафф.";
            case BuffType.Fire:
                return "Удары и стрелы поджигают врагов.";
            case BuffType.Frost:
                return "Все враги замирают, а попадания продлевают заморозку.";
            default:
                return string.Empty;
        }
    }

    public static Color GetColor(BuffType type)
    {
        switch (type)
        {
            case BuffType.DualWield: return new Color(0.35f, 0.9f, 1f);
            case BuffType.Immortality: return new Color(1f, 0.84f, 0.3f);
            case BuffType.Fire: return new Color(1f, 0.45f, 0.1f);
            case BuffType.Frost: return new Color(0.45f, 0.85f, 1f);
            default: return Color.white;
        }
    }

    private void FreezeAllEnemies()
    {
        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null || enemy.IsDead) continue;
            enemy.Freeze(frostFreezeDuration);
        }
    }

    private void RebuildAura()
    {
        if (aura != null) Destroy(aura);

        aura = ProceduralWeaponModels.CreateAura(GetColor(ActiveType));
        aura.transform.SetParent(transform, false);
        aura.transform.localPosition = Vector3.zero;
    }
}
