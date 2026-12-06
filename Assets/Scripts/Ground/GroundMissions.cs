using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public enum GroundMission { Assault, Raid, Sabotage, Rescue, RescueCommander, Purge }

public static class GroundMissions
{
    public const int SabotageSquads = 2;
    public const float LastStandOdds = 2.5f;
    public const float LastStandTime = 420f;
    public const float RaidShare = 0.5f;
    public const float RescueHold = 45f;
    public const float PrisonHold = 30f;
    public const float RaidDefense = 0.85f;
    public const float SabotageDefense = 0.45f;
    public const float RescueDefense = 0.9f;

    public static readonly GroundMission[] Order =
    {
        GroundMission.Assault, GroundMission.Raid, GroundMission.Sabotage, GroundMission.Rescue, GroundMission.RescueCommander, GroundMission.Purge
    };

    public static string Name(GroundMission mission, bool capital) => mission switch
    {
        GroundMission.Assault => capital ? "Final Assault" : "Seize the Region",
        GroundMission.Raid => "Raid",
        GroundMission.Sabotage => "Sabotage",
        GroundMission.Rescue => "Free the Captives",
        GroundMission.RescueCommander => "Rescue the Commander",
        GroundMission.Purge => "Purge the Resistance",
        _ => mission.ToString()
    };

    public static string Brief(GroundMission mission, bool capital) => mission switch
    {
        GroundMission.Assault => capital ? "Destroy the planetary headquarters, wipe out the defenders, or hold every strategic point to take the capital and the planet." : "Wipe out the defenders or hold every strategic point to take the region. Its buildings are yours if they survive.",
        GroundMission.Raid => "Wreck at least half the structures, then pull every surviving squad back to the landing zone. The region stays theirs, but the damage stays too.",
        GroundMission.Sabotage => $"Land at most {SabotageSquads} infantry squads behind the lines and destroy one marked structure.",
        GroundMission.Rescue => $"Hold the labour camp for {RescueHold:0}s to break the captives out, then escort them to the landing zone.",
        GroundMission.RescueCommander => $"Hold the prison for {PrisonHold:0}s to free the commander, then get them to the landing zone alive.",
        GroundMission.Purge => "Avanti resistance cells are dug in across the region. Destroy every one of them.",
        _ => ""
    };

    public static bool Available(Planet planet, Sector target, Faction faction, GroundMission mission, out string reason)
    {
        reason = null;
        if (planet == null || target == null || faction == null) { reason = "Nothing to attack."; return false; }
        switch (mission)
        {
            case GroundMission.Assault:
                return GroundWar.CanAssault(planet, target, faction, out reason);
            case GroundMission.Raid:
            case GroundMission.Sabotage:
                if (target.owner == faction || target.owner == null) { reason = "Not an enemy region."; return false; }
                if (target.StructureCount == 0 || target.Wrecked) { reason = "Nothing left standing to wreck."; return false; }
                if (!Reachable(planet, target, faction, out reason)) return false;
                if (Commit(planet, target, faction, mission).Count == 0) { reason = mission == GroundMission.Sabotage ? "No infantry to send." : "No troops available."; return false; }
                return true;
            case GroundMission.Rescue:
                if (!GroundCampaign.IsHuman(faction)) { reason = "Only the Titans free captives."; return false; }
                if (!target.HasCaptives) { reason = "No captives held here."; return false; }
                if (target.owner == faction) { reason = "Already ours."; return false; }
                if (!Reachable(planet, target, faction, out reason)) return false;
                if (Commit(planet, target, faction, mission).Count == 0) { reason = "No troops available."; return false; }
                return true;
            case GroundMission.RescueCommander:
                GroundHeroDefinition hero = GroundHeroes.Find(target.captiveHero);
                if (hero == null || hero.avanti != faction.IsAvanti) { reason = "None of our commanders are held here."; return false; }
                if (target.owner == faction) { reason = "Already ours."; return false; }
                if (!Reachable(planet, target, faction, out reason)) return false;
                if (Commit(planet, target, faction, mission).Count == 0) { reason = "No troops available."; return false; }
                return true;
            case GroundMission.Purge:
                if (!GroundCampaign.IsHuman(faction)) { reason = "Only the Titans purge."; return false; }
                if (!target.HasAvanti && target.owner != null) { reason = "No Avanti left here."; return false; }
                if (target.owner != faction && target.owner != null) { reason = "Take the region first."; return false; }
                if (target.owner == null && !Reachable(planet, target, faction, out reason)) return false;
                if (Commit(planet, target, faction, mission).Count == 0) { reason = "No troops available."; return false; }
                return true;
        }
        return false;
    }

    private static bool Reachable(Planet planet, Sector target, Faction faction, out string reason)
    {
        reason = null;
        if (GroundWar.HoldsOrbit(planet, faction) || planet.Sectors.Any(s => s != target && s.owner == faction)) return true;
        reason = "Hold orbit to land troops.";
        return false;
    }

