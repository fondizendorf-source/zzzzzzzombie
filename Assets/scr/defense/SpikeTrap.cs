using UnityEngine;

/// <summary>
/// Шипы: срабатывают, когда зомби наступает на зону, наносят урон группе
/// и замедляют её. Не блокируют движение, имеют состояние и анимацию.
/// Параметры берутся из GameBalanceConfig с учётом уровня постройки.
/// </summary>
[RequireComponent(typeof(BuildingHealth))]
public class SpikeTrap : MonoBehaviour
{
    [Header("Визуал")]
    [SerializeField] private Transform spikesRoot;
    [SerializeField] private float raisedHeight = 0.55f;
    [SerializeField] private float raiseSpeed = 9f;

    private BuildingHealth health;
    private float nextTriggerTime;
    private float spikesT;
    private bool spikesRaised;
    private Vector3 spikesClosedLocalPos;
    private bool spikesBaseCaptured;

    public bool IsReady => Time.time >= nextTriggerTime;
    public bool IsTriggered => spikesRaised;
    public float CooldownRemaining => Mathf.Max(0f, nextTriggerTime - Time.time);
    public int TriggerCount { get; private set; }
    public float LastTriggerTime { get; private set; } = -999f;

    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    public float CurrentRadius
    {
        get
        {
            GameBalanceConfig.BuildingBalance entry = Entry;
            return Mathf.Max(0.5f, entry.trapRadius > 0f ? entry.trapRadius : 2f);
        }
    }

    public float CurrentSlowPercent
    {
        get
        {
            GameBalanceConfig.BuildingBalance entry = Entry;
            return Mathf.Clamp(entry.trapSlowPercent > 0f ? entry.trapSlowPercent : 0.45f, 0f, 0.9f);
        }
    }

    public float CurrentSlowDuration
    {
        get
        {
            GameBalanceConfig.BuildingBalance entry = Entry;
            return Mathf.Max(0.1f, entry.trapSlowDuration > 0f ? entry.trapSlowDuration : 2.2f);
        }
    }

    public float CurrentDamage
    {
        get
        {
            GameBalanceConfig.BuildingBalance entry = Entry;
            int level = health != null ? health.Level : 1;
            float baseDamage = entry.trapDamage > 0f ? entry.trapDamage : 26f;
            float perLevel = entry.trapDamagePerLevel > 0f ? entry.trapDamagePerLevel : 0.22f;
            return baseDamage * (1f + perLevel * Mathf.Max(0, level - 1));
        }
    }

    public float CurrentCooldown
    {
        get
        {
            GameBalanceConfig.BuildingBalance entry = Entry;
            int level = health != null ? health.Level : 1;
            float baseCooldown = entry.trapCooldown > 0f ? entry.trapCooldown : 2f;
            float reduction = entry.trapCooldownReductionPerLevel;
            return Mathf.Max(0.35f, baseCooldown * (1f - reduction * Mathf.Max(0, level - 1)));
        }
    }

    private GameBalanceConfig.BuildingBalance Entry
    {
        get
        {
            if (health == null) health = GetComponent<BuildingHealth>();
            return health != null ? health.Entry : Config.GetBuilding(BuildManager.BuildingType.SpikeTrap);
        }
    }

    private void Awake()
    {
        health = GetComponent<BuildingHealth>();
        if (spikesRoot == null)
        {
            Transform found = transform.Find("Spikes");
            spikesRoot = found != null ? found : transform;
        }

        CaptureSpikesBase();
    }

    private void CaptureSpikesBase()
    {
        if (spikesBaseCaptured || spikesRoot == null) return;
        spikesBaseCaptured = true;
        spikesClosedLocalPos = spikesRoot.localPosition;
    }

    private void Update()
    {
        AnimateSpikes();

        if (GameTime.IsPaused) return;
        if (health != null && health.IsDestroyed) return;

        if (Time.time >= nextTriggerTime)
        {
            if (TryTrigger())
            {
                nextTriggerTime = Time.time + CurrentCooldown;
            }
        }
    }

    /// <summary>Проверяет зомби в радиусе и срабатывает, если кто-то есть.</summary>
    public bool TryTrigger()
    {
        float radius = CurrentRadius;
        Vector3 center = transform.position;
        float sqrRadius = radius * radius;

        var enemies = EnemyHealth.ActiveEnemies;
        bool any = false;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth enemy = enemies[i];
            if (enemy == null || enemy.IsDead) continue;

            Vector3 delta = enemy.transform.position - center;
            delta.y = 0f;
            if (delta.sqrMagnitude <= sqrRadius)
            {
                any = true;
                break;
            }
        }

        if (!any) return false;
        Trigger();
        return true;
    }

    /// <summary>Немедленно срабатывает: урон и замедление всем в радиусе.</summary>
    public void Trigger()
    {
        float radius = CurrentRadius;
        Vector3 center = transform.position;
        float sqrRadius = radius * radius;
        float damage = CurrentDamage;
        float slowPercent = CurrentSlowPercent;
        float slowDuration = CurrentSlowDuration;

        TriggerCount++;
        LastTriggerTime = Time.time;
        spikesRaised = true;
        spikesT = 0f;
        GameAudio.PlayBuildingHit();

        triggerBuffer.Clear();
        var enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth enemy = enemies[i];
            if (enemy != null && !enemy.IsDead) triggerBuffer.Add(enemy);
        }

        for (int i = 0; i < triggerBuffer.Count; i++)
        {
            EnemyHealth enemy = triggerBuffer[i];
            if (enemy == null || enemy.IsDead) continue;

            Vector3 delta = enemy.transform.position - center;
            delta.y = 0f;
            if (delta.sqrMagnitude > sqrRadius) continue;

            enemy.ApplySlow(slowPercent, slowDuration);
            Vector3 dir = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector3.up;
            enemy.TakeDamage(new DamageInfo
            {
                amount = damage,
                type = DamageType.Piercing,
                point = enemy.AimPoint,
                direction = dir,
                armorPierce = 0.35f,
                staggerMultiplier = 0.35f
            });
        }
    }

    private static readonly System.Collections.Generic.List<EnemyHealth> triggerBuffer =
        new System.Collections.Generic.List<EnemyHealth>(32);

    private void AnimateSpikes()
    {
        if (spikesRoot == null) return;
        CaptureSpikesBase();

        float target = spikesRaised ? 1f : 0f;
        if (!Mathf.Approximately(spikesT, target))
        {
            spikesT = Mathf.MoveTowards(spikesT, target, raiseSpeed * Time.deltaTime);
            Vector3 pos = spikesClosedLocalPos;
            pos.y += raisedHeight * Mathf.SmoothStep(0f, 1f, spikesT);
            spikesRoot.localPosition = pos;
        }

        if (spikesRaised && spikesT >= 1f)
        {
            spikesRaised = false;
        }
    }

    public void OnBuildingLevelChanged()
    {
        // Характеристики считаются динамически из уровня.
    }

#if UNITY_EDITOR
    public void ForceTriggerForTests()
    {
        Trigger();
    }
#endif
}
