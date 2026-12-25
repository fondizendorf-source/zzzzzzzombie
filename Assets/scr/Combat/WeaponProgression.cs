using System;

[Serializable]
public enum WeaponBranch
{
    Blunt = 0,
    Piercing = 1,
    Slashing = 2,
    Ranged = 3
}

[Serializable]
public class WeaponTierCost
{
    public int gold;
    public int wood;
    public int stone;
    public int requiredSawmillLevel;
    public int requiredQuarryLevel;
    public int requiredStorageTier;

    public WeaponTierCost(int gold, int wood, int stone, int sawmillLv, int quarryLv, int storageTier)
    {
        this.gold = gold;
        this.wood = wood;
        this.stone = stone;
        requiredSawmillLevel = sawmillLv;
        requiredQuarryLevel = quarryLv;
        requiredStorageTier = storageTier;
    }
}

public static class WeaponProgression
{
    public const int BranchCount = 4;
    public const int MaxTier = 5; // 1..5

    // Tier 1 is free (start). Costs are for upgrading TO that tier.
    private static readonly WeaponTierCost[] Costs =
    {
        new WeaponTierCost(0,   0,   0,   0, 0, 0), // tier 1
        new WeaponTierCost(140, 0,   0,   0, 0, 0), // tier 2
        new WeaponTierCost(320, 70,  50,  1, 1, 0), // tier 3
        new WeaponTierCost(650, 180, 140, 2, 2, 1), // tier 4
        new WeaponTierCost(1100,320, 260, 3, 3, 2), // tier 5
    };

    public static WeaponTierCost GetCost(int tier)
    {
        int idx = Math.Clamp(tier - 1, 0, Costs.Length - 1);
        return Costs[idx];
    }

    public static string GetBranchName(WeaponBranch branch)
    {
        switch (branch)
        {
            case WeaponBranch.Blunt: return "\u0422\u0443\u043f\u043e\u0435";
            case WeaponBranch.Piercing: return "\u041a\u043e\u043b\u044e\u0449\u0435\u0435";
            case WeaponBranch.Slashing: return "\u0420\u0435\u0436\u0443\u0449\u0435\u0435";
            case WeaponBranch.Ranged: return "\u0414\u0430\u043b\u044c\u043d\u043e\u0431\u043e\u0439\u043d\u043e\u0435";
            default: return "\u041e\u0440\u0443\u0436\u0438\u0435";
        }
    }
}
