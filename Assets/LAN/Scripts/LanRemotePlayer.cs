using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Удалённый игрок (LAN-клиент), представленный аватаром в мире.
/// На хосте аватар физически участвует в бою: зомби выбирают его целью,
/// а урон и смерть считает LanHostRuntime. На клиентах это просто визуальная модель.
/// </summary>
public class LanRemotePlayer : MonoBehaviour
{
    private static readonly List<LanRemotePlayer> all = new List<LanRemotePlayer>();

    public static IReadOnlyList<LanRemotePlayer> All => all;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        all.Clear();
    }

    public int Id;
    public WeaponSystem Weapons;
    public PlayerAnimation Anim;
    public float InvulnerableUntil;
    public int Hp;
    public int MaxHp;
    public int Kills;
    public bool IsDead;
    public float RespawnTimer;
    public float Yaw;
    public Vector2 MoveInput;
    public bool Run;
    public bool Attack;
    public float NextAttackTime;
    public int ComboStep = -1;
    public float LastComboTime = -999f;
    public float LastDamageTime = -999f;
    public float RegenTimer;
    public Vector3 LastPosition;
    public bool Moving;

    private void OnEnable()
    {
        if (!all.Contains(this)) all.Add(this);
    }

    private void OnDisable()
    {
        all.Remove(this);
    }

    /// <summary>Зомби бьёт по аватару: урон считается хостом.</summary>
    public void ApplyZombieDamage(int damage)
    {
        LanHostRuntime.DamageRemote(this, damage);
    }
}
