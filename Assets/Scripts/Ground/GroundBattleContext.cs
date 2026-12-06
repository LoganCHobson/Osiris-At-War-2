using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public class GroundUnitToken
{
    public RegimentType type;
    public string armyName;
    public float strength;
    public float result;
    public bool reserve;
    public bool deployed;
    public bool evacuated;
    public int xp;
    public int earnedXp;
    public string hero;

    public float Power => type != null ? type.power * strength : 0f;
    public bool IsHero => !string.IsNullOrEmpty(hero);

    public static GroundUnitToken From(ArmyEntry army) => new GroundUnitToken
    {
        type = army.type,
        armyName = army.armyName,
        strength = army.strength,
        result = army.strength,
        xp = army.xp,
        hero = army.hero
    };
}

public class GroundBattleContext : MonoBehaviour
{
    public const string SceneName = "GroundBattle";
    public const string ReturnScene = "GalacticMap";

    public static GroundBattleContext Instance { get; private set; }

    public bool hasPendingBattle;
    public bool finished;
    public bool attackerWon;
    public bool attackerRetreated;

    public string planetName;
    public int region;
    public string regionName;
    public bool capitalRegion;
    public GroundBuildingKind[] buildings = new GroundBuildingKind[0];
    public GroundMission mission;
    public bool lastStand;
    public int ruinedMask;
    public int startRuinedMask;
    public float captives;
    public string captiveHero;
    public float bombardment;
    public bool[] munitions = new bool[2];
    public bool[] spaceport = new bool[2];
    public bool[] airfield = new bool[2];
    public float[] antiAir = new float[2];
    public int sabotageSlot = -1;
    public bool[] capital = new bool[2];
    public bool[] supplied = { true, true };
    public int landingZone;
    public bool briefed;
    public GroundReplayData replay;
    public string replayReturn;
    public Faction attacker;
    public Faction defender;
    public Faction player;
    public List<GroundUnitToken> attackerUnits = new List<GroundUnitToken>();
    public List<GroundUnitToken> defenderUnits = new List<GroundUnitToken>();
    public float attackerModifier = 1f;
    public float defenderModifier = 1f;
    public bool attackerOrbitalSupport;
    public bool defenderOrbitalSupport;
    public GroundMap map;
    public bool autoBattle;
    public string returnScene = ReturnScene;

    public RegionMap Region => map != null ? map.Region(region) : null;
    public bool PlayerIsAttacker => player != null && player == attacker;
    public bool PlayerIsDefender => player != null && player == defender;

    public static GroundBattleContext Ensure()
    {
        if (Instance != null) return Instance;
        return new GameObject("GroundBattleContext").AddComponent<GroundBattleContext>();
    }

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

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Clear()
    {
        hasPendingBattle = false;
        finished = false;
        attackerWon = false;
        attackerRetreated = false;
        planetName = null;
        attacker = defender = player = null;
        attackerUnits.Clear();
        defenderUnits.Clear();
        attackerModifier = defenderModifier = 1f;
        attackerOrbitalSupport = defenderOrbitalSupport = false;
        map = null;
        region = 0;
        regionName = null;
        capitalRegion = false;
        buildings = new GroundBuildingKind[0];
        mission = GroundMission.Assault;
        lastStand = false;
        ruinedMask = startRuinedMask = 0;
        captives = 0f;
        captiveHero = null;
        bombardment = 0f;
        munitions = new bool[2];
        spaceport = new bool[2];
        airfield = new bool[2];
        antiAir = new float[2];
        sabotageSlot = -1;
        capital = new bool[2];
        supplied = new[] { true, true };
        landingZone = 0;
        briefed = false;
        replay = null;
        replayReturn = null;
        autoBattle = false;
        returnScene = ReturnScene;
    }

