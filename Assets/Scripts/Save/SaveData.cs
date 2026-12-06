using System.Collections.Generic;

// A saved campaign, as plain data for JSON. Factions and ships are stored by asset name (Unity object
// references don't survive between sessions); planets and fleets by their names in the galactic map.
[System.Serializable]
public class SaveData
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public string displayName;
    public string campaignId;     // Which campaign this is (its battle replays are filed under it).
    public string campaignStarted;
    public string savedAt;        // ISO 8601, local time.
    public string mapSignature;   // Detects saves from a different galaxy layout.
    public string playerFaction;
    public int difficulty;
    public float galacticTime;
    public float taxTimer;
    public List<DefensePlans.Assignment> defensePlans = new List<DefensePlans.Assignment>();
    public List<StandingOrders.Order> standingOrders = new List<StandingOrders.Order>();
    public List<string> heroesJoined = new List<string>();
    public List<string> heroesFallen = new List<string>();
    public List<string> groundHeroesFallen = new List<string>();
    public List<Rivals.Dossier> rivals = new List<Rivals.Dossier>(); // what each warlord admiral remembers
    public Eras.State era = new Eras.State();
    public List<string> eraEvents = new List<string>();
    public List<HeroProgress.Record> heroProgress = new List<HeroProgress.Record>();

    // Shown in the save list.
    public int playerPlanets;
    public int playerShips;
    public int playerCredits;

    public List<PlanetSave> planets = new List<PlanetSave>();
    public List<FleetSave> fleets = new List<FleetSave>();
    public List<TreasurySave> treasuries = new List<TreasurySave>();
    public List<IntelSave> playerIntel = new List<IntelSave>();
    public List<SpyProbes.Probe> probes = new List<SpyProbes.Probe>();       // every faction's spy probes
    public List<SpyProbes.Order> probeOrders = new List<SpyProbes.Order>();
    public List<BrainSave> brains = new List<BrainSave>();
}

[System.Serializable]
public class PlanetSave
{
    public string name;
    public string owner;
    public bool hasTaxOffice;
    public bool hasCapitalShipyard;
    public int shipyardTier; // 0 in saves from before tiers (= Shipyards.LegacyTier)
    public bool hasBattleStation;
    public int minefieldLevel = -1;
    public bool pendingStation;
    public int pendingYardTier;
    public float constructionRemaining;
    public float constructionTotal;
    public List<BuildSave> buildQueue = new List<BuildSave>();
    public List<SectorSave> sectors = new List<SectorSave>();
    public List<RegimentOrderSave> regimentQueue = new List<RegimentOrderSave>();
}

[System.Serializable]
public class SectorSave
{
    public int kind;
    public int index = -1;
    public string name;
    public bool capital;
    public List<int> slotKinds = new List<int>();
    public List<float> slotProgress = new List<float>();
    public string owner;
    public List<ArmySave> troops = new List<ArmySave>();
    public int ruinedMask;
    public float repairTimer;
    public float avanti;
    public float humans;
    public float captives;
    public float unrest;
    public float revolt;
    public float siegeTime;
    public float deportProgress;
    public bool deporting;
    public string captiveHero;
    public bool peopled;
    public float bombardment;
}

[System.Serializable]
public class ArmySave
{
    public string type;
    public string name;
    public float strength;
    public int xp;
    public string hero;
}

[System.Serializable]
public class RegimentOrderSave
{
    public string type;
    public float remainingTime;
    public string hero;
    public int region = -1;
    public string deliverTo;
}

[System.Serializable]
public class BuildSave
{
    public string ship;
    public float remainingTime;
    public string deliverTo;
}

[System.Serializable]
public class FleetSave
{
    public string name;
    public string faction;
    public string planet;
    public List<string> roster = new List<string>();
    // Parallel to roster: each ship's own name and hero id (older saves have neither - names are generated).
    public List<string> names = new List<string>();
    public List<string> heroes = new List<string>();
    public List<int> xp = new List<int>(); // Parallel to roster: veterancy (older saves have none = green).
    public List<string> armyTypes = new List<string>();
    public List<string> armyNames = new List<string>();
    public List<float> armyStrengths = new List<float>();
    public List<int> armyXp = new List<int>();
    public List<string> armyHeroes = new List<string>();
    public GalacticFleet.TravelState travel;
}

[System.Serializable]
public class TreasurySave
{
    public string faction;
    public int currency;
}

[System.Serializable]
public class IntelSave
{
    public string planet;
    public float seenAt;
    public string owner;
    public bool hasTaxOffice;
    public bool hasCapitalShipyard;
    public bool hasBattleStation;
    public List<SightingSave> fleets = new List<SightingSave>();
}

[System.Serializable]
public class SightingSave
{
    public string faction;
    public int ships;
    public float power;
}

// An AI empire's memory: who it hates, what it last saw, what it's attacking and what each fleet is doing.
[System.Serializable]
public class BrainSave
{
    public string faction;
    public float nextThinkAt;
    public List<GrievanceSave> grievances = new List<GrievanceSave>();
    public List<BrainIntelSave> intel = new List<BrainIntelSave>();
    public List<CampaignSave> campaigns = new List<CampaignSave>();
    public List<OrderSave> orders = new List<OrderSave>();
    public List<string> log = new List<string>();
}

[System.Serializable]
public class GrievanceSave
{
    public string faction;
    public float amount;
}

[System.Serializable]
public class BrainIntelSave
{
    public string planet;
    public float power;
    public string faction;
    public float seenAt;
}

[System.Serializable]
public class CampaignSave
{
    public string target;
    public string objectivePlanet;
    public string stagingPlanet;
    public float startedAt;
    public float powerLost;
    public float enemyPowerDestroyed;
    public int planetsTaken;
    public float score;
    public float requiredPower;
    public float stagedPower;
    public bool suspended;
    public float lastProgressAt;
}

[System.Serializable]
public class OrderSave
{
    public string fleet;
    public int kind;
    public string planet;
}

// What the save list shows for each file.
public class SaveSummary
{
    public string slot;
    public string path;
    public SaveData data;
    public System.DateTime savedAt;
    public bool IsAutosave => slot.StartsWith(SaveSystem.AutosavePrefix);
    public bool IsQuicksave => slot == SaveSystem.QuicksaveSlot;
}
