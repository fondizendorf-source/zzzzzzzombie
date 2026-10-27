using UnityEngine;
using UnityEngine.UI; // Для UI

public class PlayerHealth : MonoBehaviour
{
    [Header("Настройки здоровья")]
    [Tooltip("Максимальное здоровье игрока")]
    public int maxHealth = 150;
    
    [Tooltip("Текущее здоровье (только для чтения)")]
    [SerializeField] private int currentHealth;
    
    [Tooltip("Регенерация здоровья в секунду")]
    public float healthRegenRate = 0.5f;
    
    [Tooltip("Задержка перед началом регенерации после получения урона")]
    public float regenDelay = 5f;
    
    [Header("UI")]
    [Tooltip("Слайдер для отображения здоровья")]
    public Slider healthSlider;
    
    [Tooltip("Текст с числовым значением здоровья")]
    public Text healthText;
    
    [Header("Эффекты")]
    [Tooltip("Экран повреждения (красная вспышка)")]
    public Image damageOverlay;
    
    [Tooltip("Длительность эффекта повреждения")]
    public float damageEffectDuration = 0.3f;
    
    // Приватные переменные
    private float lastDamageTime;
    private float regenTimer;
    private Color overlayColor;
    private bool isDead;
    private PlayerAnimation playerAnimation;

    private Vector3 startPosition;
    private Quaternion startRotation;

    public bool IsDead => isDead;

    /// <summary>Максимум здоровья с учётом улучшений забега.</summary>
    public int EffectiveMaxHealth => maxHealth + UpgradeSystem.MaxHealthBonus;

    void Start()
    {
        startPosition = transform.position;
        startRotation = transform.rotation;

        currentHealth = EffectiveMaxHealth;
        playerAnimation = GetComponent<PlayerAnimation>();
        if (playerAnimation == null) playerAnimation = gameObject.AddComponent<PlayerAnimation>();

        UpdateHealthUI();
        
        if (damageOverlay != null)
        {
            overlayColor = damageOverlay.color;
            overlayColor.a = 0;
            damageOverlay.color = overlayColor;
        }
    }
    
    void Update()
    {
        // Мёртвые не регенерируют
        if (isDead) return;

        // Логика регенерации
        if (currentHealth < EffectiveMaxHealth)
        {
            if (Time.time - lastDamageTime >= regenDelay)
            {
                RegenerateHealth();
            }
        }
    }
    
    public void TakeDamage(int damage)
    {
        if (isDead) return;

        // Уменьшаем здоровье
        currentHealth -= damage;
        currentHealth = Mathf.Clamp(currentHealth, 0, EffectiveMaxHealth);
        
        // Запоминаем время получения урона
        lastDamageTime = Time.time;

        GameAudio.PlayPlayerHurt();

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(0.24f);
        
        // Обновляем UI
        UpdateHealthUI();
        
        // Показываем эффект повреждения
        StartCoroutine(ShowDamageEffect());
        
        // Проверяем смерть
        if (currentHealth <= 0)
        {
            Die();
        }
    }
    
    private void RegenerateHealth()
    {
        regenTimer += Time.deltaTime;
        if (regenTimer >= 1f / Mathf.Max(0.01f, healthRegenRate * UpgradeSystem.RegenMultiplier))
        {
            currentHealth = Mathf.Min(currentHealth + 1, EffectiveMaxHealth);
            UpdateHealthUI();
            regenTimer = 0;
        }
    }
    
    void UpdateHealthUI()
    {
        if (healthSlider != null)
        {
            healthSlider.maxValue = EffectiveMaxHealth;
            healthSlider.value = currentHealth;
        }
        
        if (healthText != null)
        {
            healthText.text = $"{currentHealth}/{EffectiveMaxHealth}";
        }
    }

    /// <summary>Добавляет здоровье от улучшения и сразу лечит на ту же величину.</summary>
    public void ApplyUpgradeHealth(int amount)
    {
        currentHealth = Mathf.Min(currentHealth + amount, EffectiveMaxHealth);
        UpdateHealthUI();
    }
    
    System.Collections.IEnumerator ShowDamageEffect()
    {
        if (damageOverlay == null) yield break;
        
        // Плавно показываем красный экран
        float elapsedTime = 0;
        while (elapsedTime < damageEffectDuration / 2)
        {
            elapsedTime += Time.deltaTime;
            overlayColor.a = Mathf.Lerp(0, 0.5f, elapsedTime / (damageEffectDuration / 2));
            damageOverlay.color = overlayColor;
            yield return null;
        }
        
        // Плавно убираем
        elapsedTime = 0;
        while (elapsedTime < damageEffectDuration / 2)
        {
            elapsedTime += Time.deltaTime;
            overlayColor.a = Mathf.Lerp(0.5f, 0, elapsedTime / (damageEffectDuration / 2));
            damageOverlay.color = overlayColor;
            yield return null;
        }
        
        overlayColor.a = 0;
        damageOverlay.color = overlayColor;
    }
    
    public void Heal(int amount)
    {
        currentHealth = Mathf.Min(currentHealth + amount, EffectiveMaxHealth);
        UpdateHealthUI();
    }

    /// <summary>
    /// Возвращает игрока к жизни для мягкого рестарта: полное HP,
    /// позиция на стартовой точке, управление включено.
    /// </summary>
    public void Revive()
    {
        isDead = false;
        currentHealth = EffectiveMaxHealth;
        lastDamageTime = 0f;
        regenTimer = 0f;

        transform.position = startPosition;
        transform.rotation = startRotation;

        // Камера от третьего лица снова встаёт за спину игрока.
        CameraFollow cameraFollow = FindFirstObjectByType<CameraFollow>();
        if (cameraFollow != null) cameraFollow.SnapToTarget();

        UpdateHealthUI();

        PlayerController controller = GetComponent<PlayerController>();
        if (controller != null) controller.enabled = true;

        if (playerAnimation != null) playerAnimation.ResetForRevive();

        if (WaveManager.Instance != null) WaveManager.Instance.StartWaves();
    }
    
    void Die()
    {
        if (isDead) return;
        isDead = true;

        Debug.Log("Игрок умер!");

        GameAudio.PlayPlayerDeath();

        CameraFollow camera = FindFirstObjectByType<CameraFollow>();
        if (camera != null) camera.AddShake(0.55f);

        // Проигрываем анимацию смерти
        if (playerAnimation != null) playerAnimation.TriggerDeath();

        // Останавливаем спавн, чтобы после смерти не плодились новые зомби
        EnemySpawner[] spawners = FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None);
        foreach (EnemySpawner spawner in spawners)
        {
            if (spawner != null) spawner.StopSpawning();
        }

        if (WaveManager.Instance != null) WaveManager.Instance.StopWaves();

        // Показываем экран смерти с кнопкой «Заново»
        DeathScreenUI.Show();

        // Отключаем контроллер и освобождаем курсор
        PlayerController controller = GetComponent<PlayerController>();
        if (controller != null)
        {
            controller.UnlockCursor();
            controller.enabled = false;
        }
    }
    
    // Публичное свойство для доступа к здоровью из других скриптов
    public int CurrentHealth => currentHealth;
}