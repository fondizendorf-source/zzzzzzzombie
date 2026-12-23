using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Болт башни/баллисты: летит вперёд, пробивает до нескольких зомби
/// (Ballista) и наносит колющий урон с пробитием брони. Объекты переиспользуются
/// через статический пул, чтобы не создавать мусор в бою.
/// </summary>
public class Bolt : MonoBehaviour
{
    [SerializeField] private float damage = 30f;
    [SerializeField] private float speed = 28f;
    [SerializeField] private float lifetime = 4f;

    private float lifeRemaining;
    private int enemyMask;
    private int pierceRemaining = 1;
    private float hitRadius = 0.18f;
    private float armorPierce = 0.25f;
    private float shieldPierce = 0f;

    private float markedBonus;
    private float bossBonus;
    private float frozenBonus;
    private bool isBallista;
    private bool isTower;
    private bool active;

    private readonly List<EnemyHealth> hitEnemies = new List<EnemyHealth>(8);
    private static readonly List<RaycastHit> castHits = new List<RaycastHit>(16);
    private static readonly Stack<Bolt> pool = new Stack<Bolt>();
    private static Transform poolRoot;

    private static GameBalanceConfig Config => GameBalanceConfig.Load();

    public float Damage => damage;
    public float Speed => speed;
    public int PierceRemaining => pierceRemaining;
    public int TotalHits => totalHits;
    private int totalHits;
    public bool IsActive => active;

    private void Awake()
    {
        EnsureMask();
    }

    private void EnsureMask()
    {
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        enemyMask = enemyLayer != -1 ? 1 << enemyLayer : ~0;
    }

    public void Init(float newDamage, float newSpeed)
    {
        Init(newDamage, newSpeed, 1, 0.18f, 0.25f, 0f, 0f, 0f, false, false);
    }

    public void Init(float newDamage, float newSpeed, int pierce, float radius, float armorPierceValue,
        float markedBonusValue, float bossBonusValue, float frozenBonusValue, bool ballista, bool tower)
    {
        damage = Mathf.Max(0f, newDamage);
        speed = Mathf.Max(0.1f, newSpeed);
        pierceRemaining = Mathf.Max(1, pierce);
        hitRadius = Mathf.Max(0.05f, radius);
        armorPierce = Mathf.Clamp01(armorPierceValue);
        markedBonus = Mathf.Max(0f, markedBonusValue);
        bossBonus = Mathf.Max(0f, bossBonusValue);
        frozenBonus = Mathf.Max(0f, frozenBonusValue);
        isBallista = ballista;
        isTower = tower;
        shieldPierce = isBallista ? 0.5f : 0f;
        lifeRemaining = Mathf.Max(0.2f, lifetime);
        hitEnemies.Clear();
        totalHits = 0;
        active = true;
    }

    private void Update()
    {
        if (!active) return;
        if (GameTime.IsPaused) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        float step = speed * dt;
        Vector3 direction = transform.forward;
        Vector3 origin = transform.position;

        castHits.Clear();
        if (enemyMask == 0) EnsureMask();
        RaycastHit[] hits = Physics.SphereCastAll(origin, hitRadius, direction, step + 0.05f,
            enemyMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            castHits.Add(hits[i]);
        }

        if (castHits.Count > 1)
        {
            castHits.Sort((a, b) => a.distance.CompareTo(b.distance));
        }

        for (int i = 0; i < castHits.Count && pierceRemaining > 0; i++)
        {
            RaycastHit hit = castHits[i];
            if (hit.collider == null) continue;

            EnemyHealth enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (enemy == null || enemy.IsDead) continue;
            if (hitEnemies.Contains(enemy)) continue;

            hitEnemies.Add(enemy);
            pierceRemaining--;
            totalHits++;

            DealHit(enemy, hit.point, direction);

            if (pierceRemaining <= 0)
            {
                Despawn();
                return;
            }
        }

        transform.position = origin + direction * step;
        lifeRemaining -= dt;
        if (lifeRemaining <= 0f)
        {
            Despawn();
        }
    }

    private void DealHit(EnemyHealth enemy, Vector3 point, Vector3 direction)
    {
        float finalDamage = damage;
        if (isBallista && TargetMarkSystem.IsMarked(enemy))
        {
            finalDamage *= 1f + markedBonus;
        }

        if (isBallista && enemy.IsBoss)
        {
            finalDamage *= 1f + bossBonus;
        }

        if (isTower && enemy.IsFrozen)
        {
            finalDamage *= 1f + frozenBonus;
        }

        enemy.TakeDamage(new DamageInfo
        {
            amount = finalDamage,
            type = DamageType.Piercing,
            point = point.sqrMagnitude > 0.001f ? point : enemy.AimPoint,
            direction = direction,
            fromProjectile = true,
            armorPierce = armorPierce,
            shieldPierce = shieldPierce,
            staggerMultiplier = isBallista ? 0.8f : 0.35f
        });
    }

    // ==========================================================
    // Пул
    // ==========================================================

    public static Bolt Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        Bolt bolt = null;

        while (pool.Count > 0 && bolt == null)
        {
            bolt = pool.Pop();
        }

        if (bolt == null)
        {
            GameObject instance;
            if (prefab != null)
            {
                instance = Instantiate(prefab, position, rotation);
            }
            else
            {
                instance = GameObject.CreatePrimitive(PrimitiveType.Cube);
                instance.name = "Bolt";
                instance.transform.localScale = new Vector3(0.08f, 0.08f, 0.7f);
                Collider col = instance.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }

            bolt = instance.GetComponent<Bolt>();
            if (bolt == null) bolt = instance.AddComponent<Bolt>();
        }

        bolt.transform.SetParent(null, false);
        bolt.transform.SetPositionAndRotation(position, rotation);
        bolt.gameObject.SetActive(true);
        bolt.EnsureMask();
        return bolt;
    }

    public void Despawn()
    {
        if (!active && !gameObject.activeSelf) return;
        active = false;
        pierceRemaining = 0;
        hitEnemies.Clear();

        if (poolRoot == null)
        {
            GameObject root = GameObject.Find("BoltPool");
            if (root == null) root = new GameObject("BoltPool");
            poolRoot = root.transform;
        }

        transform.SetParent(poolRoot, false);
        gameObject.SetActive(false);
        if (!pool.Contains(this)) pool.Push(this);
    }

    private void OnDisable()
    {
        active = false;
    }

#if UNITY_EDITOR
    public static int PoolCountForTests => pool.Count;

    public static void ClearPoolForTests()
    {
        while (pool.Count > 0)
        {
            Bolt bolt = pool.Pop();
            if (bolt != null) Destroy(bolt.gameObject);
        }
        poolRoot = null;
    }
#endif
}
