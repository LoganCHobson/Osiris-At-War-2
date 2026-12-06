using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class ArmyEntry
{
    public const float DestroyedBelow = 0.15f;

    public RegimentType type;
    public string armyName;
    public float strength = 1f;
    public int xp;
    public string hero;

    public bool IsHero => !string.IsNullOrEmpty(hero);
    public GroundRank Rank => GroundVeterancy.RankOf(xp);
    public float Power => type != null ? type.power * Mathf.Clamp01(strength) * GroundVeterancy.PowerMultiplier(xp) : 0f;
    public GroundRole Role => type != null ? type.role : GroundRole.Infantry;
    public bool IsMilitia => type != null && type.militia;
    public int populationCost => 0;
    public string Label => $"{armyName} ({Mathf.RoundToInt(strength * 100f)}%)" + (Rank > GroundRank.Green ? $" {Rank}" : "");

    private static readonly Dictionary<string, int> numbering = new Dictionary<string, int>();

    public static ArmyEntry New(RegimentType type, float strength = 1f)
    {
        if (type == null) return null;
        return new ArmyEntry { type = type, armyName = NextName(type), strength = Mathf.Clamp01(strength) };
    }

    public ArmyEntry Copy() => new ArmyEntry { type = type, armyName = armyName, strength = strength, xp = xp, hero = hero };

    public static List<ArmyEntry> Copy(List<ArmyEntry> armies)
    {
        List<ArmyEntry> copy = new List<ArmyEntry>();
        if (armies == null) return copy;
        foreach (ArmyEntry army in armies)
        {
            if (army != null && army.type != null) copy.Add(army.Copy());
        }
        return copy;
    }

    public static float PowerOf(IEnumerable<ArmyEntry> armies)
    {
        float total = 0f;
        if (armies == null) return total;
        foreach (ArmyEntry army in armies)
        {
            if (army != null) total += army.Power;
        }
        return total;
    }

    private static string NextName(RegimentType type)
    {
        numbering.TryGetValue(type.name, out int count);
        count++;
        numbering[type.name] = count;
        return $"{Ordinal(count)} {type.DisplayName}";
    }

    public static void Reserve(ArmyEntry army)
    {
        if (army == null || army.type == null || string.IsNullOrEmpty(army.armyName)) return;
        int space = army.armyName.IndexOf(' ');
        if (space <= 0) return;
        string digits = army.armyName.Substring(0, space).TrimEnd('s', 't', 'n', 'd', 'r', 'h');
        if (!int.TryParse(digits, out int number)) return;
        numbering.TryGetValue(army.type.name, out int count);
        if (number > count) numbering[army.type.name] = number;
    }

    private static string Ordinal(int number)
    {
        int lastTwo = number % 100;
        string suffix = lastTwo >= 11 && lastTwo <= 13 ? "th"
            : (number % 10) == 1 ? "st" : (number % 10) == 2 ? "nd" : (number % 10) == 3 ? "rd" : "th";
        return number + suffix;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNumbering() => numbering.Clear();
}
