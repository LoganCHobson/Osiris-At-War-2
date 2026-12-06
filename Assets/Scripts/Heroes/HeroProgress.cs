using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class HeroProgress
{
    public const int MaxRank = 5;
    public const int WinXp = 100;
    public const int LossXp = 40;
    public const float BuffPerRank = 0.1f;
    public const float PowerPerRank = 0.05f;
    public static readonly int[] RankXp = { 0, 100, 250, 450, 700 };
    public static readonly int[] TraitRanks = { 3, 5 };

    [System.Serializable]
    public class Record
    {
        public string id;
        public int xp;
        public int rank = 1;
        public List<string> traits = new List<string>();
    }

    public struct Trait
    {
        public string name;
        public HeroBuff buff;
        public float value;
    }

    public static readonly Trait[] Traits =
    {
        new Trait { name = "Gunnery Master", buff = HeroBuff.Accuracy, value = 0.08f },
        new Trait { name = "Long Arm", buff = HeroBuff.Range, value = 0.08f },
        new Trait { name = "Swift Hand", buff = HeroBuff.Speed, value = 0.08f },
        new Trait { name = "Iron Will", buff = HeroBuff.Resolve, value = 0.2f },
        new Trait { name = "Quartermaster", buff = HeroBuff.Reinforcement, value = 0.15f },
        new Trait { name = "Shipwright", buff = HeroBuff.HullRepair, value = 0.02f },
        new Trait { name = "Firebrand", buff = HeroBuff.Damage, value = 0.08f },
        new Trait { name = "Deck Boss", buff = HeroBuff.FighterLaunch, value = 0.15f },
        new Trait { name = "Tactician", buff = HeroBuff.AbilityCooldown, value = 0.12f },
        new Trait { name = "Shieldwright", buff = HeroBuff.ShieldRegen, value = 0.15f },
    };

    private static readonly Dictionary<string, Record> records = new Dictionary<string, Record>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Hook()
    {
        records.Clear();
        GalacticEvents.BattleResolved -= OnBattle;
        GalacticEvents.BattleResolved += OnBattle;
    }

    public static Record Of(string id) => id != null && records.TryGetValue(id, out Record record) ? record : null;

    public static int Rank(string id) => Of(id)?.rank ?? 1;

    public static float BuffScale(string id) => 1f + BuffPerRank * (Rank(id) - 1);

    public static float PowerScale(string id) => 1f + PowerPerRank * (Rank(id) - 1);

    public static float TraitBuff(string id, HeroBuff buff)
    {
        Record record = Of(id);
        if (record == null) return 0f;
        float total = 0f;
        foreach (string name in record.traits)
        {
            foreach (Trait trait in Traits) if (trait.name == name && trait.buff == buff) total += trait.value;
        }
        return total;
    }

    public static void Clear() => records.Clear();

    public static List<Record> Capture() => records.Values.Select(r => JsonUtility.FromJson<Record>(JsonUtility.ToJson(r))).ToList();

    public static void Restore(List<Record> saved)
    {
        records.Clear();
        if (saved == null) return;
        foreach (Record record in saved)
        {
            if (record != null && !string.IsNullOrEmpty(record.id)) records[record.id] = record;
        }
    }

    private static void OnBattle(BattleReport report)
    {
        if (report == null || report.planet == null) return;
        Faction winner = report.attackerWon ? report.attacker : report.defender;
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet == null || fleet.currentPlanet != report.planet) continue;
            if (fleet.faction != report.attacker && fleet.faction != report.defender) continue;
            foreach (ShipEntry ship in fleet.ships)
            {
                if (ship != null && ship.IsHero) Award(ship.hero, fleet.faction == winner ? WinXp : LossXp);
            }
        }
    }

    public static void Award(string id, int xp)
    {
        HeroDefinition hero = HeroDefinition.Find(id);
        if (hero == null || xp <= 0) return;
        if (!records.TryGetValue(id, out Record record)) records[id] = record = new Record { id = id };
        record.xp += xp;
        while (record.rank < MaxRank && record.xp >= RankXp[record.rank])
        {
            record.rank++;
            string trait = TraitRanks.Contains(record.rank) ? PickTrait(hero, record) : null;
            if (trait != null) record.traits.Add(trait);
            if (Strength.IsPlayer(FactionNamed(hero.factionName)))
                Toast.Show($"{hero.title} {hero.name} reaches rank {record.rank}{(trait != null ? $" and earns {trait}" : "")}");
        }
    }

    public static Faction FactionNamed(string name) =>
        string.IsNullOrEmpty(name) ? null : SaveRegistry.Factions.FirstOrDefault(f => f != null && f.factionName == name);

    private static string PickTrait(HeroDefinition hero, Record record)
    {
        bool avanti = hero.shipClass != null && hero.shipClass.StartsWith("Avanti");
        List<Trait> pool = Traits.Where(t => !record.traits.Contains(t.name) && (avanti || t.buff != HeroBuff.ShieldRegen)).ToList();
        if (pool.Count == 0) return null;
        List<Trait> favoured = pool.Where(t => hero.BaseBuff(t.buff) > 0f).ToList();
        List<Trait> from = favoured.Count > 0 && (PlanetArchetypes.StableHash(hero.id + record.rank) & 1) == 0 ? favoured : pool;
        return from[Mathf.Abs(PlanetArchetypes.StableHash(hero.id + "#" + record.rank)) % from.Count].name;
    }
}
