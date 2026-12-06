using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public partial class FactionBrain
{
    public const float AttackHistoryScale = 5f;
    public const float AttackPowerScale = 5000f;

    public readonly Dictionary<Faction, Dictionary<FleetRole, float>> enemyMemory = new Dictionary<Faction, Dictionary<FleetRole, float>>();
    private readonly Dictionary<Planet, (int count, float power)> attackHistory = new Dictionary<Planet, (int, float)>();

    private void RememberComposition(GalacticFleet fleet)
    {
        if (fleet == null || fleet.faction == null || fleet.faction == faction) return;
        if (!enemyMemory.TryGetValue(fleet.faction, out Dictionary<FleetRole, float> mix))
        {
            enemyMemory[fleet.faction] = mix = new Dictionary<FleetRole, float>();
        }
        foreach (ShipEntry entry in fleet.ships)
        {
            Ship ship = entry;
            if (ship == null) continue;
            mix.TryGetValue(ship.fleetRole, out float seen);
            mix[ship.fleetRole] = seen + ship.combatPower;
        }
    }

    private void DecayMemory(float decay)
    {
        foreach (Dictionary<FleetRole, float> mix in enemyMemory.Values)
        {
            foreach (FleetRole role in mix.Keys.ToList()) mix[role] *= decay;
        }
    }

    private void NoteAttack(BattleReport report)
    {
        if (report == null || report.planet == null || report.defender != faction) return;
        attackHistory.TryGetValue(report.planet, out (int count, float power) seen);
        attackHistory[report.planet] = (seen.count + 1, seen.power + report.attackerLosses + report.defenderLosses);
    }

    private (int count, float power) AttacksOn(Planet planet) =>
        planet != null && attackHistory.TryGetValue(planet, out (int count, float power) seen) ? seen : (0, 0f);

    private Faction MainThreat()
    {
        if (PrimaryThreat != null && enemyMemory.ContainsKey(PrimaryThreat)) return PrimaryThreat;
        Faction best = null;
        float bestPower = 0f;
        foreach (KeyValuePair<Faction, Dictionary<FleetRole, float>> entry in enemyMemory)
        {
            float power = entry.Value.Values.Sum();
            if (power > bestPower)
            {
                bestPower = power;
                best = entry.Key;
            }
        }
        return best;
    }

    private Dictionary<FleetRole, float> MemoryOf(Faction enemy) =>
        enemy != null && enemyMemory.TryGetValue(enemy, out Dictionary<FleetRole, float> mix) ? mix : null;

    private static double MixShare(Dictionary<FleetRole, float> mix, FleetRole role)
    {
        if (mix == null) return 0.0;
        float total = mix.Values.Sum();
        return total > 0f && mix.TryGetValue(role, out float power) ? power / total : 0.0;
    }

    private static double CounterAgainst(FleetRole role, Dictionary<FleetRole, float> mix)
    {
        if (mix == null || mix.Values.Sum() <= 0f) return 0.0;
        double offence = 0.0, exposure = 0.0;
        foreach (FleetRole enemy in StrategistRoles)
        {
            double share = MixShare(mix, enemy);
            offence += share * AutoResolver.Effectiveness(role, enemy);
            exposure += share * AutoResolver.Effectiveness(enemy, role);
        }
        return Math.Max(-2.0, Math.Min(2.0, Math.Log((offence + 0.05) / (exposure + 0.05))));
    }

    private static HeroDefinition HeroAboard(GalacticFleet fleet)
    {
        if (fleet == null) return null;
        foreach (ShipEntry entry in fleet.ships)
        {
            if (entry != null && !string.IsNullOrEmpty(entry.hero)) return HeroDefinition.Find(entry.hero);
        }
        return null;
    }

    private static bool Detachable(ShipEntry entry) => entry != null && entry.type != null && !entry.IsTransport && string.IsNullOrEmpty(entry.hero);

    private static List<ShipEntry> DetachPick(GalacticFleet fleet, GAPreset preset)
    {
        List<ShipEntry> pool = fleet != null ? fleet.ships.Where(Detachable).ToList() : new List<ShipEntry>();
        switch (preset)
        {
            case GAPreset.Raiders:
                return pool.Where(s => s.type.fleetRole == FleetRole.Screen).ToList();
            case GAPreset.Craft:
                return pool.Where(s => s.type.fleetRole == FleetRole.Carrier || s.type.fleetRole == FleetRole.Fighter || s.type.fleetRole == FleetRole.Interceptor || s.type.fleetRole == FleetRole.Bomber).ToList();
            case GAPreset.Line:
                return pool.Where(s => s.type.fleetRole == FleetRole.Line).ToList();
            default:
                int count = pool.Count / 2;
                return pool.Skip(pool.Count - count).ToList();
        }
    }

    private GalacticFleet SplitShips(GalacticFleet source, List<ShipEntry> ships)
    {
        Planet planet = source != null ? source.currentPlanet : null;
        if (planet == null || FleetPanel.Instance == null || ships == null || ships.Count == 0 || ships.Count >= source.ships.Count) return null;
        int slot = planet.FindFreeSlot();
        if (slot < 0) return null;
        GalacticFleet split = FleetPanel.Instance.CreateFleetInSlot(planet, slot);
        if (split == null) return null;
        split.faction = faction;
        foreach (ShipEntry entry in ships)
        {
            if (source.ships.Count > 1 && source.ships.Contains(entry)) source.TransferShipTo(entry, split);
        }
        return split;
    }

    private bool TransferHero(GalacticFleet from, GalacticFleet into)
    {
        if (from == null || into == null || into.ships.Count == 0) return false;
        ShipEntry flagship = from.ships.FirstOrDefault(s => s != null && !string.IsNullOrEmpty(s.hero));
        if (flagship == null) return false;
        if (from.CanReorganizeWith(into))
        {
            from.TransferShipTo(flagship, into);
            return true;
        }
        if (from.ships.Count == 1)
        {
            if (!Send(from, into.currentPlanet, OrderKind.Rally)) return false;
            gaPendingMerge[from.gameObject.name] = (into.gameObject.name, now);
            return true;
        }
        GalacticFleet courier = SplitShips(from, new List<ShipEntry> { flagship });
        if (courier == null || !Send(courier, into.currentPlanet, OrderKind.Rally)) return false;
        gaPendingMerge[courier.gameObject.name] = (into.gameObject.name, now);
        return true;
    }

    private static double CounterAgainst(IEnumerable<ShipEntry> ships, Dictionary<FleetRole, float> mix)
    {
        double total = 0.0, score = 0.0;
        foreach (ShipEntry entry in ships)
        {
            Ship ship = entry;
            if (ship == null) continue;
            total += ship.combatPower;
            score += ship.combatPower * CounterAgainst(ship.fleetRole, mix);
        }
        return total > 0.0 ? score / total : 0.0;
    }
}
