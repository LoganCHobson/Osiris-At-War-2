using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class GroundBattleReport
{
    public Planet planet;
    public string region;
    public bool capital;
    public GroundMission mission;
    public Faction attacker;
    public Faction defender;
    public bool attackerWon;
    public bool planetCaptured;
    public int regimentsCommitted;
    public int attackerRegimentsLost;
    public int defenderRegimentsLost;
    public float attackerPower;
    public float defenderPower;

    public string Mission => GroundMissions.Name(mission, capital);

    public string Summary(Faction viewer)
    {
        string place = planet != null ? planet.planetName : "?";
        string sector = region;
        bool ours = viewer != null && viewer == attacker;
        bool theirs = viewer != null && viewer == defender;
        if (mission != GroundMission.Assault)
        {
            string at = $"{Mission} on {place} ({sector})";
            if (attackerWon) return ours ? $"{at}: success." : theirs ? $"{place}: enemy {Mission.ToLowerInvariant()} succeeded at the {sector}." : $"{Name(attacker)}: {at} succeeded.";
            return ours ? $"{at}: failed." : theirs ? $"{place}: we beat off an enemy {Mission.ToLowerInvariant()} at the {sector}." : $"{Name(attacker)}: {at} failed.";
        }
        if (attackerWon)
        {
            if (planetCaptured) return ours ? $"{place} has fallen to your forces." : theirs ? $"{place} has fallen to {Name(attacker)}." : $"{place} fell to {Name(attacker)}.";
            return ours ? $"{Mission} at {place}: the {sector} is yours." : theirs ? $"{place}: we lost the {sector} to {Name(attacker)}." : $"{Name(attacker)} took the {sector} on {place}.";
        }
        return ours ? $"{Mission} at {place} failed - our troops fell back." : theirs ? $"{place}: we threw back {Name(attacker)} at the {sector}." : $"{Name(defender)} held the {sector} on {place}.";
    }

    private static string Name(Faction faction) => faction != null ? faction.factionName : "Avanti partisans";
}

public static class GroundWar
{
    public const int BaseLandingCap = 3;
    public const int SpaceportLandingBonus = 2;
    public const float MunitionsBonus = 0.2f;
    public const float OrbitalSupportBonus = 0.25f;
    public const float BatteryDefenseBonus = 0.15f;
    public const float CapitalFortification = 1.5f;
    public const float SectorFortification = 1.15f;
    public const float RollVariance = 0.2f;
    public const float WinnerLossScale = 0.5f;
    public const float MaxWinnerLoss = 0.8f;
    public const float RetreatLossShare = 0.4f;
    public const float MinRetreatLoss = 0.3f;
    public const float MaxRetreatLoss = 0.9f;
    public const float RecoveryInterval = 10f;
    public const float RecoveryPerTick = 0.08f;
    public const float MusterInterval = 30f;
    public const float MusterStrength = 0.5f;
    public const float AIInterval = 5f;
    public const float AIAssaultCooldown = 15f;
    public const float AITrainInterval = 15f;
    public const float AIAssaultOdds = 1.15f;
    public const float AICapitalOdds = 1.3f;
    public const float AnnounceCooldown = 30f;
    public const int AITransportsPerFleet = BaseLandingCap + SpaceportLandingBonus;
    public const float AIBuildInterval = 20f;
    public const int AIBuildReserve = 300;

    public static bool Enabled = true;
    public static bool PromptPlayer = true;
    public static Func<Planet, Sector, Faction, bool> FightLive;
    public static Faction FightLiveViewer;

    public static event Action<GroundBattleReport> AssaultResolved;
    public static event Action<Planet, Faction> SiegeBegun;

    private static float recoveryTimer;
    private static float musterTimer;
    private static float aiTimer;
    private static float aiTrainTimer;
    private static float aiBuildTimer;
    private static float clock;
    private static float slowDelta;
    private const float SlowTickInterval = 0.2f;
    private static readonly Dictionary<string, float> nextAssaultAt = new Dictionary<string, float>();
    private static readonly Dictionary<string, float> lastAnnouncedAt = new Dictionary<string, float>();

    private static readonly float[,] Counter =
    {
        { 1.0f, 0.7f, 1.3f },
        { 1.3f, 1.0f, 1.2f },
        { 1.2f, 0.9f, 1.0f },
    };

