using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Campaign-side heroes. When a campaign starts, each hero joins their faction aboard their flagship (in that
// faction's strongest fleet). While on the galactic map it keeps watch: a hero whose flagship is no longer
// in any fleet has fallen, and is gone for the rest of the campaign. Saved with the game.
public class HeroRoster : MonoBehaviour
{
    private const float CheckInterval = 2f;

    // Heroes who have joined the campaign, and those who have fallen (ids).
    public static readonly HashSet<string> joined = new HashSet<string>();
    public static readonly HashSet<string> fallen = new HashSet<string>();

    private float nextCheckAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "GalacticMap" || FindFirstObjectByType<HeroRoster>() != null) return;
        new GameObject("HeroRoster").AddComponent<HeroRoster>();
    }

    public static bool IsAlive(HeroDefinition hero) => hero != null && joined.Contains(hero.id) && !fallen.Contains(hero.id);

    public static void Clear()
    {
        joined.Clear();
        fallen.Clear();
    }

    public static (List<string> joined, List<string> fallen) Capture() => (new List<string>(joined), new List<string>(fallen));

    public static void Restore(List<string> joinedIds, List<string> fallenIds)
    {
        Clear();
        if (joinedIds != null) joined.UnionWith(joinedIds);
        if (fallenIds != null) fallen.UnionWith(fallenIds);
    }

    private void Update()
    {
        if (Time.time < nextCheckAt) return;
        nextCheckAt = Time.time + CheckInterval;

        // Give the map a moment to restore its fleets after a scene change before judging anyone.
        if (Time.timeSinceLevelLoad < 1f) return;

        PlaceNewHeroes();
        CheckForFallen();
    }

    private static void PlaceNewHeroes()
    {
        foreach (HeroDefinition hero in HeroDefinition.All)
        {
            if (!hero.auto || !Eras.Unlocked(hero) || joined.Contains(hero.id) || fallen.Contains(hero.id)) continue;
            Join(hero, null, null);
        }
    }

    public static bool Join(HeroDefinition hero, Planet at, List<string> escort)
    {
        if (hero == null || joined.Contains(hero.id) || fallen.Contains(hero.id)) return false;
        Ship type = SaveRegistry.FindShip(hero.shipClass);
        Faction faction = HeroProgress.FactionNamed(hero.factionName);
        GalacticFleet fleet = at != null && faction != null ? FleetAt(at, faction) : StrongestFleetOf(hero.factionName);
        if (type == null || fleet == null) return false;

        ShipEntry flagship = new ShipEntry { type = type, shipName = hero.flagshipName, hero = hero.id };
        ShipNames.Reserve(flagship.shipName);
        fleet.ships.Insert(0, flagship);
        AddShips(fleet, escort);
        joined.Add(hero.id);

        if (fleet.faction != null && Strength.IsPlayer(fleet.faction))
        {
            Toast.Show($"{hero.title} {hero.name} has joined your fleet aboard the {hero.flagshipName}");
        }
        return true;
    }

    public static void Reinforce(Faction faction, Planet at, List<string> ships)
    {
        if (faction == null || ships == null || ships.Count == 0) return;
        GalacticFleet fleet = at != null ? FleetAt(at, faction) : StrongestFleetOf(faction.factionName);
        if (fleet != null) AddShips(fleet, ships);
    }

    private static void AddShips(GalacticFleet fleet, List<string> ships)
    {
        if (ships == null) return;
        foreach (string id in ships)
        {
            Ship type = SaveRegistry.FindShip(id);
            if (type != null) fleet.ships.Add(ShipEntry.New(type, fleet.faction));
        }
    }

    private static GalacticFleet FleetAt(Planet planet, Faction faction)
    {
        foreach (GalacticFleet existing in GalacticFleet.All)
        {
            if (existing != null && existing.faction == faction && existing.IsPresentAt(planet) && !existing.IsTraveling) return existing;
        }
        if (planet.owner == faction && FleetPanel.Instance != null)
        {
            for (int slot = 0; slot < Planet.FleetSlotCount; slot++)
            {
                if (planet.GetFleetInSlot(slot) != null) continue;
                GalacticFleet created = FleetPanel.Instance.CreateFleetInSlot(planet, slot);
                if (created == null) break;
                created.faction = faction;
                return created;
            }
        }
        return StrongestFleetOf(faction.factionName);
    }

    private static GalacticFleet StrongestFleetOf(string factionName)
    {
        GalacticFleet best = null;
        float bestPower = -1f;
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet == null || fleet.faction == null || fleet.faction.factionName != factionName || fleet.ships.Count == 0) continue;
            float power = Strength.Of(fleet);
            if (power > bestPower)
            {
                bestPower = power;
                best = fleet;
            }
        }
        return best;
    }

    private static void CheckForFallen()
    {
        if (BattleContext.Instance != null && BattleContext.Instance.hasPendingBattle) return; // Mid-battle hand-off.

        HashSet<string> present = new HashSet<string>();
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet == null) continue;
            foreach (ShipEntry ship in fleet.ships)
            {
                if (ship != null && ship.IsHero) present.Add(ship.hero);
            }
        }

        List<HeroDefinition> successors = new List<HeroDefinition>();
        foreach (string id in joined)
        {
            if (fallen.Contains(id) || present.Contains(id)) continue;

            fallen.Add(id);
            HeroDefinition hero = HeroDefinition.Find(id);
            if (hero == null) continue;
            EraEvents.HeroFell(hero);
            successors.Add(hero);

            bool ours = hero.factionName == PlayerFactionName();
            Toast.Show(ours
                ? $"{hero.title} {hero.name} has fallen with the {hero.flagshipName}"
                : $"Enemy {hero.title.ToLowerInvariant()} {hero.name} has been killed - the {hero.flagshipName} is destroyed");
        }

        foreach (HeroDefinition hero in successors)
        {
            HeroDefinition heir = HeroDefinition.Find(hero.successor);
            if (heir != null && Join(heir, null, null) && !Strength.IsPlayer(HeroProgress.FactionNamed(heir.factionName)))
                Toast.Show($"{heir.title} {heir.name} takes command for the {heir.factionName} aboard the {heir.flagshipName}");
        }
    }

    private static string PlayerFactionName()
    {
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet != null && fleet.faction != null && fleet.faction.isPlayerFaction) return fleet.faction.factionName;
        }
        foreach (Planet planet in Planet.All)
        {
            if (planet != null && planet.owner != null && planet.owner.isPlayerFaction) return planet.owner.factionName;
        }
        return null;
    }
}
