using System.Collections.Generic;

public static class Strength
{
    public const float ShipyardPower = 150f;
    public const float BattleStationPower = 500f;
    public const float StargatePower = 4000f;
    public const float MinefieldPower = 150f;
    public const float DefaultShipPower = 100f;

    public static float Of(List<Ship> roster)
    {
        float total = 0f;
        if (roster == null) return total;

        foreach (Ship ship in roster)
        {
            if (ship != null)
            {
                total += ship.combatPower;
            }
        }
        return total;
    }

    // Individual ships (a hero's flagship counts for a little more than its class).
    public static float Of(List<ShipEntry> roster)
    {
        float total = 0f;
        if (roster == null) return total;
        foreach (ShipEntry ship in roster)
        {
            if (ship != null && ship.type != null) total += ship.combatPower;
        }
        return total;
    }

    public static float Of(GalacticFleet fleet)
    {
        return fleet != null ? Of(fleet.ships) : 0f;
    }

    public static float Defenses(Planet planet)
    {
        if (planet == null) return 0f;
        return Shipyards.Power(planet.ShipyardTier) + (planet.hasBattleStation ? BattleStationPower : 0f) + (planet.StargateActive ? StargatePower : 0f) + planet.minefieldLevel * MinefieldPower;
    }

    public static bool IsPlayer(Faction faction)
    {
        // In a skirmish the player flies whichever faction they picked.
        BattleContext context = BattleContext.Instance;
        if (context != null && context.isSkirmish) return faction != null && faction == context.skirmishPlayer;
        return faction != null && faction.isPlayerFaction;
    }
}