    public static List<GroundWar.Commitment> Commit(Planet planet, Sector target, Faction faction, GroundMission mission)
    {
        List<GroundWar.Commitment> committed = GroundWar.Gather(planet, target, faction);
        if (mission == GroundMission.Sabotage)
        {
            return committed.Where(c => c.army.Role == GroundRole.Infantry && !c.army.type.commander)
                .OrderByDescending(c => c.army.Power).Take(SabotageSquads).ToList();
        }
        if (mission == GroundMission.Purge && target.owner == faction)
        {
            foreach (ArmyEntry army in target.troops) committed.Insert(0, new GroundWar.Commitment { army = army, sector = target });
        }
        return committed;
    }

    public static List<ArmyEntry> Defenders(Planet planet, Sector target, GroundMission mission)
    {
        if (mission != GroundMission.Purge) return target.troops;
        List<ArmyEntry> cells = target.owner == null ? new List<ArmyEntry>(target.troops) : new List<ArmyEntry>();
        RegimentType partisans = GroundRoster.Partisans ?? GroundRoster.Militia(null);
        int count = 2 + Mathf.RoundToInt(target.avanti * 4f);
        for (int i = 0; i < count && partisans != null; i++)
            cells.Add(new ArmyEntry { type = partisans, armyName = $"Resistance Cell {i + 1}", strength = Mathf.Clamp(0.4f + target.avanti * 0.6f, 0.3f, 1f) });
        return cells;
    }

    public static bool IsLastStand(List<ArmyEntry> attackers, List<ArmyEntry> defenders) =>
        defenders.Count > 0 && ArmyEntry.PowerOf(attackers) >= ArmyEntry.PowerOf(defenders) * LastStandOdds;

    public static float Odds(Planet planet, Sector target, Faction faction, GroundMission mission)
    {
        if (mission == GroundMission.Assault) return GroundWar.Odds(planet, target, faction);
        List<ArmyEntry> attackers = Commit(planet, target, faction, mission).ConvertAll(c => c.army);
        List<ArmyEntry> defenders = Defenders(planet, target, mission);
        if (attackers.Count == 0) return 0f;
        float attack = ArmyEntry.PowerOf(attackers) * GroundWar.Modifier(planet, faction, false);
        float defense = ArmyEntry.PowerOf(defenders) * DefenseFactor(mission) * (target.owner != null ? GroundWar.Modifier(planet, target.owner, true, target) : 1f);
        return defense > 0f ? attack / defense : float.PositiveInfinity;
    }

    private static float DefenseFactor(GroundMission mission) => mission switch
    {
        GroundMission.Raid => RaidDefense,
        GroundMission.Sabotage => SabotageDefense,
        GroundMission.Rescue => RescueDefense,
        GroundMission.RescueCommander => RescueDefense,
        _ => 1f
    };

    public struct Option
    {
        public GroundMission mission;
        public int slot;
        public string label;
    }

    public static List<Option> Options(Planet planet, Sector region, Faction faction)
    {
        List<Option> options = new List<Option>();
        if (planet == null || region == null || faction == null) return options;
        foreach (GroundMission mission in Order)
        {
            if (!Available(planet, region, faction, mission, out _)) continue;
            if (mission == GroundMission.Sabotage)
            {
                foreach (int slot in region.Structures)
                {
                    if (region.IsRuined(slot)) continue;
                    options.Add(new Option { mission = mission, slot = slot, label = Label(mission, region, slot) });
                }
                continue;
            }
            options.Add(new Option { mission = mission, slot = -1, label = Label(mission, region, -1) });
        }
        return options;
    }

    public static string StructureName(Sector region, int slot) =>
        slot == GroundBuildings.HeadquartersIndex ? "Headquarters"
        : region != null && slot >= 0 && slot < region.slots.Count ? GroundBuildings.Name(region.slots[slot].kind) : "structure";

    public static string Label(GroundMission mission, Sector region, int slot) => mission switch
    {
        GroundMission.Assault => region.capital ? "Final assault on the capital" : $"Seize {region.name}",
        GroundMission.Raid => $"Raid {region.name}",
        GroundMission.Sabotage => $"Destroy the {StructureName(region, slot)}",
        GroundMission.Rescue => "Rescue human slaves",
        GroundMission.RescueCommander => GroundHeroes.Find(region.captiveHero) is GroundHeroDefinition hero ? $"Rescue {hero.name}" : "Rescue our commander",
        GroundMission.Purge => "Purge the Avanti resistance",
        _ => Name(mission, region.capital)
    };

    public static string Brief(GroundMission mission, Sector region, int slot) =>
        mission == GroundMission.Sabotage && slot >= 0
            ? $"Land at most {SabotageSquads} infantry squads behind the lines and destroy the {StructureName(region, slot)}."
            : Brief(mission, region.capital);

