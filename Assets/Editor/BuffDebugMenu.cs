using UnityEditor;
using UnityEngine;

/// <summary>
/// Отладочное меню разработчика: спавнит баффы рядом с игроком в Play Mode.
/// Файл лежит в Editor, поэтому в сборку не попадает.
/// </summary>
public static class BuffDebugMenu
{
    private const string Root = "Tools/Zombie Game/Debug/Buffs/";

    [MenuItem(Root + "Spawn Random at Player", false, 0)]
    private static void SpawnRandom()
    {
        Spawn(PlayerBuffs.RandomType());
    }

    [MenuItem(Root + "Spawn Dual Wield at Player", false, 1)]
    private static void SpawnDualWield()
    {
        Spawn(BuffType.DualWield);
    }

    [MenuItem(Root + "Spawn Immortality at Player", false, 2)]
    private static void SpawnImmortality()
    {
        Spawn(BuffType.Immortality);
    }

    [MenuItem(Root + "Spawn Fire at Player", false, 3)]
    private static void SpawnFire()
    {
        Spawn(BuffType.Fire);
    }

    [MenuItem(Root + "Spawn Frost at Player", false, 4)]
    private static void SpawnFrost()
    {
        Spawn(BuffType.Frost);
    }

    [MenuItem(Root + "Clear Pickups", false, 20)]
    private static void ClearPickups()
    {
        if (!EditorApplication.isPlaying)
        {
            Debug.LogWarning("[BuffDebug] Удалять баффы можно только в Play Mode.");
            return;
        }

        BuffPickup[] pickups = Object.FindObjectsByType<BuffPickup>();
        int count = pickups != null ? pickups.Length : 0;

        if (pickups != null)
        {
            foreach (BuffPickup pickup in pickups)
            {
                if (pickup != null) Object.Destroy(pickup.gameObject);
            }
        }

        Debug.Log($"[BuffDebug] Удалено баффов: {count}");
    }

    private static void Spawn(BuffType type)
    {
        if (!EditorApplication.isPlaying)
        {
            Debug.LogWarning("[BuffDebug] Войди в Play Mode, чтобы заспавнить бафф.");
            return;
        }

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            Debug.LogWarning("[BuffDebug] Не найден объект с тегом Player.");
            return;
        }

        // 5 метров вперёд — чуть дальше радиуса притяжения, чтобы бафф
        // было видно на земле и можно было подойти к нему вручную.
        Vector3 position = player.transform.position +
                           player.transform.forward * 5f + Vector3.up * 1.2f;

        BuffPickup pickup = BuffPickup.Spawn(position, type);
        if (pickup == null) return;

        Selection.activeGameObject = pickup.gameObject;
        Debug.Log($"[BuffDebug] Заспавнен бафф «{PlayerBuffs.GetDisplayName(type)}». " +
                  "Подойди к нему, чтобы подобрать.");
    }
}