    public static float CounterOf(GroundRole attacker, GroundRole target) => Counter[(int)attacker, (int)target];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        AssaultResolved = null;
        SiegeBegun = null;
        Enabled = true;
        PromptPlayer = true;
        recoveryTimer = musterTimer = aiTimer = aiTrainTimer = aiBuildTimer = clock = slowDelta = 0f;
        nextAssaultAt.Clear();
        lastAnnouncedAt.Clear();
    }

    public static List<Sector> Generate(Planet planet)
    {
        List<Sector> sectors = new List<Sector>();
        if (!planet.GroundBattlesEnabled) return sectors;
        System.Random random = new System.Random(PlanetArchetypes.StableHash(planet.planetName ?? planet.name) ^ 0x5EC7);

        int count = RegionCount(planet);
        HashSet<string> names = new HashSet<string>();
        for (int i = 0; i < count; i++)
        {
            string name = Sector.RegionName(random, names);
            names.Add(name);
            Sector sector = new Sector { index = i, name = name, capital = i == 0 };
            int slots = sector.capital ? GroundBuildings.CapitalSlots : GroundBuildings.RegionSlots + (random.NextDouble() < 0.35 ? 1 : 0);
            for (int s = 0; s < slots; s++) sector.slots.Add(new GroundBuilding());
            sectors.Add(sector);
        }

        RegimentType militia = GroundRoster.Militia(planet.owner);
        foreach (Sector sector in sectors)
        {
            sector.owner = planet.owner;
            GroundCampaign.Populate(planet, sector, planet.owner);
            if (planet.owner == null || militia == null) continue;
            int garrison = sector.capital ? 2 : 1;
            for (int i = 0; i < garrison; i++) sector.troops.Add(ArmyEntry.New(militia));
        }
        return sectors;
    }

    public static int RegionCount(Planet planet)
    {
        int hash = PlanetArchetypes.StableHash(planet.planetName ?? planet.name);
        return 3 + Mathf.Abs(hash % 3);
    }

    public static Sector Region(Planet planet, int index) => planet != null ? planet.Sectors.Find(s => s.index == index) : null;

    public static Sector Capital(Planet planet) => planet != null ? planet.Sectors.Find(s => s.capital) : null;

    public static bool HoldsAnySector(Planet planet, Faction faction) =>
        faction != null && planet != null && planet.Sectors.Any(s => s.owner == faction);

    public static bool IsContested(Planet planet) =>
        planet != null && planet.Sectors.Any(s => s.owner != null && s.owner != planet.owner);

    public static bool HasGroundDefenders(Planet planet) =>
        planet != null && planet.owner != null && planet.Sectors.Any(s => s.owner == planet.owner && s.Defended);

    public static bool ProductionHalted(Planet planet)
    {
        if (planet == null || planet.owner == null || planet.Sectors.Count == 0) return false;
        int ours = planet.Sectors.Count(s => s.owner == planet.owner);
        return ours * 2 < planet.Sectors.Count;
    }

    public static bool CanTrain(Planet planet, RegimentType type) =>
        planet != null && planet.owner != null && GroundBuildings.Has(planet, planet.owner, GroundBuildings.TrainedAt(type));

    public static bool CanTrainAt(Planet planet) =>
        planet != null && planet.owner != null && GroundRoster.Trainable(planet.owner).Any(t => CanTrain(planet, t));

    public static Faction OrbitHolder(Planet planet)
    {
        if (planet == null) return null;
        Faction holder = null;
        bool any = false;
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet == null || fleet.ships.Count == 0 || !fleet.IsPresentAt(planet)) continue;
            if (!any)
            {
                holder = fleet.faction;
                any = true;
            }
            else if (fleet.faction != holder)
            {
                return null;
            }
        }
        return any ? holder : planet.owner;
    }

    public static bool HoldsOrbit(Planet planet, Faction faction) => faction != null && OrbitHolder(planet) == faction;

    public static IEnumerable<GalacticFleet> FleetsInOrbit(Planet planet, Faction faction)
    {
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet != null && fleet.faction == faction && fleet.ships.Count > 0 && fleet.IsPresentAt(planet)) yield return fleet;
        }
    }

    public static IEnumerable<(GalacticFleet fleet, ShipEntry transport)> TransportsInOrbit(Planet planet, Faction faction)
    {
        foreach (GalacticFleet fleet in FleetsInOrbit(planet, faction))
        {
            foreach (ShipEntry ship in fleet.ships)
            {
                if (ship != null && ship.IsTransport) yield return (fleet, ship);
            }
        }
    }

    public static int TransportsAt(Planet planet, Faction faction) => TransportsInOrbit(planet, faction).Count();

    public static int LandingCap(Planet planet, Faction faction) =>
        BaseLandingCap + (GroundBuildings.Has(planet, faction, GroundBuildingKind.Spaceport) ? SpaceportLandingBonus : 0);

    public static bool WinOrbit(Planet planet, Faction faction, bool announce)
    {
        if (planet == null || faction == null || planet.owner == faction) return false;
        if (!Enabled || !HasGroundDefenders(planet))
        {
            planet.Capture(faction);
            return true;
        }

        if (!announce) return false;
        if (Announce(planet))
        {
            if (Strength.IsPlayer(faction)) Toast.Show($"Orbit over {planet.planetName} is ours - its garrison holds out. Land troops to take it.");
            else if (Strength.IsPlayer(planet.owner)) Toast.Show($"{planet.planetName} is under siege by {faction.factionName}.");
        }
        SiegeBegun?.Invoke(planet, faction);
        return false;
    }

    private static bool Announce(Planet planet)
    {
        if (lastAnnouncedAt.TryGetValue(planet.planetName, out float at) && clock - at < AnnounceCooldown) return false;
        lastAnnouncedAt[planet.planetName] = clock;
        return true;
    }

    public static void OnPlanetCaptured(Planet planet, Faction newOwner)
    {
        foreach (Sector sector in planet.Sectors)
        {
            if (sector.owner == newOwner) continue;
            Faction previous = sector.owner;
            sector.owner = newOwner;
            sector.troops.Clear();
            GroundCampaign.OnSectorTaken(planet, sector, previous, newOwner);
        }
        planet.regimentQueue.Clear();
    }

    public struct Commitment
    {
        public ArmyEntry army;
        public GalacticFleet fleet;
        public ShipEntry transport;
        public Sector sector;
    }

    public static bool CanAssault(Planet planet, Sector target, Faction faction, out string reason)
    {
        reason = null;
        if (planet == null || target == null || faction == null) { reason = "Nothing to attack."; return false; }
        if (target.owner == faction) { reason = "Already held."; return false; }
        if (target.capital && planet.owner != faction && !planet.Sectors.Any(s => s != target && s.owner == faction))
        {
            reason = "Take another region first.";
            return false;
        }
        bool orbit = HoldsOrbit(planet, faction);
        if (!orbit && !planet.Sectors.Any(s => s != target && s.owner == faction))
        {
            reason = "Hold orbit to land troops.";
            return false;
        }
        if (Gather(planet, target, faction).Count == 0)
        {
            reason = orbit ? "No troop transports in orbit." : "No troops to spare on the ground.";
            return false;
        }
        return true;
    }

    public static List<Commitment> Gather(Planet planet, Sector target, Faction faction)
    {
        List<Commitment> committed = new List<Commitment>();
        if (HoldsOrbit(planet, faction))
        {
            List<Commitment> landing = new List<Commitment>();
            foreach ((GalacticFleet fleet, ShipEntry transport) in TransportsInOrbit(planet, faction))
            {
                landing.Add(new Commitment { army = transport.army, fleet = fleet, transport = transport });
            }
            committed.AddRange(landing.OrderByDescending(c => c.army.Power));
        }
        foreach (Sector sector in planet.Sectors)
        {
            if (sector == target || sector.owner != faction || sector.troops.Count < 2) continue;
            ArmyEntry holder = sector.troops.OrderByDescending(a => a.Power).First();
            foreach (ArmyEntry army in sector.troops)
            {
                if (army != holder) committed.Add(new Commitment { army = army, sector = sector });
            }
        }
        return committed;
    }

    public static float Modifier(Planet planet, Faction side, bool defending, Sector holding = null)
    {
        float modifier = 1f;
        if (GroundBuildings.Has(planet, side, GroundBuildingKind.MunitionsPlant)) modifier += MunitionsBonus;
        bool battery = GroundBuildings.HasAny(planet, GroundBuildingKind.DefenseBattery, out Faction gunner);
        bool enemyBattery = battery && gunner != side;
        if (HoldsOrbit(planet, side) && !enemyBattery) modifier += OrbitalSupportBonus;
        if (defending && battery && gunner == side) modifier += BatteryDefenseBonus;
        if (side != null && !HoldsOrbit(planet, side) && (holding != null && holding.owner == side ? !GroundCampaign.Supplied(planet, holding) : !planet.Sectors.Any(s => s.owner == side && GroundCampaign.Supplied(planet, s)))) modifier -= GroundCampaign.UnsuppliedPenalty;
        return Mathf.Max(0.3f, modifier);
    }

    public static float Fortification(Sector sector) => 1f + ((sector.capital ? CapitalFortification : SectorFortification) - 1f) * GroundCampaign.Fortification(sector);

    public static float Odds(Planet planet, Sector target, Faction faction)
    {
        List<ArmyEntry> attackers = Gather(planet, target, faction).ConvertAll(c => c.army);
        if (attackers.Count == 0) return 0f;
        if (!target.Defended) return float.PositiveInfinity;
        float attack = Effective(attackers, target.troops) * Modifier(planet, faction, false);
        float defense = Effective(target.troops, attackers) * Modifier(planet, target.owner, true, target) * Fortification(target);
        return defense > 0f ? attack / defense : float.PositiveInfinity;
    }

    public static float AvailablePower(Planet planet, Sector target, Faction faction) =>
        ArmyEntry.PowerOf(Gather(planet, target, faction).Select(c => c.army));

    public static GroundBattleReport Assault(Planet planet, Sector target, Faction attacker)
    {
        if (!CanAssault(planet, target, attacker, out _)) return null;

        List<Commitment> committed = Gather(planet, target, attacker);
        List<ArmyEntry> attackers = committed.ConvertAll(c => c.army);
        List<ArmyEntry> defenders = target.troops;
        Faction defender = target.owner;

        GroundBattleReport report = new GroundBattleReport
        {
            planet = planet,
            region = target.name,
            capital = target.capital,
            attacker = attacker,
            defender = defender,
            regimentsCommitted = attackers.Count,
            attackerPower = ArmyEntry.PowerOf(attackers),
            defenderPower = ArmyEntry.PowerOf(defenders)
        };

        float attackRoll = Effective(attackers, defenders) * Modifier(planet, attacker, false) * Roll();
        float defenseRoll = defenders.Count == 0 ? 0f
            : Effective(defenders, attackers) * Modifier(planet, defender, true, target) * Fortification(target) * Roll();
        report.attackerWon = attackRoll > defenseRoll;

        if (report.attackerWon)
        {
            float ratio = attackRoll > 0f ? defenseRoll / attackRoll : 0f;
            Scale(committed, 1f - Mathf.Min(MaxWinnerLoss, WinnerLossScale * ratio * ratio));
            foreach (ArmyEntry army in defenders) army.strength = 0f;
        }
        else
        {
            float ratio = defenseRoll > 0f ? attackRoll / defenseRoll : 0f;
            foreach (ArmyEntry army in defenders) army.strength *= 1f - Mathf.Min(MaxWinnerLoss, WinnerLossScale * ratio * ratio);
            Scale(committed, 1f - Mathf.Clamp(ratio > 0f ? RetreatLossShare / ratio : MaxRetreatLoss, MinRetreatLoss, MaxRetreatLoss));
        }

        Conclude(planet, target, attacker, committed, report);
        return report;
    }

    public static void Conclude(Planet planet, Sector target, Faction attacker, List<Commitment> committed, GroundBattleReport report)
    {
        int lost = 0;
        foreach (Commitment c in committed)
        {
            if (c.army.strength >= ArmyEntry.DestroyedBelow) continue;
            if (c.army.IsHero) GroundHeroes.Downed(planet, report.attackerWon ? null : target, report.attackerWon ? null : target.owner, c.army, false);
            Release(c);
            lost++;
        }
        report.attackerRegimentsLost = lost;
        foreach (ArmyEntry army in target.troops)
        {
            if (army.IsHero && army.strength < ArmyEntry.DestroyedBelow)
                GroundHeroes.Downed(planet, report.attackerWon ? target : null, report.attackerWon ? attacker : null, army, false);
        }

        if (report.attackerWon)
        {
            report.defenderRegimentsLost = target.troops.Count;
            target.troops.Clear();
            foreach (Commitment c in committed)
            {
                if (c.army.strength < ArmyEntry.DestroyedBelow) continue;
                Release(c);
                target.troops.Add(c.army);
            }

            Faction previous = target.owner;
            target.owner = attacker;
            OnSectorTaken(planet, target, previous);

            if (target.capital && planet.owner != attacker)
            {
                planet.Capture(attacker);
                report.planetCaptured = true;
            }
        }
        else
        {
            report.defenderRegimentsLost = target.troops.RemoveAll(a => a.strength < ArmyEntry.DestroyedBelow);
        }

        Report(report);
    }

    public static void Report(GroundBattleReport report)
    {
        Notify(report);
        AssaultResolved?.Invoke(report);
    }

    private static void Scale(List<Commitment> committed, float keep)
    {
        foreach (Commitment c in committed) c.army.strength *= keep;
    }

    public static GroundBattleReport ApplyGroundBattle(GroundBattleContext context)
    {
        if (context == null || !context.hasPendingBattle || !context.finished) return null;
        Planet planet = Planet.All.Find(p => p != null && p.planetName == context.planetName);
        Sector target = Region(planet, context.region);
        context.hasPendingBattle = false;
        if (planet == null || target == null) return null;

        List<Commitment> committed = new List<Commitment>();
        List<Commitment> available = GroundMissions.Commit(planet, target, context.attacker, context.mission);
        List<(ArmyEntry army, GroundUnitToken token)> heroes = new List<(ArmyEntry, GroundUnitToken)>();
        foreach (GroundUnitToken token in context.attackerUnits)
        {
            int index = available.FindIndex(c => c.army.armyName == token.armyName && c.army.type == token.type);
            if (index < 0) continue;
            Commitment c = available[index];
            available.RemoveAt(index);
            ApplyToken(c.army, token, context.attackerWon);
            if (c.army.IsHero && token.deployed && token.result < DestroyedBelowHero) heroes.Add((c.army, token));
            committed.Add(c);
        }
        if (context.mission != GroundMission.Purge || target.owner == null)
        {
            foreach (GroundUnitToken token in context.defenderUnits)
            {
                ArmyEntry army = target.troops.Find(a => a.armyName == token.armyName && a.type == token.type);
                if (army == null) continue;
                ApplyToken(army, token, !context.attackerWon);
                if (army.IsHero && token.deployed && token.result < DestroyedBelowHero)
                {
                    bool taken = context.attackerWon && context.mission == GroundMission.Assault;
                    GroundHeroes.Downed(planet, taken ? target : null, taken ? context.attacker : null, army, !context.attackerWon);
                }
            }
        }

        GroundBattleReport report = GroundMissions.NewReport(planet, target, context.attacker, context.mission, committed, target.troops, context.attackerWon);
        report.attackerPower = context.attackerUnits.Sum(t => t.Power);
        report.defenderPower = context.defenderUnits.Sum(t => t.Power);
        foreach ((ArmyEntry army, GroundUnitToken token) in heroes)
            GroundHeroes.Downed(planet, context.attackerWon ? null : target, context.attackerWon ? null : target.owner, army, context.attackerWon);
        GroundMissions.Conclude(planet, target, context.attacker, context.mission, committed, context.ruinedMask, report);
        return report;
    }

    private const float DestroyedBelowHero = ArmyEntry.DestroyedBelow;

    private static void ApplyToken(ArmyEntry army, GroundUnitToken token, bool sideWon)
    {
        army.strength = token.result;
        army.xp += GroundVeterancy.Award(token.earnedXp, token.deployed && token.result >= ArmyEntry.DestroyedBelow, sideWon);
    }

    public static void Release(Commitment c)
    {
        if (c.transport != null && c.fleet != null) c.fleet.RemoveShip(c.transport);
        c.sector?.troops.Remove(c.army);
    }

    private static void OnSectorTaken(Planet planet, Sector sector, Faction previous)
    {
        GroundCampaign.OnSectorTaken(planet, sector, previous, sector.owner);
        GroundBuildings.OnRegionTaken(sector);
        if (previous != null && previous == planet.owner)
        {
            foreach (RegimentOrder order in planet.regimentQueue.Where(o => o.region == sector.index).ToList())
            {
                planet.regimentQueue.Remove(order);
                if (order.type != null) GalacticState.Instance?.AddCurrency(previous, order.type.cost);
            }
        }
    }

    private static void Notify(GroundBattleReport report)
    {
        Faction player = null;
        if (Strength.IsPlayer(report.attacker)) player = report.attacker;
        else if (Strength.IsPlayer(report.defender)) player = report.defender;
        if (player != null) Toast.Show(report.Summary(player));
    }

    private static float Roll() => 1f + UnityEngine.Random.Range(-RollVariance, RollVariance);

    private static float Effective(List<ArmyEntry> side, List<ArmyEntry> enemy)
    {
        float enemyTotal = ArmyEntry.PowerOf(enemy);
        float total = 0f;
        foreach (ArmyEntry army in side)
        {
            if (enemyTotal <= 0f)
            {
                total += army.Power;
                continue;
            }
            float factor = 0f;
            foreach (ArmyEntry target in enemy) factor += target.Power / enemyTotal * Counter[(int)army.Role, (int)target.Role];
            total += army.Power * factor;
        }
        return total;
    }

    public static List<ArmyEntry> LaunchableAt(Planet planet, Faction faction, bool militia = false)
    {
        List<ArmyEntry> list = new List<ArmyEntry>();
        if (planet == null || faction == null) return list;
        foreach (Sector sector in planet.Sectors)
        {
            if (sector.owner != faction) continue;
            foreach (ArmyEntry army in sector.troops)
            {
                if (militia || !army.IsMilitia) list.Add(army);
            }
        }
        return list;
    }

    public static bool CanLaunch(Planet planet, Faction faction, bool militia = false) =>
        LaunchableAt(planet, faction, militia).Count > 0 && GroundRoster.Transport(faction) != null;

    public static int Launch(Planet planet, Faction faction, int max = int.MaxValue, GalacticFleet into = null, bool militia = false)
    {
        Ship transportType = GroundRoster.Transport(faction);
        List<ArmyEntry> armies = LaunchableAt(planet, faction, militia);
        if (transportType == null || armies.Count == 0 || max <= 0) return 0;

        GalacticFleet fleet = into;
        if (fleet == null || fleet.faction != faction || !fleet.IsPresentAt(planet) || !fleet.CanTakeOrders)
        {
            fleet = FleetsInOrbit(planet, faction).FirstOrDefault(f => f.CanTakeOrders) ?? NewFleet(planet, faction);
        }
        if (fleet == null) return 0;
        return Embark(armies, transportType, fleet, max);
    }

    public static GalacticFleet LaunchAll(Planet planet, Faction faction)
    {
        Ship transportType = GroundRoster.Transport(faction);
        List<ArmyEntry> armies = LaunchableAt(planet, faction, true);
        if (transportType == null || armies.Count == 0) return null;
        GalacticFleet fleet = NewFleet(planet, faction);
        if (fleet == null) return null;
        Embark(armies, transportType, fleet, int.MaxValue);
        return fleet;
    }

    private static int Embark(List<ArmyEntry> armies, Ship transportType, GalacticFleet fleet, int max)
    {
        Planet planet = fleet.currentPlanet;
        if (planet == null) return 0;

        int launched = 0;
        foreach (ArmyEntry army in armies.OrderByDescending(a => a.Power))
        {
            if (launched >= max) break;
            foreach (Sector sector in planet.Sectors) sector.troops.Remove(army);
            fleet.ships.Add(ShipEntry.Transport(transportType, army));
            launched++;
        }
        fleet.EnsureValidLead();
        return launched;
    }

    public static int Land(GalacticFleet fleet)
    {
        if (fleet == null || !fleet.CanTakeOrders || fleet.currentPlanet == null) return 0;
        Planet planet = fleet.currentPlanet;
        if (planet.owner != fleet.faction) return 0;
        Sector landing = Capital(planet);
        if (landing == null || landing.owner != fleet.faction) landing = planet.Sectors.FirstOrDefault(s => s.owner == fleet.faction);
        if (landing == null) return 0;

        List<ShipEntry> transports = fleet.ships.Where(s => s != null && s.IsTransport).ToList();
        foreach (ShipEntry transport in transports)
        {
            landing.troops.Add(transport.army);
            fleet.RemoveShip(transport);
        }
        return transports.Count;
    }

    private static GalacticFleet NewFleet(Planet planet, Faction faction)
    {
        int slot = planet.FindFreeSlot();
        if (slot < 0 || FleetPanel.Instance == null) return null;
        GalacticFleet fleet = FleetPanel.Instance.CreateFleetInSlot(planet, slot);
        if (fleet == null) return null;
        fleet.faction = faction;
        return fleet;
    }

    public static int TrainableCount(Faction faction) => GroundRoster.Trainable(faction).Count;

    public static bool Train(Planet planet, RegimentType type, out string reason)
    {
        reason = null;
        Faction faction = planet != null ? planet.owner : null;
        if (faction == null || type == null) { reason = "Nobody to train them."; return false; }
        if (!GroundRoster.Trainable(faction).Contains(type)) { reason = "Not one of our regiments."; return false; }
        GroundBuildingKind needs = GroundBuildings.TrainedAt(type);
        Sector site = GroundBuildings.WorkingSector(planet, faction, needs);
        if (site == null) { reason = $"Needs a working {GroundBuildings.Name(needs)} on this planet."; return false; }
        GroundHeroDefinition hero = null;
        if (type.commander)
        {
            hero = GroundHeroes.NextFor(faction);
            if (hero == null) { reason = "Every commander is already in the field."; return false; }
        }
        if (GalacticState.Instance == null || !GalacticState.Instance.TrySpend(faction, type.cost)) { reason = "Not enough credits."; return false; }

        planet.regimentQueue.Add(new RegimentOrder { type = type, hero = hero?.id, region = site.index, remainingTime = TrainTime(faction, type) });
        return true;
    }

    public static float TrainTime(Faction faction, RegimentType type) =>
        type == null ? 0f : type.buildTime * (faction != null && faction.buildTimeMultiplier > 0f ? faction.buildTimeMultiplier : 1f);

    public static string WhyNotTrain(Planet planet, RegimentType type)
    {
        Faction faction = planet != null ? planet.owner : null;
        if (faction == null || !Strength.IsPlayer(faction)) return "Not your planet";
        GroundBuildingKind needs = GroundBuildings.TrainedAt(type);
        if (!GroundBuildings.Has(planet, faction, needs)) return "Needs a " + GroundBuildings.Name(needs);
        if (type.commander && GroundHeroes.NextFor(faction) == null) return "No commander free";
        if (GalacticState.Instance == null || GalacticState.Instance.GetCurrency(faction) < type.cost) return "Not enough credits";
        return null;
    }

    public static bool Cancel(Planet planet, int index)
    {
        if (planet == null || index < 0 || index >= planet.regimentQueue.Count) return false;
        RegimentOrder order = planet.regimentQueue[index];
        planet.regimentQueue.RemoveAt(index);
        if (order.type != null) GalacticState.Instance?.AddCurrency(planet.owner, order.type.cost);
        return true;
    }

    public static bool CancelLast(Planet planet)
    {
        if (planet == null || planet.regimentQueue.Count == 0) return false;
        RegimentOrder order = planet.regimentQueue[planet.regimentQueue.Count - 1];
        planet.regimentQueue.RemoveAt(planet.regimentQueue.Count - 1);
        if (order.type != null) GalacticState.Instance?.AddCurrency(planet.owner, order.type.cost);
        return true;
    }

    public static void Tick(float deltaTime)
    {
        clock += deltaTime;
        slowDelta += deltaTime;
        if (slowDelta >= SlowTickInterval)
        {
            float step = slowDelta;
            slowDelta = 0f;
            AdvanceTraining(step);
            GroundBuildings.Tick(step);
            GroundCampaign.Tick(step);
        }

        aiBuildTimer += deltaTime;
        if (aiBuildTimer >= AIBuildInterval)
        {
            aiBuildTimer -= AIBuildInterval;
            RunAIConstruction();
        }

        recoveryTimer += deltaTime;
        if (recoveryTimer >= RecoveryInterval)
        {
            recoveryTimer -= RecoveryInterval;
            Recover();
        }

        musterTimer += deltaTime;
        if (musterTimer >= MusterInterval)
        {
            musterTimer -= MusterInterval;
            Muster();
        }

        aiTimer += deltaTime;
        if (aiTimer >= AIInterval)
        {
            aiTimer -= AIInterval;
            RunAI();
        }

        aiTrainTimer += deltaTime;
        if (aiTrainTimer >= AITrainInterval)
        {
            aiTrainTimer -= AITrainInterval;
            RunAITraining();
        }
    }

    private static void AdvanceTraining(float deltaTime)
    {
        foreach (Planet planet in Planet.All)
        {
            if (planet.regimentQueue.Count == 0 || planet.owner == null) continue;
            RegimentOrder order = planet.regimentQueue[0];
            Sector site = Region(planet, order.region);
            GroundBuildingKind needs = GroundBuildings.TrainedAt(order.type);
            if (site == null || site.owner != planet.owner || !site.slots.Where((b, i) => b.kind == needs && GroundBuildings.Working(site, i)).Any())
            {
                site = GroundBuildings.WorkingSector(planet, planet.owner, needs);
                if (site == null) continue;
                order.region = site.index;
            }
            order.remainingTime -= deltaTime;
            if (order.remainingTime > 0f) continue;

            planet.regimentQueue.RemoveAt(0);
            GroundHeroDefinition hero = GroundHeroes.Find(order.hero);
            ArmyEntry army = hero != null ? GroundHeroes.Raise(hero) : ArmyEntry.New(order.type);
            if (army == null) continue;
            site.troops.Add(army);
            if (Strength.IsPlayer(planet.owner)) Toast.Show($"{army.armyName} ready on {planet.planetName}.");
        }
    }

    private static void Recover()
    {
        foreach (Planet planet in Planet.All)
        {
            foreach (Sector sector in planet.Sectors)
            {
                if (sector.owner == null || sector.troops.Count == 0 || !GroundCampaign.Supplied(planet, sector)) continue;
                Faction enemyOrbit = OrbitHolder(planet);
                if (enemyOrbit != null && enemyOrbit != sector.owner) continue;
                bool munitions = GroundBuildings.Has(planet, sector.owner, GroundBuildingKind.MunitionsPlant);
                float rate = RecoveryPerTick * (munitions ? 2f : 1f);
                foreach (ArmyEntry army in sector.troops) army.strength = Mathf.Min(1f, army.strength + rate);
            }
        }
    }

    private static void Muster()
    {
        foreach (Planet planet in Planet.All)
        {
            if (planet.owner == null || !HoldsOrbit(planet, planet.owner)) continue;
            RegimentType militia = GroundRoster.Militia(planet.owner);
            if (militia == null) continue;
            Sector empty = planet.Sectors.FirstOrDefault(s => s.owner == planet.owner && s.troops.Count == 0);
            empty?.troops.Add(ArmyEntry.New(militia, MusterStrength));
        }
    }

    private static bool IsAI(Faction faction) => faction != null && !Strength.IsPlayer(faction);

    private static void RunAI()
    {
        foreach (GalacticFleet fleet in GalacticFleet.All.ToArray())
        {
            if (fleet == null || !IsAI(fleet.faction) || fleet.faction.isNeutral || !fleet.CanTakeOrders) continue;
            if (fleet.currentPlanet.owner != fleet.faction || fleet.ships.Count(s => s != null && !s.IsTransport) == 0) continue;
            if (FactionBrain.IsStrategist(fleet.faction)) continue;
            int carried = fleet.ships.Count(s => s != null && s.IsTransport);
            if (carried >= AITransportsPerFleet || LaunchableAt(fleet.currentPlanet, fleet.faction).Count == 0) continue;
            FactionBrain.TeacherTransport(fleet);
            Launch(fleet.currentPlanet, fleet.faction, AITransportsPerFleet - carried, fleet);
        }

        foreach (Planet planet in Planet.All.ToArray())
        {
            if (IsAI(planet.owner) && GroundCampaign.IsHuman(planet.owner))
            {
                foreach (Sector sector in planet.Sectors)
                {
                    if (sector.owner == planet.owner && sector.HasAvanti && !sector.deporting) GroundCampaign.StartDeport(planet, sector, planet.owner, out _);
                }
            }
            HashSet<Faction> contenders = new HashSet<Faction>();
            Faction orbit = OrbitHolder(planet);
            if (IsAI(orbit) && orbit != planet.owner && planet.owner != null)
            {
                if (FactionBrain.IsStrategist(orbit)) contenders.Add(orbit);
                else GroundCampaign.AIBombard(planet, orbit);
            }
            if (IsAI(orbit) && orbit != planet.owner && TransportsAt(planet, orbit) > 0) contenders.Add(orbit);
            foreach (Sector sector in planet.Sectors)
            {
                if (IsAI(sector.owner) && planet.Sectors.Any(s => s.owner != sector.owner)) contenders.Add(sector.owner);
            }

            foreach (Faction faction in contenders)
            {
                string key = planet.planetName + "|" + faction.name;
                if (nextAssaultAt.TryGetValue(key, out float at) && clock < at) continue;

                if (StrategistGround != null)
                {
                    AIGroundResult result = StrategistGround(planet, faction);
                    if (result == AIGroundResult.LiveBattle) return;
                    if (result == AIGroundResult.Handled)
                    {
                        nextAssaultAt[key] = clock + AIAssaultCooldown;
                        continue;
                    }
                }

                Sector target = ChooseTarget(planet, faction);
                if (target == null)
                {
                    if (TryAIMission(planet, faction)) nextAssaultAt[key] = clock + AIAssaultCooldown * 2f;
                    else TeacherGround?.Invoke(planet, faction, null, GroundMission.Assault);
                    continue;
                }
                TeacherGround?.Invoke(planet, faction, target, GroundMission.Assault);
                nextAssaultAt[key] = clock + AIAssaultCooldown;
                if (PromptPlayer && Strength.IsPlayer(target.owner) && GroundAssaultPrompt.Request(planet, target, faction)) continue;
                if (FightLive != null && FightLive(planet, target, faction) && GroundBattleLauncher.CanLaunch(planet, target, faction, out _) && GroundBattleLauncher.Launch(planet, target, faction, FightLiveViewer ?? faction)) return;
                Assault(planet, target, faction);
            }
        }
    }

    public enum AIGroundResult { NotHandled, Handled, LiveBattle }

    public static Func<Planet, Faction, AIGroundResult> StrategistGround = FactionBrain.StrategistGround;
    public static Action<Planet, Faction, Sector, GroundMission> TeacherGround = FactionBrain.TeacherGround;

    public static bool AIMayLaunch(Sector sector, GroundMission mission) =>
        mission == GroundMission.Assault || !(PromptPlayer && Strength.IsPlayer(sector.owner));

    public static AIGroundResult LaunchAI(Planet planet, Sector target, Faction faction, GroundMission mission, int slot)
    {
        if (planet == null || target == null || !GroundMissions.Available(planet, target, faction, mission, out _)) return AIGroundResult.Handled;
        if (mission != GroundMission.Assault)
        {
            if (AIMayLaunch(target, mission)) GroundMissions.AutoResolve(planet, target, faction, mission, slot);
            return AIGroundResult.Handled;
        }
        if (PromptPlayer && Strength.IsPlayer(target.owner) && GroundAssaultPrompt.Request(planet, target, faction)) return AIGroundResult.Handled;
        if (FightLive != null && FightLive(planet, target, faction) && GroundBattleLauncher.CanLaunch(planet, target, faction, out _) && GroundBattleLauncher.Launch(planet, target, faction, FightLiveViewer ?? faction)) return AIGroundResult.LiveBattle;
        Assault(planet, target, faction);
        return AIGroundResult.Handled;
    }

    private static bool TryAIMission(Planet planet, Faction faction)
    {
        foreach (Sector sector in planet.Sectors)
        {
            if (sector.owner == faction) continue;
            foreach (GroundMission mission in new[] { GroundMission.RescueCommander, GroundMission.Rescue, GroundMission.Sabotage, GroundMission.Raid })
            {
                if (mission == GroundMission.Sabotage && sector.StructureCount == 0) continue;
                if (!GroundMissions.Available(planet, sector, faction, mission, out _)) continue;
                if (GroundMissions.Odds(planet, sector, faction, mission) < AIAssaultOdds) continue;
                if (!AIMayLaunch(sector, mission)) continue;
                TeacherGround?.Invoke(planet, faction, sector, mission);
                GroundMissions.AutoResolve(planet, sector, faction, mission);
                return true;
            }
        }
        return false;
    }

    private static float BuildingValue(Sector sector)
    {
        float value = 0f;
        for (int i = 0; i < sector.slots.Count; i++)
        {
            if (!sector.slots[i].Complete) continue;
            value += sector.slots[i].kind == GroundBuildingKind.DefenseBattery ? 3f : sector.slots[i].kind == GroundBuildingKind.Spaceport ? 2f : 1f;
        }
        return value;
    }

    private static Sector ChooseTarget(Planet planet, Faction faction)
    {
        Sector best = null;
        float bestScore = float.MinValue;
        foreach (Sector sector in planet.Sectors)
        {
            if (sector.owner == faction || !CanAssault(planet, sector, faction, out _)) continue;
            float odds = Odds(planet, sector, faction);
            float needed = sector.capital ? AICapitalOdds : AIAssaultOdds;
            if (odds < needed) continue;
            float score = (sector.capital ? 10f : BuildingValue(sector)) + Mathf.Min(odds, 5f);
            if (score > bestScore)
            {
                bestScore = score;
                best = sector;
            }
        }
        return best;
    }

    private static readonly GroundBuildingKind[] AIFrontlineOrder =
    {
        GroundBuildingKind.Barracks, GroundBuildingKind.VehicleFactory, GroundBuildingKind.Spaceport, GroundBuildingKind.MunitionsPlant,
        GroundBuildingKind.Airfield, GroundBuildingKind.DefenseBattery, GroundBuildingKind.ArtilleryFoundry, GroundBuildingKind.CommandAcademy
    };

    private static void RunAIConstruction()
    {
        if (GalacticState.Instance == null) return;
        HashSet<Faction> built = new HashSet<Faction>();
        IEnumerable<Planet> planets = Planet.All
            .Where(p => p != null && IsAI(p.owner) && !p.owner.isNeutral && p.Sectors.Count > 0)
            .OrderByDescending(p => p.hasCapitalShipyard)
            .ThenByDescending(p => p.hasBattleStation);
        foreach (Planet planet in planets)
        {
            Faction faction = planet.owner;
            if (built.Contains(faction) || FactionBrain.IsStrategist(faction) || GroundCampaign.ConstructionBlocked(planet)) continue;
            if (planet.Sectors.Any(s => s.slots.Any(b => b.UnderConstruction))) continue;
            GroundBuildingKind wanted = AIWants(planet, faction);
            if (wanted == GroundBuildingKind.None) continue;
            if (GalacticState.Instance.GetCurrency(faction) < GroundBuildings.Cost(wanted) + AIBuildReserve) continue;
            Sector region = planet.Sectors
                .Where(s => s.owner == faction && s.FreeSlots > 0)
                .OrderByDescending(s => s.capital)
                .FirstOrDefault();
            if (region == null) continue;
            int slot = region.slots.FindIndex(b => b.Empty);
            if (!GroundBuildings.CanBuild(planet, region, slot, wanted, faction, out _)) continue;
            FactionBrain.TeacherGroundBuilding(faction, planet, wanted);
            if (GroundBuildings.Build(planet, region, slot, wanted, faction, out _)) built.Add(faction);
        }
    }

    private static GroundBuildingKind AIWants(Planet planet, Faction faction)
    {
        bool important = planet.hasCapitalShipyard || planet.hasBattleStation;
        int limit = important ? AIFrontlineOrder.Length : 1;
        int have = planet.Sectors.Where(s => s.owner == faction).Sum(s => s.slots.Count(b => !b.Empty));
        if (have >= limit) return GroundBuildingKind.None;
        foreach (GroundBuildingKind kind in AIFrontlineOrder)
        {
            if (GroundBuildings.All(planet, kind).Any(e => e.sector.owner == faction)) continue;
            if (kind == GroundBuildingKind.CommandAcademy && Planet.All.Any(p => p != planet && GroundBuildings.All(p, kind).Any(e => e.sector.owner == faction))) continue;
            return kind;
        }
        return GroundBuildingKind.None;
    }

    private static void RunAITraining()
    {
        if (GalacticState.Instance == null) return;
        Dictionary<Faction, int> armies = new Dictionary<Faction, int>();
        Dictionary<Faction, int> wanted = new Dictionary<Faction, int>();

        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet == null || !IsAI(fleet.faction) || fleet.faction.isNeutral) continue;
            int transports = fleet.ships.Count(s => s != null && s.IsTransport);
            Count(armies, fleet.faction, transports);
            if (fleet.ships.Count > transports) Count(wanted, fleet.faction, AITransportsPerFleet);
        }
        foreach (Planet planet in Planet.All)
        {
            foreach (Sector sector in planet.Sectors)
            {
                if (IsAI(sector.owner)) Count(armies, sector.owner, sector.troops.Count(a => !a.IsMilitia));
            }
            if (IsAI(planet.owner)) Count(armies, planet.owner, planet.regimentQueue.Count);
        }

        foreach (KeyValuePair<Faction, int> want in wanted)
        {
            Faction faction = want.Key;
            if (FactionBrain.IsStrategist(faction)) continue;
            armies.TryGetValue(faction, out int have);
            if (have >= Mathf.Clamp(want.Value, 2, 16)) continue;

            List<Planet> sites = Planet.All
                .Where(p => p.owner == faction && CanTrainAt(p) && p.regimentQueue.Count < 2)
                .OrderByDescending(p => FleetsInOrbit(p, faction).Count())
                .ThenBy(p => p.regimentQueue.Count)
                .ToList();
            foreach (Planet site in sites)
            {
                List<RegimentType> types = GroundRoster.Trainable(faction).Where(t => CanTrain(site, t)).ToList();
                if (types.Count == 0) continue;
                RegimentType type = types[UnityEngine.Random.Range(0, types.Count)];
                if (GalacticState.Instance.GetCurrency(faction) < type.cost * 2) break;
                FactionBrain.TeacherRegiment(faction, site, type);
                Train(site, type, out _);
                break;
            }
        }
    }

    private static void Count(Dictionary<Faction, int> counts, Faction faction, int amount)
    {
        counts.TryGetValue(faction, out int count);
        counts[faction] = count + amount;
    }
}