    public void Begin(Planet planet, Sector target, Faction attackingFaction, Faction playerFaction, GroundMission missionType = GroundMission.Assault, int targetSlot = -1)
    {
        Clear();
        sabotageSlot = missionType == GroundMission.Sabotage ? targetSlot : -1;
        hasPendingBattle = true;
        planetName = planet.planetName;
        region = target.index;
        regionName = target.name;
        capitalRegion = target.capital;
        buildings = target.slots.Select((b, i) => GroundBuildings.Working(target, i) ? b.kind : GroundBuildingKind.None).ToArray();
        mission = missionType;
        attacker = attackingFaction;
        defender = target.owner;
        player = playerFaction;
        map = GroundMap.For(planet);
        ruinedMask = startRuinedMask = target.ruinedMask;
        captives = target.captives;
        captiveHero = target.captiveHero;
        bombardment = target.bombardment;

        List<GroundWar.Commitment> committed = GroundMissions.Commit(planet, target, attackingFaction, missionType);
        List<ArmyEntry> defending = GroundMissions.Defenders(planet, target, missionType);
        foreach (GroundWar.Commitment c in committed) attackerUnits.Add(GroundUnitToken.From(c.army));
        foreach (ArmyEntry army in defending) defenderUnits.Add(GroundUnitToken.From(army));
        if (missionType == GroundMission.Purge) defender = null;
        lastStand = missionType == GroundMission.Assault && GroundMissions.IsLastStand(committed.ConvertAll(c => c.army), defending);

        for (int side = 0; side < 2; side++)
        {
            Faction faction = side == GroundBattleRules.Attacker ? attacker : defender;
            munitions[side] = faction != null && GroundBuildings.Has(planet, faction, GroundBuildingKind.MunitionsPlant);
            spaceport[side] = faction != null && GroundBuildings.Has(planet, faction, GroundBuildingKind.Spaceport);
            airfield[side] = faction != null && (GroundBuildings.Has(planet, faction, GroundBuildingKind.Airfield) || (GroundWar.HoldsOrbit(planet, faction) && planet.connections.Any(n => n != null && n.owner == faction && GroundBuildings.Has(n, faction, GroundBuildingKind.Airfield))));
            capital[side] = faction != null && GroundWar.Capital(planet) is Sector seat && seat.owner == faction;
            supplied[side] = faction == null || GroundWar.HoldsOrbit(planet, faction) || (side != GroundBattleRules.Attacker && target.owner == faction ? GroundCampaign.Supplied(planet, target) : planet.Sectors.Any(s => s.owner == faction && GroundCampaign.Supplied(planet, s)));
        }

        for (int side = 0; side < 2; side++)
        {
            Faction enemy = side == GroundBattleRules.Attacker ? defender : attacker;
            int sites = enemy == null ? 0 : (GroundBuildings.Has(planet, enemy, GroundBuildingKind.Airfield) ? 1 : 0) + (GroundBuildings.Has(planet, enemy, GroundBuildingKind.DefenseBattery) ? 1 : 0);
            antiAir[side] = Mathf.Min(GroundBattleRules.AntiAirCap, sites * GroundBattleRules.AntiAirPerSite);
        }

        attackerModifier = GroundWar.Modifier(planet, attackingFaction, false);
        defenderModifier = defender != null ? GroundWar.Modifier(planet, defender, true, target) * GroundWar.Fortification(target) : 1f;
        attackerOrbitalSupport = GroundWar.HoldsOrbit(planet, attackingFaction) && !GroundBuildings.Has(planet, defender, GroundBuildingKind.DefenseBattery);
        defenderOrbitalSupport = defender != null && GroundWar.HoldsOrbit(planet, defender);
        MarkReserves(attackerUnits, Mathf.Max(GroundBattleRules.InitialWave, GroundWar.LandingCap(planet, attackingFaction)));
        MarkReserves(defenderUnits, GroundBattleRules.InitialWave + 1);
    }

    public static void MarkReserves(List<GroundUnitToken> units, int wave)
    {
        for (int i = 0; i < units.Count; i++) units[i].reserve = i >= wave;
    }

    public void Finish(bool attackerVictory, bool retreated)
    {
        finished = true;
        attackerWon = attackerVictory;
        attackerRetreated = retreated;
    }
}
