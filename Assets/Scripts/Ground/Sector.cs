using System.Collections.Generic;
using System.Linq;

[System.Serializable]
public class Sector
{
    public int index;
    public string name;
    public bool capital;
    public Faction owner;
    public List<ArmyEntry> troops = new List<ArmyEntry>();
    public List<GroundBuilding> slots = new List<GroundBuilding>();
    public int ruinedMask;
    public float repairTimer;
    public float avanti;
    public float humans;
    public float captives;
    public float unrest;
    public float revolt;
    public float siegeTime;
    public float deportProgress;
    public bool deporting;
    public string captiveHero;
    public bool peopled;
    public float bombardment;

    public float Power => ArmyEntry.PowerOf(troops);
    public bool Defended => troops.Count > 0;

    public IEnumerable<int> Structures
    {
        get
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].Complete) yield return i;
            }
            if (capital) yield return GroundBuildings.HeadquartersIndex;
        }
    }

    public int StructureCount => Structures.Count();
    public int RuinedCount => Structures.Count(IsRuined);
    public bool IsRuined(int structure) => (ruinedMask & (1 << structure)) != 0;
    public void SetRuined(int structure, bool ruined)
    {
        if (ruined) ruinedMask |= 1 << structure;
        else ruinedMask &= ~(1 << structure);
    }
    public bool Wrecked => StructureCount > 0 && RuinedCount >= StructureCount;
    public bool Damaged => Structures.Any(IsRuined);
    public bool HasCaptives => captives > 0.01f;
    public bool HasAvanti => avanti > 0.01f;
    public bool HasCaptiveHero => !string.IsNullOrEmpty(captiveHero);
    public int FreeSlots => slots.Count(s => s.Empty);

    public string Title => capital ? $"{name} (Capital)" : name;

    public string Describe()
    {
        List<string> parts = new List<string>();
        if (capital) parts.Add("Planetary capital: taking it captures the planet.");
        foreach (GroundBuilding building in slots)
        {
            if (building.Empty) continue;
            parts.Add(building.Complete ? GroundBuildings.Name(building.kind) : $"{GroundBuildings.Name(building.kind)} ({UnityEngine.Mathf.RoundToInt(building.progress * 100f)}%)");
        }
        if (parts.Count == (capital ? 1 : 0)) parts.Add($"{FreeSlots} empty building slot{(FreeSlots == 1 ? "" : "s")}");
        return string.Join("  ·  ", parts);
    }

    public Sector Copy() => new Sector
    {
        index = index, name = name, capital = capital, owner = owner, troops = ArmyEntry.Copy(troops), slots = slots.Select(b => b.Copy()).ToList(),
        ruinedMask = ruinedMask, repairTimer = repairTimer, avanti = avanti, humans = humans, captives = captives, unrest = unrest, revolt = revolt, siegeTime = siegeTime,
        deportProgress = deportProgress, deporting = deporting, captiveHero = captiveHero, peopled = peopled, bombardment = bombardment
    };

    public static List<Sector> Copy(List<Sector> sectors)
    {
        List<Sector> copy = new List<Sector>();
        if (sectors == null) return copy;
        foreach (Sector sector in sectors)
        {
            if (sector != null) copy.Add(sector.Copy());
        }
        return copy;
    }

    private static readonly string[] Bearings = { "Northern", "Southern", "Eastern", "Western", "Equatorial", "Polar", "Central", "Outer", "Upper", "Lower" };
    private static readonly string[] Lands = { "Reach", "Highlands", "Basin", "Expanse", "Marches", "Plateau", "Lowlands", "Coast", "Wastes", "Valley", "Steppe", "Range" };

    public static string RegionName(System.Random random, ICollection<string> taken)
    {
        for (int attempt = 0; attempt < 40; attempt++)
        {
            string name = $"{Bearings[random.Next(Bearings.Length)]} {Lands[random.Next(Lands.Length)]}";
            if (!taken.Contains(name)) return name;
        }
        return $"Region {taken.Count + 1}";
    }
}

[System.Serializable]
public class RegimentOrder
{
    public RegimentType type;
    public float remainingTime;
    public string hero;
    public int region = -1;
    public string deliverTo;
}
