using System.Collections.Generic;
using UnityEngine;

public class BattleContext : MonoBehaviour
{
    public static BattleContext Instance { get; private set; }

    [System.Serializable]
    public class ShipToken
    {
        public ShipEntry ship;
        public int fleet;
        public bool claimed;
        public bool lost;
    }

    public bool hasPendingBattle;

    public Faction attackerFaction;
    public List<string> attackerFleetNames = new List<string>();
    public List<ShipToken> attackerTokens = new List<ShipToken>();
    public List<ShipEntry> attackerRoster = new List<ShipEntry>();

    public bool hasDefender;
    public Faction defenderFaction;
    public List<string> defenderFleetNames = new List<string>();
    public List<ShipToken> defenderTokens = new List<ShipToken>();
    public List<ShipEntry> defenderRoster = new List<ShipEntry>();

    public string destinationPlanetName;
    public string attackerOrigin;
    public PlanetAppearance destinationAppearance;

    public bool defenderHasShipyard;
    public int defenderShipyardTier;
    // The defender's yard tier, or the old single yard's (a Heavy Cruiser Yard) when none was recorded.
    public int YardTier => defenderShipyardTier > 0 ? Mathf.Min(defenderShipyardTier, Shipyards.MaxTier) : Shipyards.LegacyTier;
    public bool defenderShipyardSurvived = true;
    public bool defenderHasBattleStation;
    public bool defenderBattleStationSurvived = true;
    public bool defenderHasStargate;
    public bool defenderStargateSurvived = true;
    public int defenderMinefield;
    public int batterySide = -1;
    public bool batteryAvanti;

    public float attackerStartPower;
    public float defenderStartPower;

    public List<ShipEntry> attackerStartRoster = new List<ShipEntry>();
    public List<ShipEntry> defenderStartRoster = new List<ShipEntry>();

    public bool attackerLost;
    public bool defenderLost;
    public bool attackerRetreated;
    public bool defenderRetreated;

    public bool IsLocked { get; private set; }

    // Skirmish: a one-off battle from the main menu (Scripts/UI/SkirmishSetup.cs). The player flies
    // skirmishPlayer whatever the faction asset says, the AI side plays at skirmishDifficulty, and the
    // battle returns to the main menu. Nothing from it reaches a campaign.
    public bool isSkirmish;
    public Faction skirmishPlayer;
    public DifficultyLevel skirmishDifficulty;
    // Skirmish map choices (SkirmishSetup): -1 = leave it to the map's roll.
    public int skirmishAsteroids = -1;   // 0 none, 1 a few, 2 many
    public int skirmishNebulae = -1;     // how many
    public int skirmishIonStorm = -1;    // 0 none, 1 one

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void BeginBattle(GalacticFleet attacker, Planet planet)
    {
        Clear();
        hasPendingBattle = true;

        GalacticFleet firstDefender = attacker.FindOpposingFleet(planet);

        attackerFaction = attacker.faction;
        attackerOrigin = attacker.launchedFrom;
        defenderFaction = firstDefender != null ? firstDefender.faction : planet != null ? planet.owner : null;

        AddFleet(attacker, attackerFleetNames, attackerTokens);
        foreach (GalacticFleet fleet in FleetsAt(planet))
        {
            if (fleet == attacker) continue;

            if (fleet.faction == attackerFaction)
            {
                AddFleet(fleet, attackerFleetNames, attackerTokens);
            }
            else if (firstDefender != null && fleet.faction == defenderFaction)
            {
                AddFleet(fleet, defenderFleetNames, defenderTokens);
            }
        }

        hasDefender = defenderFleetNames.Count > 0;
        attackerRoster = RosterOf(attackerTokens);
        defenderRoster = RosterOf(defenderTokens);

        destinationPlanetName = planet != null ? planet.planetName : null;
        destinationAppearance = planet != null ? planet.Appearance.Clone() : null; // Painted into the battle sky.

        defenderHasShipyard = planet != null && planet.hasCapitalShipyard;
        defenderShipyardTier = planet != null ? planet.ShipyardTier : 0;
        defenderHasBattleStation = planet != null && planet.hasBattleStation;
        defenderHasStargate = planet != null && planet.StargateActive && planet.owner == defenderFaction;
        defenderStargateSurvived = true;
        defenderMinefield = planet != null && planet.owner == defenderFaction ? planet.minefieldLevel : 0;
        batterySide = -1;
        if (planet != null && GroundCampaign.BatteryActive(planet, out Faction batteryHolder))
        {
            batterySide = batteryHolder == attackerFaction ? 0 : batteryHolder == defenderFaction ? 1 : -1;
            batteryAvanti = batteryHolder.IsAvanti;
        }

        attackerStartPower = Strength.Of(attackerRoster);
        defenderStartPower = Strength.Of(defenderRoster);

        attackerStartRoster = new List<ShipEntry>(attackerRoster);
        defenderStartRoster = new List<ShipEntry>(defenderRoster);
    }

