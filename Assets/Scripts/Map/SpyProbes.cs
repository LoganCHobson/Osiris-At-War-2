using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Spy probes: small unmanned scouts, built at a shipyard and flown along the hyperlanes to any planet,
// where they park in the planet's own spot (below the planet, inside the fleet ring - the spot ground units
// will use later). They never fight, never start a battle and pass through enemy systems untouched.
//
// Parked over a planet, a probe shows its owner everything about it: the planet and its neighbours as if
// a fleet sat there (GalacticVisibility), and the build queue in the planet panel (PlanetBuildPanel). The
// enemy never knows: other factions' probes are never drawn and nothing in the game reacts to them. Once a
// probe first parks over a planet that isn't its owner's, its clock starts; when it runs out the probe
// goes dark and is gone.
//
// The probes and their build orders are plain data in GalacticState, so they survive battles (scene loads)
// and go into saves; SpyProbeLayer draws and flies them on the galactic map.
public static class SpyProbes
{
    public const int Cost = 150;
    public const float BuildTime = 30f;         // galactic seconds
    public const float Lifetime = 240f;         // galactic seconds, from first parking over someone else's planet
    public const float SpeedMultiplier = 2.5f;  // times a fleet's travel speed

    [System.Serializable]
    public class Probe
    {
        public string faction;                          // SaveRegistry.Id
        public string planet;                           // where it is parked, or the last planet it passed
        public List<string> route = new List<string>(); // planets still to reach, in order
        public float x, y, z;                           // position on the map
        public float lifeLeft = -1f;                    // < 0: not yet started

        public bool Parked => route.Count == 0;
        public Vector3 Position { get => new Vector3(x, y, z); set { x = value.x; y = value.y; z = value.z; } }
    }

    [System.Serializable]
    public class Order
    {
        public string faction;
        public string planet;
        public float remaining;
    }

    public static List<Probe> All => GalacticState.Instance != null ? GalacticState.Instance.probes : Empty;
    public static List<Order> Orders => GalacticState.Instance != null ? GalacticState.Instance.probeOrders : EmptyOrders;
    private static readonly List<Probe> Empty = new List<Probe>();
    private static readonly List<Order> EmptyOrders = new List<Order>();

    public static Faction Player => SaveRegistry.Factions.FirstOrDefault(f => f != null && f.isPlayerFaction);

    // A probe of this faction parked over this planet.
    public static bool Watching(Faction viewer, Planet planet)
    {
        if (viewer == null || planet == null) return false;
        string id = SaveRegistry.Id(viewer);
        return All.Exists(p => p.faction == id && p.Parked && p.planet == planet.planetName);
    }

    public static IEnumerable<string> WatchedPlanets(Faction viewer)
    {
        string id = SaveRegistry.Id(viewer);
        return All.Where(p => p.faction == id && p.Parked).Select(p => p.planet);
    }

    // ---- building ----

    public static string WhyNot(Planet planet)
    {
        if (planet == null || planet.owner == null || !planet.owner.isPlayerFaction) return "Not your planet";
        if (!planet.hasCapitalShipyard) return "Needs a shipyard";
        if (GalacticState.Instance == null || GalacticState.Instance.GetCurrency(planet.owner) < Cost) return "Not enough credits";
        return null;
    }

    public static bool Queue(Planet planet)
    {
        if (WhyNot(planet) != null || !GalacticState.Instance.TrySpend(planet.owner, Cost)) return false;
        Enqueue(planet);
        return true;
    }

    // An order already paid for (the AI's economy pays as it chooses).
    public static void Enqueue(Planet planet)
    {
        Orders.Add(new Order { faction = SaveRegistry.Id(planet.owner), planet = planet.planetName, remaining = BuildTime });
    }

    public static int CountFor(Faction faction)
    {
        string id = SaveRegistry.Id(faction);
        return All.Count(p => p.faction == id) + Orders.Count(o => o.faction == id);
    }

    public static Planet PlanetNamed(string name) => name == null ? null : Planet.All.Find(p => p != null && p.planetName == name);

    // Sends a parked probe along the hyperlanes to this planet's spot. False if there's no route.
    public static bool Send(Probe probe, Planet target)
    {
        if (probe == null || target == null || !probe.Parked) return false;
        Planet from = PlanetNamed(probe.planet);
        if (from == null || from == target) return false;
        List<Planet> route = GalacticPathfinder.FindPath(from, target, SaveRegistry.FindFaction(probe.faction));
        if (route.Count < 2) return false;
        probe.route = route.Skip(1).Select(p => p.planetName).ToList();
        return true;
    }

    // Seconds until the next probe at this planet is ready, or -1 if none is being built.
    public static float BuildingAt(Planet planet)
    {
        float best = -1f;
        foreach (Order order in Orders)
        {
            if (order.planet == planet.planetName && (best < 0f || order.remaining < best)) best = order.remaining;
        }
        return best;
    }

    public static int QueuedAt(Planet planet) => Orders.Count(o => o.planet == planet.planetName);
}
