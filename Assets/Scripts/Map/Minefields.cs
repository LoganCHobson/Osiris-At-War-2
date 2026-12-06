using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class Minefields
{
    public const float KillChancePerLevel = 0.0015f;
    public const float SweepChancePerScreen = 0.0025f;
    public const float SweptKillFactor = 0.5f;

    public static void Tick(float deltaTime)
    {
        foreach (Planet planet in Planet.All.ToArray())
        {
            if (planet == null || planet.minefieldLevel <= 0 || planet.owner == null) continue;
            foreach (GalacticFleet fleet in GalacticFleet.All.ToArray())
            {
                if (fleet == null || fleet.faction == null || fleet.faction == planet.owner || fleet.AwaitingBattle || !fleet.IsPresentAt(planet)) continue;
                int screens = fleet.ships.Count(s => s != null && s.type != null && s.type.fleetRole == FleetRole.Screen);
                if (screens > 0 && Random.value < 1f - Mathf.Pow(1f - SweepChancePerScreen * screens, deltaTime))
                {
                    planet.minefieldLevel--;
                    if (Strength.IsPlayer(planet.owner)) Toast.Show($"Enemy escorts are sweeping the minefield at {planet.planetName}.");
                    else if (Strength.IsPlayer(fleet.faction)) Toast.Show($"Our escorts swept part of the minefield at {planet.planetName}.");
                    if (planet.minefieldLevel <= 0) break;
                }
                float perSecond = KillChancePerLevel * planet.minefieldLevel * (screens > 0 ? SweptKillFactor : 1f);
                if (Random.value >= 1f - Mathf.Pow(1f - perSecond, deltaTime)) continue;
                List<ShipEntry> exposed = fleet.ships.Where(GroundCampaign.IsSmall).ToList();
                if (exposed.Count == 0) continue;
                ShipEntry victim = exposed[Random.Range(0, exposed.Count)];
                string label = victim.IsTransport ? victim.army.armyName : victim.shipName;
                fleet.RemoveShip(victim);
                if (fleet != null && fleet.ships.Count > 0) fleet.EnsureValidLead();
                if (Strength.IsPlayer(fleet.faction)) Toast.Show($"{label} struck a mine at {planet.planetName}.");
                else if (Strength.IsPlayer(planet.owner)) Toast.Show($"Our mines at {planet.planetName} destroyed the enemy {label}.");
            }
        }
    }
}