    public void BeginSkirmish(Faction player, Faction enemy, bool playerAttacks, DifficultyLevel difficulty,
                              List<Ship> playerFleet, List<Ship> enemyFleet)
    {
        Clear();
        hasPendingBattle = true;
        isSkirmish = true;
        skirmishPlayer = player;
        skirmishDifficulty = difficulty;

        attackerFaction = playerAttacks ? player : enemy;
        defenderFaction = playerAttacks ? enemy : player;
        AddShips(playerAttacks ? playerFleet : enemyFleet, attackerFaction, attackerFleetNames, attackerTokens);
        AddShips(playerAttacks ? enemyFleet : playerFleet, defenderFaction, defenderFleetNames, defenderTokens);
        hasDefender = defenderTokens.Count > 0;
        attackerRoster = RosterOf(attackerTokens);
        defenderRoster = RosterOf(defenderTokens);

        attackerStartPower = Strength.Of(attackerRoster);
        defenderStartPower = Strength.Of(defenderRoster);
        attackerStartRoster = new List<ShipEntry>(attackerRoster);
        defenderStartRoster = new List<ShipEntry>(defenderRoster);
    }

    private static void AddShips(List<Ship> ships, Faction faction, List<string> names, List<ShipToken> tokens)
    {
        names.Add(faction != null ? faction.factionName : "Fleet");
        foreach (Ship ship in ships)
        {
            if (ship != null) tokens.Add(new ShipToken { ship = ShipEntry.New(ship, faction), fleet = 0 });
        }
    }

    private static List<GalacticFleet> FleetsAt(Planet planet)
    {
        return planet != null ? planet.FleetsPresent() : new List<GalacticFleet>();
    }

    private static void AddFleet(GalacticFleet fleet, List<string> names, List<ShipToken> tokens)
    {
        if (fleet == null || names.Contains(fleet.gameObject.name)) return;

        int index = names.Count;
        names.Add(fleet.gameObject.name);
        foreach (ShipEntry ship in fleet.ships)
        {
            if (ship != null && ship.type != null)
            {
                tokens.Add(new ShipToken { ship = ship, fleet = index });
            }
        }
    }

    private static List<ShipEntry> RosterOf(List<ShipToken> tokens)
    {
        List<ShipEntry> roster = new List<ShipEntry>();
        foreach (ShipToken token in tokens)
        {
            if (!token.lost) roster.Add(token.ship);
        }
        List<ShipEntry> warships = roster.FindAll(s => s == null || !s.IsTransport);
        warships.AddRange(roster.FindAll(s => s != null && s.IsTransport));
        return warships;
    }

    public int Claim(bool attackerSide, ShipEntry ship)
    {
        List<ShipToken> tokens = attackerSide ? attackerTokens : defenderTokens;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (!tokens[i].claimed && !tokens[i].lost && ReferenceEquals(tokens[i].ship, ship))
            {
                tokens[i].claimed = true;
                return i;
            }
        }
        return -1;
    }

    public List<ShipEntry> SurvivorsOf(bool attackerSide, int fleet)
    {
        List<ShipEntry> survivors = new List<ShipEntry>();
        foreach (ShipToken token in attackerSide ? attackerTokens : defenderTokens)
        {
            if (token.fleet == fleet && !token.lost) survivors.Add(token.ship);
        }
        return survivors;
    }

    public void Lock()
    {
        IsLocked = true;
    }

    public void ReportLoss(bool attackerSide, ShipEntry ship, int token = -1)
    {
        if (ship == null || IsLocked) return;

        List<ShipToken> tokens = attackerSide ? attackerTokens : defenderTokens;
        if (token < 0 || token >= tokens.Count || tokens[token].lost || !ReferenceEquals(tokens[token].ship, ship))
        {
            token = tokens.FindIndex(t => !t.lost && ReferenceEquals(t.ship, ship));
        }
        if (token < 0) return;

        tokens[token].lost = true;
        (attackerSide ? attackerRoster : defenderRoster).Remove(ship);
    }

    public void ReportShipyardDestroyed()
    {
        if (IsLocked) return;
        defenderShipyardSurvived = false;
    }

    public void ReportStargateDisabled()
    {
        if (IsLocked) return;
        defenderStargateSurvived = false;
    }

    public void ReportBattleStationDestroyed()
    {
        if (IsLocked) return;
        defenderBattleStationSurvived = false;
    }

    public void Clear()
    {
        hasPendingBattle = false;
        attackerOrigin = null;
        batterySide = -1;
        batteryAvanti = false;
        attackerFaction = null;
        attackerFleetNames.Clear();
        attackerTokens.Clear();
        attackerRoster.Clear();
        hasDefender = false;
        defenderFaction = null;
        defenderFleetNames.Clear();
        defenderTokens.Clear();
        defenderRoster.Clear();
        destinationPlanetName = null;
        destinationAppearance = null;
        defenderHasShipyard = false;
        defenderShipyardTier = 0;
        defenderShipyardSurvived = true;
        defenderHasBattleStation = false;
        defenderBattleStationSurvived = true;
        defenderHasStargate = false;
        defenderStargateSurvived = true;
        defenderMinefield = 0;
        attackerStartPower = 0f;
        defenderStartPower = 0f;
        attackerStartRoster.Clear();
        defenderStartRoster.Clear();
        attackerLost = false;
        defenderLost = false;
        attackerRetreated = false;
        defenderRetreated = false;
        IsLocked = false;
        isSkirmish = false;
        skirmishAsteroids = skirmishNebulae = skirmishIonStorm = -1;
        skirmishPlayer = null;
        skirmishDifficulty = DifficultyLevel.Captain;
    }
}
