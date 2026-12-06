using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public enum GroundBuildingKind { None, Barracks, VehicleFactory, ArtilleryFoundry, CommandAcademy, MunitionsPlant, DefenseBattery, Spaceport, Airfield }

[System.Serializable]
public class GroundBuilding
{
    public GroundBuildingKind kind;
    public float progress;

    public bool Empty => kind == GroundBuildingKind.None;
    public bool Complete => kind != GroundBuildingKind.None && progress >= 1f;
    public bool UnderConstruction => kind != GroundBuildingKind.None && progress < 1f;

    public GroundBuilding Copy() => new GroundBuilding { kind = kind, progress = progress };
}

public static class GroundBuildings
{
    public const int HeadquartersIndex = 7;
    public const int CapitalSlots = 3;
    public const int RegionSlots = 2;
    public const float DemolishRefund = 0.5f;

    public static readonly GroundBuildingKind[] Buildable =
    {
        GroundBuildingKind.Barracks, GroundBuildingKind.VehicleFactory, GroundBuildingKind.ArtilleryFoundry, GroundBuildingKind.CommandAcademy,
        GroundBuildingKind.MunitionsPlant, GroundBuildingKind.DefenseBattery, GroundBuildingKind.Spaceport, GroundBuildingKind.Airfield
    };

    public const float AirfieldBuildSpeed = 1.5f;

    public static bool StrikeCraftRole(Ship ship) => ship != null &&
        (ship.fleetRole == FleetRole.Carrier || ship.fleetRole == FleetRole.Fighter || ship.fleetRole == FleetRole.Interceptor || ship.fleetRole == FleetRole.Bomber);

    public static float ShipBuildSpeed(Planet planet, Ship ship) =>
        planet != null && planet.owner != null && StrikeCraftRole(ship) && Has(planet, planet.owner, GroundBuildingKind.Airfield) ? AirfieldBuildSpeed : 1f;

    public static string Name(GroundBuildingKind kind) => kind switch
    {
        GroundBuildingKind.Barracks => "Barracks",
        GroundBuildingKind.VehicleFactory => "Vehicle Factory",
        GroundBuildingKind.ArtilleryFoundry => "Artillery Foundry",
        GroundBuildingKind.CommandAcademy => "Command Academy",
        GroundBuildingKind.MunitionsPlant => "Munitions Plant",
        GroundBuildingKind.DefenseBattery => "Defence Battery",
        GroundBuildingKind.Spaceport => "Spaceport",
        GroundBuildingKind.Airfield => "Airfield",
        _ => "Empty slot"
    };

    public static int Cost(GroundBuildingKind kind) => kind switch
    {
        GroundBuildingKind.Barracks => 120,
        GroundBuildingKind.VehicleFactory => 240,
        GroundBuildingKind.ArtilleryFoundry => 180,
        GroundBuildingKind.CommandAcademy => 280,
        GroundBuildingKind.MunitionsPlant => 200,
        GroundBuildingKind.DefenseBattery => 320,
        GroundBuildingKind.Spaceport => 160,
        GroundBuildingKind.Airfield => 220,
        _ => 0
    };

    public static float BuildTime(GroundBuildingKind kind) => kind switch
    {
        GroundBuildingKind.Barracks => 40f,
        GroundBuildingKind.VehicleFactory => 65f,
        GroundBuildingKind.ArtilleryFoundry => 55f,
        GroundBuildingKind.CommandAcademy => 75f,
        GroundBuildingKind.MunitionsPlant => 55f,
        GroundBuildingKind.DefenseBattery => 80f,
        GroundBuildingKind.Spaceport => 45f,
        GroundBuildingKind.Airfield => 60f,
        _ => 1f
    };

    public static string Effect(GroundBuildingKind kind) => kind switch
    {
        GroundBuildingKind.Barracks => "Trains infantry.",
        GroundBuildingKind.VehicleFactory => "Trains armour, hover tanks, carriers and walkers.",
        GroundBuildingKind.ArtilleryFoundry => "Trains artillery.",
        GroundBuildingKind.CommandAcademy => "Trains named commanders.",
        GroundBuildingKind.MunitionsPlant => $"Our troops on this planet fight {GroundWar.MunitionsBonus * 100f:0}% harder and recover twice as fast.",
        GroundBuildingKind.DefenseBattery => $"Defenders fight {GroundWar.BatteryDefenseBonus * 100f:0}% harder, denies enemy orbital support, picks off small ships in hostile orbit and fires in space battles.",
        GroundBuildingKind.Spaceport => $"We land {GroundWar.SpaceportLandingBonus} more regiments per battle here.",
        GroundBuildingKind.Airfield => $"Carriers and strike craft from this world's shipyard build {(AirfieldBuildSpeed - 1f) * 100f:0}% faster. Our troops here can call in bombing runs, even without ships overhead.",
        _ => ""
    };

    public static ObjectiveKind Objective(GroundBuildingKind kind) => kind switch
    {
        GroundBuildingKind.Barracks => ObjectiveKind.Barracks,
        GroundBuildingKind.CommandAcademy => ObjectiveKind.Barracks,
        GroundBuildingKind.DefenseBattery => ObjectiveKind.Gun,
        GroundBuildingKind.Spaceport => ObjectiveKind.Crane,
        GroundBuildingKind.Airfield => ObjectiveKind.Airfield,
        _ => ObjectiveKind.Factory
    };

