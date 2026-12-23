using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Непрерывное производство ресурса (лесопилка — дерево, каменоломня — камень).
/// Работает и в бою, и в передышке, с момента установки. При заполнении склада
/// останавливается и возобновляется после траты. Все числа — из GameBalanceConfig.
/// </summary>
public class ResourceProducer : MonoBehaviour
{
    // Числовые значения сохранены для совместимости со старыми префабами.
    public enum ResourceType { Food = 0, Wood = 1, Stone = 2 }

    [Header("Настройки добычи")]
    [SerializeField] private ResourceType resourceToProduce = ResourceType.Wood;

    [Header("Визуал (необязательно)")]
    [SerializeField] private Transform spinPart;
    [SerializeField] private float spinSpeed = 140f;
    [SerializeField] private Transform pulsePart;

    private BuildingHealth health;
    private float accumulator;
    private float pulse;
    private Vector3 pulseBaseScale = Vector3.one;
    private bool pulseBaseCaptured;

    private static readonly List<ResourceProducer> activeProducers = new List<ResourceProducer>();
    private static ResourceProducer[] cachedProducers = System.Array.Empty<ResourceProducer>();
    private static bool registryDirty = true;

    /// <summary>Кэшированный снимок активных производителей (без аллокаций каждый кадр).</summary>
    public static ResourceProducer[] ActiveProducers
    {
        get
        {
            if (registryDirty)
            {
                cachedProducers = activeProducers.ToArray();
                registryDirty = false;
            }

            return cachedProducers;
        }
    }

    public ResourceType Resource => resourceToProduce;

    public BuildingHealth Health
    {
        get
        {
            if (health == null) health = GetComponent<BuildingHealth>();
            return health;
        }
    }

    public float BaseProductionPerSecond
    {
        get
        {
            BuildingHealth building = Health;
            GameBalanceConfig.BuildingBalance entry = building != null
                ? building.Entry
                : GameBalanceConfig.Load().GetBuilding(ResourceToBuilding(resourceToProduce));
            int level = building != null ? building.Level : 1;
            float baseRate = entry.productionPerSecond > 0f ? entry.productionPerSecond : 0f;
            return baseRate * (1f + Mathf.Max(0f, entry.productionPerLevel) * Mathf.Max(0, level - 1));
        }
    }

    public float ProductionPerSecond
    {
        get
        {
            if (resourceToProduce == ResourceType.Food) return 0f;
            return BaseProductionPerSecond * Mathf.Max(0.1f, UpgradeSystem.ProductionMultiplier);
        }
    }

    public float Accumulator => accumulator;
    public bool IsAtCap
    {
        get
        {
            EconomyManager economy = EconomyManager.Instance;
            return economy != null && economy.IsAtCap(GetResourceName());
        }
    }

    private static BuildManager.BuildingType ResourceToBuilding(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.Stone: return BuildManager.BuildingType.Quarry;
            default: return BuildManager.BuildingType.Sawmill;
        }
    }

    public string GetResourceName()
    {
        switch (resourceToProduce)
        {
            case ResourceType.Wood: return "wood";
            case ResourceType.Stone: return "stone";
            default: return "food";
        }
    }

    private void Awake()
    {
        if (pulsePart != null) pulseBaseScale = pulsePart.localScale;
    }

    private void OnEnable()
    {
        if (!activeProducers.Contains(this)) activeProducers.Add(this);
        registryDirty = true;
    }

    private void OnDisable()
    {
        activeProducers.Remove(this);
        registryDirty = true;
    }

    private void Update()
    {
        AnimateVisual(Time.deltaTime);

        if (GameTime.IsPaused) return;

        ProcessProduction(Time.deltaTime);
    }

    private void ProcessProduction(float deltaTime)
    {
        if (deltaTime <= 0f) return;
        if (resourceToProduce == ResourceType.Food) return;

        string resourceName = GetResourceName();
        EconomyManager economy = EconomyManager.Instance;
        if (economy == null) return;

        // Склад заполнен — производство стоит и не копит «долг» до траты.
        if (economy.IsAtCap(resourceName))
        {
            return;
        }

        float rate = ProductionPerSecond;
        if (rate <= 0f) return;

        accumulator += rate * deltaTime;

        if (accumulator >= 1f)
        {
            int amount = Mathf.FloorToInt(accumulator);
            if (amount > 0)
            {
                accumulator -= amount;
                int added = economy.AddResource(resourceName, amount);
                if (added > 0)
                {
                    pulse = 1f;
                }

                if (added < amount || economy.IsAtCap(resourceName))
                {
                    // Излишек сверх вместимости не теряется в виде долга.
                    accumulator = 0f;
                }
            }
        }
    }

    /// <summary>Продвигает производство на заданное число секунд (для тестов).</summary>
    public void SimulateSeconds(float seconds)
    {
        ProcessProduction(seconds);
    }

    private void AnimateVisual(float deltaTime)
    {
        if (spinPart != null)
        {
            spinPart.Rotate(0f, spinSpeed * deltaTime, 0f, Space.Self);
        }

        if (pulsePart != null)
        {
            if (!pulseBaseCaptured)
            {
                pulseBaseCaptured = true;
                pulseBaseScale = pulsePart.localScale;
            }

            if (pulse > 0f)
            {
                pulse = Mathf.Max(0f, pulse - deltaTime * 3.2f);
                float scale = 1f + Mathf.Sin(pulse * Mathf.PI) * 0.12f;
                pulsePart.localScale = pulseBaseScale * scale;
            }
            else if (pulsePart.localScale != pulseBaseScale)
            {
                pulsePart.localScale = pulseBaseScale;
            }
        }
    }

    public void OnBuildingLevelChanged()
    {
        // Скорость пересчитывается динамически из уровня постройки.
    }

#if UNITY_EDITOR
    public void SetAccumulatorForTests(float value)
    {
        accumulator = Mathf.Max(0f, value);
    }
#endif
}
