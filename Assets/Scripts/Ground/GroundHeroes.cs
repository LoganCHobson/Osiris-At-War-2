using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class GroundHeroDefinition
{
    public string id;
    public string name;
    public string title;
    public bool avanti;
    public float auraDamage = 0.15f;
    public float auraMorale = 0.25f;
    public float auraRadius = 18f;
    public string biography;

    public string FullName => $"{title} {name}";
}

public static class GroundHeroes
{
    public const float CaptureChance = 0.5f;
    public const float WoundedStrength = 0.25f;

    public static readonly List<GroundHeroDefinition> All = new List<GroundHeroDefinition>
    {
        new GroundHeroDefinition { id = "voss", name = "Mara Voss", title = "Colonel", avanti = false, auraDamage = 0.15f, auraMorale = 0.3f,
            biography = "Came through the Orion stargate with the first colony wave and has fought for every metre of Osiris since." },
        new GroundHeroDefinition { id = "kade", name = "Elias Kade", title = "Major", avanti = false, auraDamage = 0.2f, auraMorale = 0.2f,
            biography = "Urban-assault specialist. He clears Avanti cities block by block, and his men trust him to bring them home." },
        new GroundHeroDefinition { id = "okafor", name = "Ruth Okafor", title = "General", avanti = false, auraDamage = 0.12f, auraMorale = 0.4f, auraRadius = 24f,
            biography = "Ran the rescue of the Telos labour camps. She never leaves captives behind." },
        new GroundHeroDefinition { id = "kaereth", name = "Sen Kaereth", title = "Warlord", avanti = true, auraDamage = 0.2f, auraMorale = 0.3f,
            biography = "Swore he would die before yielding a single world to the Titans of Osiris." },
        new GroundHeroDefinition { id = "ishvar", name = "Ishvar Tal", title = "Blade-Captain", avanti = true, auraDamage = 0.25f, auraMorale = 0.15f,
            biography = "Leads the hover-lancers from the front. Has never been seen to retreat." },
        new GroundHeroDefinition { id = "rho", name = "Tamsin Rho", title = "Oathkeeper", avanti = true, auraDamage = 0.12f, auraMorale = 0.45f, auraRadius = 24f,
            biography = "Keeper of the war oaths. Avanti fight to the last within earshot of her." },
    };

    private static readonly HashSet<string> fallen = new HashSet<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => fallen.Clear();

    public static GroundHeroDefinition Find(string id) => string.IsNullOrEmpty(id) ? null : All.Find(h => h.id == id);

    public static List<string> Fallen() => fallen.ToList();

    public static void Restore(List<string> saved)
    {
        fallen.Clear();
        if (saved != null) foreach (string id in saved) fallen.Add(id);
    }

    public static bool IsFallen(string id) => fallen.Contains(id);

    public static IEnumerable<ArmyEntry> Deployed()
    {
        foreach (Planet planet in Planet.All)
        {
            foreach (Sector sector in planet.Sectors)
                foreach (ArmyEntry army in sector.troops)
                    if (army.IsHero) yield return army;
            foreach (RegimentOrder order in planet.regimentQueue)
                if (order != null && !string.IsNullOrEmpty(order.hero)) yield return new ArmyEntry { hero = order.hero };
        }
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet == null) continue;
            foreach (ShipEntry ship in fleet.ships)
                if (ship != null && ship.IsTransport && ship.army.IsHero) yield return ship.army;
        }
    }

    public static bool InPlay(string id)
    {
        if (Deployed().Any(a => a.hero == id)) return true;
        return Planet.All.Any(p => p.Sectors.Any(s => s.captiveHero == id));
    }

    public static GroundHeroDefinition NextFor(Faction faction)
    {
        if (faction == null) return null;
        return All.FirstOrDefault(h => h.avanti == faction.IsAvanti && !IsFallen(h.id) && !InPlay(h.id));
    }

    public static ArmyEntry Raise(GroundHeroDefinition hero, float strength = 1f)
    {
        RegimentType type = GroundRoster.Commander(hero.avanti);
        if (type == null) return null;
        return new ArmyEntry { type = type, armyName = hero.FullName, strength = strength, hero = hero.id };
    }

    public static void Free(Planet planet, Sector sector, Faction rescuer)
    {
        GroundHeroDefinition hero = Find(sector.captiveHero);
        sector.captiveHero = null;
        if (hero == null) return;
        ArmyEntry army = Raise(hero, WoundedStrength);
        if (army == null) return;
        Sector home = sector.owner == rescuer ? sector : planet.Sectors.FirstOrDefault(s => s.owner == rescuer);
        if (home != null) home.troops.Add(army);
        else
        {
            GalacticFleet fleet = GroundWar.FleetsInOrbit(planet, rescuer).FirstOrDefault();
            Ship transport = GroundRoster.Transport(rescuer);
            if (fleet != null && transport != null) fleet.ships.Add(ShipEntry.Transport(transport, army));
        }
        if (Strength.IsPlayer(rescuer)) Toast.Show($"{hero.FullName} has been rescued on {planet.planetName}.");
    }

    public static void Downed(Planet planet, Sector holder, Faction captor, ArmyEntry army, bool sideWon)
    {
        GroundHeroDefinition hero = Find(army.hero);
        if (hero == null || IsFallen(hero.id) || Planet.All.Any(p => p.Sectors.Any(s => s.captiveHero == hero.id))) return;
        if (sideWon)
        {
            army.strength = WoundedStrength;
            return;
        }
        army.strength = 0f;
        if (holder != null && captor != null && captor.IsAvanti != hero.avanti && Random.value < CaptureChance && !holder.HasCaptiveHero)
        {
            holder.captiveHero = hero.id;
            Toast.Show(hero.avanti ? $"{hero.FullName} has been taken prisoner on {planet.planetName}." : $"{hero.FullName} has been captured by the Avanti on {planet.planetName}. Mount a rescue.");
            return;
        }
        fallen.Add(hero.id);
        Toast.Show($"{hero.FullName} has fallen on {planet.planetName}.");
    }
}
