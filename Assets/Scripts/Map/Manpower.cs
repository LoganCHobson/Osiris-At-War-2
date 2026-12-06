public static class Manpower
{
    public static int PerPlanet = 5;
    public static int PerCapitalShipyard = 40;
    public static int PerTransport = 1;

    public static int Cap(Faction faction)
    {
        if (faction == null) return 0;
        int cap = 0;
        foreach (Planet planet in Planet.All)
        {
            if (planet.owner != faction) continue;
            cap += PerPlanet;
            if (planet.hasCapitalShipyard) cap += PerCapitalShipyard;
        }
        return cap;
    }

    public static int Used(Faction faction)
    {
        if (faction == null) return 0;
        int used = 0;
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet == null || fleet.faction != faction) continue;
            foreach (ShipEntry entry in fleet.ships)
            {
                if (entry == null || entry.type == null) continue;
                used += entry.IsTransport ? PerTransport : entry.type.populationCost;
            }
        }
        foreach (Planet planet in Planet.All)
        {
            if (planet.owner != faction) continue;
            foreach (ShipBuildOrder order in planet.shipBuildQueue)
            {
                if (order.ship != null) used += order.ship.populationCost;
            }
        }
        return used;
    }

    public static int Free(Faction faction) => Cap(faction) - Used(faction);

    public static bool CanAfford(Faction faction, Ship ship)
    {
        return ship != null && ship.populationCost <= Free(faction);
    }
}
