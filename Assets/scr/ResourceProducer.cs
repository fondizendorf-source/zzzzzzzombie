using UnityEngine;

public class ResourceProducer : MonoBehaviour
{
    public enum ResourceType { Food, Wood, Stone }
    
    [Header("Настройки добычи")]
    [SerializeField] private ResourceType resourceToProduce;
    [SerializeField] private int productionAmount = 5; // Сколько ресурсов дает за раз
    [SerializeField] private float productionInterval = 3f; // Каждые сколько секунд копить ресурс

    private float timer;

    private void Start()
    {
        timer = productionInterval;
    }

    private void Update()
    {
        timer -= Time.deltaTime;

        if (timer <= 0f)
        {
            Produce();
            timer = productionInterval; // Сброс таймера
        }
    }

    private void Produce()
    {
        if (EconomyManager.Instance == null) return;

        string resourceName = "";
        switch (resourceToProduce)
        {
            case ResourceType.Food: resourceName = "food"; break;
            case ResourceType.Wood: resourceName = "wood"; break;
            case ResourceType.Stone: resourceName = "stone"; break;
        }

        // Передаем накопленный ресурс в общий кошелек
        int amount = Mathf.Max(1, Mathf.RoundToInt(productionAmount * Mathf.Max(0.1f, UpgradeSystem.IncomeMultiplier)));
        EconomyManager.Instance.AddResource(resourceName, amount);
        Debug.Log($"[Производство] {gameObject.name} произвел {amount} ед. {resourceName}");
    }
}