    public static GroundBuildingKind TrainedAt(RegimentType type)
    {
        if (type == null) return GroundBuildingKind.None;
        if (type.commander) return GroundBuildingKind.CommandAcademy;
        return type.role switch
        {
            GroundRole.Armor => GroundBuildingKind.VehicleFactory,
            GroundRole.Artillery => GroundBuildingKind.ArtilleryFoundry,
            _ => GroundBuildingKind.Barracks
        };
    }

    public static bool Working(Sector sector, int slot) =>
        sector != null && slot >= 0 && slot < sector.slots.Count && sector.slots[slot].Complete && !sector.IsRuined(slot);

    public static IEnumerable<(Sector sector, int slot)> All(Planet planet, GroundBuildingKind kind)
    {
        if (planet == null) yield break;
        foreach (Sector sector in planet.Sectors)
        {
            for (int i = 0; i < sector.slots.Count; i++)
            {
                if (sector.slots[i].kind == kind) yield return (sector, i);
            }
        }
    }

    public static Sector WorkingSector(Planet planet, Faction faction, GroundBuildingKind kind)
    {
        if (faction == null) return null;
        foreach ((Sector sector, int slot) in All(planet, kind))
        {
            if (sector.owner == faction && Working(sector, slot)) return sector;
        }
        return null;
    }

    public static bool Has(Planet planet, Faction faction, GroundBuildingKind kind) => WorkingSector(planet, faction, kind) != null;

    public static bool HasAny(Planet planet, GroundBuildingKind kind, out Faction holder)
    {
        holder = null;
        foreach ((Sector sector, int slot) in All(planet, kind))
        {
            if (sector.owner != null && Working(sector, slot))
            {
                holder = sector.owner;
                return true;
            }
        }
        return false;
    }

    public static bool CanBuild(Planet planet, Sector sector, int slot, GroundBuildingKind kind, Faction faction, out string reason)
    {
        reason = null;
        if (planet == null || sector == null || faction == null) { reason = "Nowhere to build."; return false; }
        if (sector.owner != faction) { reason = "We do not hold this region."; return false; }
        if (slot < 0 || slot >= sector.slots.Count) { reason = "No such slot."; return false; }
        if (!sector.slots[slot].Empty) { reason = "That slot is taken."; return false; }
        if (kind == GroundBuildingKind.None) { reason = "Pick a building."; return false; }
        string blocked = GroundCampaign.ConstructionBlockedReason(planet);
        if (blocked != null) { reason = blocked + "."; return false; }
        Faction orbit = GroundWar.OrbitHolder(planet);
        if (orbit != null && orbit != faction) { reason = "The enemy holds orbit."; return false; }
        if (GalacticState.Instance == null || GalacticState.Instance.GetCurrency(faction) < Cost(kind)) { reason = "Not enough credits."; return false; }
        return true;
    }

    public static bool Build(Planet planet, Sector sector, int slot, GroundBuildingKind kind, Faction faction, out string reason)
    {
        if (!CanBuild(planet, sector, slot, kind, faction, out reason)) return false;
        if (!GalacticState.Instance.TrySpend(faction, Cost(kind))) { reason = "Not enough credits."; return false; }
        sector.slots[slot] = new GroundBuilding { kind = kind, progress = 0f };
        sector.SetRuined(slot, false);
        return true;
    }

    public static void Demolish(Planet planet, Sector sector, int slot, Faction faction)
    {
        if (sector == null || sector.owner != faction || slot < 0 || slot >= sector.slots.Count || sector.slots[slot].Empty) return;
        GroundBuilding building = sector.slots[slot];
        int refund = Mathf.RoundToInt(Cost(building.kind) * (building.Complete ? DemolishRefund : 1f - building.progress * 0.5f));
        GalacticState.Instance?.AddCurrency(faction, refund);
        sector.slots[slot] = new GroundBuilding();
        sector.SetRuined(slot, false);
    }

    public static void Tick(float deltaTime)
    {
        foreach (Planet planet in Planet.All)
        {
            if (planet == null || planet.Sectors.Count == 0) continue;
            bool blocked = GroundCampaign.ConstructionBlocked(planet);
            Faction orbit = GroundWar.OrbitHolder(planet);
            foreach (Sector sector in planet.Sectors)
            {
                if (sector.owner == null || blocked || (orbit != null && orbit != sector.owner)) continue;
                for (int i = 0; i < sector.slots.Count; i++)
                {
                    GroundBuilding building = sector.slots[i];
                    if (!building.UnderConstruction) continue;
                    building.progress = Mathf.Min(1f, building.progress + deltaTime / BuildTime(building.kind));
                    if (building.Complete && Strength.IsPlayer(sector.owner))
                        Toast.Show($"{Name(building.kind)} completed in {sector.name} on {planet.planetName}.");
                }
            }
        }
    }

    public static void OnRegionTaken(Sector sector)
    {
        for (int i = sector.slots.Count - 1; i >= 0; i--)
        {
            if (sector.slots[i].UnderConstruction) sector.slots[i] = new GroundBuilding();
        }
    }

    public static int Score(Planet planet, Faction faction) =>
        planet.Sectors.Where(s => s.owner == faction).Sum(s => s.slots.Count(b => b.Complete));
}
