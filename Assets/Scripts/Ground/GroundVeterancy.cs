using UnityEngine;

public enum GroundRank { Green, Blooded, Veteran, Elite, Legendary }

public static class GroundVeterancy
{
    private static readonly int[] Thresholds = { 0, 25, 70, 150, 300 };
    public const float DamagePerRank = 0.05f;
    public const float HealthPerRank = 0.05f;
    public const float MoralePerRank = 0.08f;
    public const float PowerPerRank = 0.05f;
    public const float HeroScale = 2f;
    public const int SurvivedXp = 10;
    public const int WonXp = 6;
    public const float XpPerDamage = 0.02f;

    public static GroundRank RankOf(int xp)
    {
        for (int r = Thresholds.Length - 1; r > 0; r--)
            if (xp >= Thresholds[r]) return (GroundRank)r;
        return GroundRank.Green;
    }

    public static int ToNext(int xp)
    {
        GroundRank rank = RankOf(xp);
        return rank == GroundRank.Legendary ? 0 : Thresholds[(int)rank + 1] - xp;
    }

    private static float Scale(bool hero) => hero ? HeroScale : 1f;

    public static float DamageMultiplier(int xp, bool hero = false) => 1f + DamagePerRank * (int)RankOf(xp) * Scale(hero);
    public static float HealthMultiplier(int xp, bool hero = false) => 1f + HealthPerRank * (int)RankOf(xp) * Scale(hero);
    public static float MoraleBonus(int xp, bool hero = false) => MoralePerRank * (int)RankOf(xp) * Scale(hero);
    public static float PowerMultiplier(int xp) => 1f + PowerPerRank * (int)RankOf(xp);

    public static int Award(int earned, bool survived, bool won) =>
        Mathf.Max(0, earned) + (survived ? SurvivedXp + (won ? WonXp : 0) : 0);
}
