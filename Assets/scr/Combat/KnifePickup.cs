using UnityEngine;

/// <summary>
/// Лежащий на земле метательный нож. Игрок подходит — нож притягивается
/// и уходит в боезапас. Если запас полон, нож остаётся лежать.
/// </summary>
public class KnifePickup : MonoBehaviour
{
    [Header("Подбор")]
    public float pickupRadius = 1.7f;
    public float magnetRadius = 4.2f;
    public float magnetSpeed = 9f;
    [Tooltip("Сколько секунд нож лежит на земле до исчезновения")]
    public float lifetime = 45f;

    [Header("Визуал")]
    public float spinSpeed = 110f;
    public float bobHeight = 0.12f;
    public float bobSpeed = 2.4f;

    private Transform player;
    private ThrowingKnifeSystem knives;
    private float baseY;
    private float bobPhase;
    private bool collected;

    private void Start()
    {
        baseY = transform.position.y;
        bobPhase = Random.Range(0f, Mathf.PI * 2f);
        FindPlayer();
    }

    private void Update()
    {
        if (collected) return;
        if (GameTime.IsPaused) return;

        lifetime -= Time.deltaTime;
        if (lifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        if (player == null) FindPlayer();
        if (player == null) return;

        Vector3 target = player.position + Vector3.up * 1.0f;
        Vector3 toPlayer = target - transform.position;
        float distance = toPlayer.magnitude;

        if (distance <= pickupRadius)
        {
            if (Collect()) return;
        }
        else if (distance <= magnetRadius)
        {
            // Магнит: нож сам летит к игроку, но не мгновенно.
            transform.position = Vector3.MoveTowards(transform.position, target,
                magnetSpeed * Time.deltaTime);
            transform.Rotate(0f, spinSpeed * 1.6f * Time.deltaTime, 0f, Space.World);
            return;
        }

        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);

        Vector3 position = transform.position;
        position.y = baseY + Mathf.Sin(Time.time * bobSpeed + bobPhase) * bobHeight;
        transform.position = position;
    }

    /// <summary>Пытается положить нож в боезапас игрока.</summary>
    public bool Collect()
    {
        if (collected) return false;

        if (knives == null && player != null)
        {
            knives = player.GetComponent<ThrowingKnifeSystem>();
        }

        if (knives == null) return false;
        if (knives.AddKnives(1) <= 0) return false;

        collected = true;
        CombatFeedback.Pickup(transform.position + Vector3.up * 0.25f,
            new Color(0.65f, 0.92f, 1f));
        Destroy(gameObject);
        return true;
    }

    private void FindPlayer()
    {
        GameObject found = GameObject.FindGameObjectWithTag("Player");
        if (found == null) return;

        player = found.transform;
        knives = found.GetComponent<ThrowingKnifeSystem>();
    }
}