    public static GroundBattleReport AutoResolve(Planet planet, Sector target, Faction faction, GroundMission mission, int slot = -1)
    {
        if (mission == GroundMission.Assault) return GroundWar.Assault(planet, target, faction);
        if (!Available(planet, target, faction, mission, out _)) return null;

        List<GroundWar.Commitment> committed = Commit(planet, target, faction, mission);
        List<ArmyEntry> defenders = Defenders(planet, target, mission);
        float odds = Odds(planet, target, faction, mission) * Random.Range(0.8f, 1.2f);
        bool success = odds > 1f;
        float attackerLoss = Mathf.Clamp(0.5f / Mathf.Max(0.1f, odds), 0.1f, 0.9f) * (success ? 0.6f : 1f);
        float defenderLoss = Mathf.Clamp(0.4f * odds, 0.1f, 0.9f);
        foreach (GroundWar.Commitment c in committed) c.army.strength *= 1f - attackerLoss;
        foreach (ArmyEntry army in defenders) army.strength *= 1f - (mission == GroundMission.Purge && success ? 1f : defenderLoss);

        int ruined = 0;
        if (success && (mission == GroundMission.Raid || mission == GroundMission.Sabotage))
        {
            int wreck = mission == GroundMission.Sabotage ? 1 : Mathf.CeilToInt(target.StructureCount * RaidShare);
            foreach (int i in target.Structures.OrderBy(s => mission == GroundMission.Sabotage && s == slot ? -1f : Random.value))
            {
                if (wreck <= 0) break;
                if (target.IsRuined(i)) continue;
                ruined |= 1 << i;
                wreck--;
            }
        }

        GroundBattleReport report = NewReport(planet, target, faction, mission, committed, defenders, success);
        Conclude(planet, target, faction, mission, committed, ruined, report);
        return report;
    }

    public static GroundBattleReport NewReport(Planet planet, Sector target, Faction faction, GroundMission mission, List<GroundWar.Commitment> committed, List<ArmyEntry> defenders, bool success) => new GroundBattleReport
    {
        planet = planet,
        region = target.name,
        capital = target.capital,
        mission = mission,
        attacker = faction,
        defender = target.owner,
        regimentsCommitted = committed.Count,
        attackerPower = ArmyEntry.PowerOf(committed.Select(c => c.army)),
        defenderPower = ArmyEntry.PowerOf(defenders),
        attackerWon = success
    };

    public static void Conclude(Planet planet, Sector target, Faction attacker, GroundMission mission, List<GroundWar.Commitment> committed, int ruined, GroundBattleReport report)
    {
        target.ruinedMask |= ruined;
        if (mission == GroundMission.Assault)
        {
            GroundWar.Conclude(planet, target, attacker, committed, report);
            return;
        }

        int lost = 0;
        foreach (GroundWar.Commitment c in committed)
        {
            if (c.army.strength >= ArmyEntry.DestroyedBelow) continue;
            GroundWar.Release(c);
            lost++;
        }
        report.attackerRegimentsLost = lost;

        if (mission == GroundMission.Purge)
        {
            bool held = target.owner == attacker;
            if (report.attackerWon)
            {
                report.defenderRegimentsLost = target.owner == null ? target.troops.Count : 0;
                target.avanti = 0f;
                target.unrest = 0f;
                target.deporting = false;
                if (!held)
                {
                    target.troops.Clear();
                    foreach (GroundWar.Commitment c in committed)
                    {
                        if (c.army.strength < ArmyEntry.DestroyedBelow) continue;
                        GroundWar.Release(c);
                        target.troops.Add(c.army);
                    }
                    target.owner = attacker;
                }
                target.avanti = 0f;
            }
            else
            {
                if (target.owner == null) report.defenderRegimentsLost = target.troops.RemoveAll(a => a.strength < ArmyEntry.DestroyedBelow);
                target.avanti = Mathf.Max(0f, target.avanti - 0.15f);
                if (held && target.troops.Count == 0)
                {
                    target.owner = null;
                    RegimentType partisans = GroundRoster.Partisans;
                    if (partisans != null) target.troops.Add(ArmyEntry.New(partisans, 0.6f));
                }
            }
        }
        else
        {
            report.defenderRegimentsLost = target.troops.RemoveAll(a => a.strength < ArmyEntry.DestroyedBelow);
            if (report.attackerWon && mission == GroundMission.Rescue)
            {
                float freed = target.captives;
                target.captives = 0f;
                GroundCampaign.Rescued(attacker, freed);
                GroundCampaign.Liberate(planet, target, attacker, freed);
            }
            if (report.attackerWon && mission == GroundMission.RescueCommander) GroundHeroes.Free(planet, target, attacker);
        }

        GroundWar.Report(report);
    }
}
