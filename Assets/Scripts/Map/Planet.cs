using System.Collections.Generic;
using UnityEngine;

public enum PlanetSpecial { None, RichWorld, ForgeWorld, FortressWorld, ShipyardNexus, Relay }

public class Planet : MonoBehaviour
{
    public const int FleetSlotCount = 3;

    public static readonly List<Planet> All = new List<Planet>();

    public string planetName;
    public Faction owner;
    public float fleetSlotRadius = 3f;

    public List<Planet> connections = new List<Planet>();

    [Header("Buildings")]
    public const int BaseIncome = 10;
    public const int TaxOfficeCost = 200;
    public const int TaxOfficeIncome = 100;
    public const int CapitalShipyardCost = 1000;
    public const int BattleStationCost = 2000;
    public const int BattleStationRefund = BattleStationCost / 10;

    public bool canBuildCapitalShipyard = true;
    public bool hasTaxOffice;
    public bool hasCapitalShipyard;   // a shipyard of any tier (Shipyards.cs)
    [Tooltip("Shipyard tier: 1 Light Frigate Yard, 2 Heavy Cruiser Yard, 3 Capital Shipyard. 0 with a yard = 2 (a yard from before tiers).")]
    public int shipyardTier;
    public bool hasBattleStation;
    [Tooltip("Ground battles are fought here. Gas giants never have them; without them, winning orbit takes the planet.")]
    public bool hasGroundBattles = true;
    public const int MaxStartingGarrison = 6;
    [Min(0)] public int startingGarrison;
    public PlanetSpecial special;
    public const int MaxMinefield = 3;
    public const int MinefieldCost = 600;
    [Range(0, MaxMinefield)] public int minefieldLevel;

    public const string StargateWorld = "Orion";
    public const float StargateDowntime = 600f;
    public const int StargateIncome = 150;
    public const int RichWorldIncome = 100;
    public const float ForgeBuildSpeed = 1.3f;
    public const float FortressDefenseBonus = 0.25f;
    public const float NexusConstructionSpeed = 2f;
    [System.NonSerialized] public float stargateDownUntil = float.NegativeInfinity;

    public bool HasStargate => planetName == StargateWorld;
    public bool StargateActive => HasStargate && Eras.Now >= stargateDownUntil;
    public void DisableStargate() => stargateDownUntil = Eras.Now + StargateDowntime;
    public int Income => BaseIncome + (hasTaxOffice ? TaxOfficeIncome : 0) + (special == PlanetSpecial.RichWorld ? RichWorldIncome : 0) + (HasStargate ? StargateIncome : 0);

    public static string SpecialName(PlanetSpecial special) => special switch
    {
        PlanetSpecial.RichWorld => "Rich World",
        PlanetSpecial.ForgeWorld => "Forge World",
        PlanetSpecial.FortressWorld => "Fortress World",
        PlanetSpecial.ShipyardNexus => "Shipyard Nexus",
        PlanetSpecial.Relay => "Relay Station",
        _ => ""
    };

    public static string SpecialEffect(PlanetSpecial special) => special switch
    {
        PlanetSpecial.RichWorld => $"+{RichWorldIncome} credits a cycle",
        PlanetSpecial.ForgeWorld => $"Ships build {(ForgeBuildSpeed - 1f) * 100f:0}% faster",
        PlanetSpecial.FortressWorld => $"+{FortressDefenseBonus * 100f:0}% ground defence",
        PlanetSpecial.ShipyardNexus => "Yards build and upgrade twice as fast",
        PlanetSpecial.Relay => "Sees two jumps out",
        _ => ""
    };
    public List<ShipBuildOrder> shipBuildQueue = new List<ShipBuildOrder>();

    public bool GroundBattlesEnabled => hasGroundBattles && Appearance.archetype != PlanetArchetype.GasGiant;

    public bool IsShipyardSite => canBuildCapitalShipyard || hasCapitalShipyard;

    // 0 without a yard, else 1-3.
    public int ShipyardTier => !hasCapitalShipyard ? 0 : shipyardTier <= 0 ? Shipyards.LegacyTier : Mathf.Min(shipyardTier, Shipyards.MaxTier);

    public void SetShipyard(int tier)
    {
        hasCapitalShipyard = tier > 0;
        shipyardTier = Mathf.Clamp(tier, 0, Shipyards.MaxTier);
    }

    public const float StationBuildTime = 90f;
    public const float ShipyardBuildTime = 75f;
    public const float ShipyardUpgradeTime = 60f;
    public const float ContestedLockout = 60f;

    [System.NonSerialized] public bool pendingStation;
    [System.NonSerialized] public int pendingYardTier;
    [System.NonSerialized] public float constructionRemaining;
    [System.NonSerialized] public float constructionTotal;
    [System.NonSerialized] public float lastHostileAt = float.NegativeInfinity;

    public bool UnderConstruction => pendingStation || pendingYardTier > 0;
    public float LockoutLeft => Mathf.Max(0f, ContestedLockout - (Time.time - lastHostileAt));

    public void StartStation()
    {
        pendingStation = true;
        constructionTotal = constructionRemaining = StationBuildTime;
    }

    public void StartShipyard(int tier)
    {
        pendingYardTier = Mathf.Clamp(tier, 1, Shipyards.MaxTier);
        constructionTotal = constructionRemaining = (tier <= 1 ? ShipyardBuildTime : ShipyardUpgradeTime) / (special == PlanetSpecial.ShipyardNexus ? NexusConstructionSpeed : 1f);
    }

    public int ConstructionCost => pendingStation ? BattleStationCost
        : pendingYardTier == 1 ? Shipyards.BuildCost
        : pendingYardTier > 1 ? Shipyards.UpgradeCost(pendingYardTier - 1) : 0;

    public void RefundConstruction(Faction builder)
    {
        if (!UnderConstruction) return;
        int cost = ConstructionCost;
        string what = pendingStation ? "battle station" : Shipyards.Name(pendingYardTier);
        CancelConstruction();
        if (builder == null || cost <= 0 || GalacticState.Instance == null) return;
        GalacticState.Instance.AddCurrency(builder, cost);
        if (Strength.IsPlayer(builder)) Toast.Show($"{planetName} fell before its {what} was finished - {cost} credits refunded.");
    }

    public void CancelConstruction()
    {
        pendingStation = false;
        pendingYardTier = 0;
        constructionRemaining = constructionTotal = 0f;
    }

    public void AdvanceConstruction(float deltaTime)
    {
        if (!UnderConstruction || GroundCampaign.OrbitDenied(this) || HostileInOrbit()) return;
        constructionRemaining -= deltaTime;
        if (constructionRemaining > 0f) return;
        bool station = pendingStation;
        int tier = pendingYardTier;
        CancelConstruction();
        if (station) hasBattleStation = true;
        if (tier > 0) SetShipyard(tier);
        if (Strength.IsPlayer(owner)) Toast.Show($"{(station ? "Battle station" : Shipyards.Name(tier))} completed at {planetName}.");
    }

    public bool HostileInOrbit()
    {
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet != null && fleet.faction != owner && fleet.ships.Count > 0 && fleet.IsPresentAt(this)) return true;
        }
        return false;
    }

    public static void TickConstruction(float deltaTime)
    {
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet == null || fleet.ships.Count == 0 || fleet.currentPlanet == null) continue;
            Planet at = fleet.currentPlanet;
            if (fleet.faction != at.owner && fleet.IsPresentAt(at)) at.lastHostileAt = Time.time;
        }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            if (All[i] != null && All[i].UnderConstruction) All[i].AdvanceConstruction(deltaTime);
        }
    }

    private readonly GalacticFleet[] fleetSlots = new GalacticFleet[FleetSlotCount];

    [System.NonSerialized] private List<Sector> sectors;
    [System.NonSerialized] public List<RegimentOrder> regimentQueue = new List<RegimentOrder>();

    public List<Sector> Sectors
    {
        get
        {
            sectors ??= GroundWar.Generate(this);
            return sectors;
        }
        set => sectors = value;
    }

    [Header("Ownership Visual")]
    public MeshRenderer ownershipRing;
    public Color unclaimedColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);

    [Header("Appearance")]
    [Tooltip("Set by the Galactic Map Generator. Planets that were never generated get a look derived from their name.")]
    public PlanetAppearance appearance = new PlanetAppearance();

    private static readonly int ColorID = Shader.PropertyToID("_Color");
    private MaterialPropertyBlock ringProperties;
    private PlanetAppearance nameDerivedAppearance;
    private string nameDerivedFor;

    public PlanetAppearance Appearance
    {
        get
        {
            // A look saved under a world type that no longer exists (e.g. Ecumenopolis) falls back to a fresh one.
            bool valid = appearance != null && appearance.generated && System.Enum.IsDefined(typeof(PlanetArchetype), appearance.archetype);
            if (valid) return appearance;

            if (nameDerivedAppearance == null || nameDerivedFor != planetName)
            {
                nameDerivedAppearance = PlanetArchetypes.ForName(planetName);
                nameDerivedFor = planetName;
            }
            return nameDerivedAppearance;
        }
    }

    private void OnEnable()
    {
        All.Add(this);

        if (GetComponent<PlanetVisual>() == null)
        {
            gameObject.AddComponent<PlanetVisual>();
        }
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    private void Start()
    {
        UpdateOwnershipVisual();
    }

    public static int CountBattleStations(Faction faction)
    {
        int count = 0;
        foreach (Planet planet in All)
        {
            if ((planet.hasBattleStation || planet.pendingStation) && planet.owner == faction) count++;
        }
        return count;
    }

    public static bool BattleStationLimitReached(Faction faction)
    {
        return faction == null || CountBattleStations(faction) >= faction.maxBattleStations;
    }

    public bool DemolishBattleStation()
    {
        if (!hasBattleStation) return false;

        hasBattleStation = false;
        GalacticState.Instance?.AddCurrency(owner, BattleStationRefund);
        return true;
    }

    private void OnValidate()
    {
        UpdateOwnershipVisual();
    }

    public void SetOwnership(Faction newOwner)
    {
        owner = newOwner;
        UpdateOwnershipVisual();
    }

    public void Capture(Faction newOwner)
    {
        Faction previousOwner = owner;
        if (previousOwner == newOwner) return;

        shipBuildQueue.Clear();
        minefieldLevel = 0;
        RefundConstruction(previousOwner);
        SetOwnership(newOwner);
        GroundWar.OnPlanetCaptured(this, newOwner);

        // The losing side's fleets and convoys still on their way here turn for a world they hold instead
        // (player and AI alike); only those already on the last lane in carry on.
        if (previousOwner != null)
        {
            foreach (GalacticFleet fleet in GalacticFleet.All.ToArray())
            {
                if (fleet != null && fleet.faction == previousOwner) fleet.RedirectFromLost(this);
            }
        }

        GalacticEvents.RaisePlanetCaptured(this, previousOwner, newOwner);
    }

    public void UpdateOwnershipVisual()
    {
        if (ownershipRing == null) return;

        ringProperties ??= new MaterialPropertyBlock();
        ownershipRing.GetPropertyBlock(ringProperties);
        ringProperties.SetColor(ColorID, owner != null ? owner.color : unclaimedColor);
        ownershipRing.SetPropertyBlock(ringProperties);
    }

    public bool IsConnectedTo(Planet other)
    {
        return other != null && connections.Contains(other);
    }

    // The planet's own parking spot, just below it inside the ring of fleet spots: spy probes park here
    // (SpyProbes.cs), and ground units will later.
    public Vector3 PlanetSpotPosition => transform.position + Vector3.back * fleetSlotRadius * 0.62f;

    public Vector3 GetSlotPosition(int slot)
    {
        float angle = (360f / FleetSlotCount) * slot;
        Vector3 offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * fleetSlotRadius;
        return transform.position + offset;
    }

    // Where a fleet waits when every parking slot is taken: outside the ring of slots, between them, never on
    // the planet (or its ownership ring). Each such fleet here gets its own spot.
    public Vector3 GetOverflowPosition(GalacticFleet fleet)
    {
        int index = 0;
        foreach (GalacticFleet other in GalacticFleet.All)
        {
            if (other == fleet) break;
            if (other == null || other.ships.Count == 0 || other.currentPlanet != this || !other.IsPresentAt(this)) continue;
            bool slotted = false;
            for (int i = 0; i < fleetSlots.Length; i++) if (fleetSlots[i] == other) slotted = true;
            if (!slotted) index++;
        }
        float angle = 180f / FleetSlotCount + (360f / FleetSlotCount) * (index % FleetSlotCount);
        float radius = fleetSlotRadius * (1.4f + 0.4f * (index / FleetSlotCount));
        return transform.position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
    }

    public int ClaimSlot(GalacticFleet fleet, int preferredSlot = -1)
    {
        for (int i = 0; i < fleetSlots.Length; i++)
        {
            if (fleetSlots[i] == fleet) return i;
        }

        if (preferredSlot >= 0 && preferredSlot < fleetSlots.Length && fleetSlots[preferredSlot] == null)
        {
            fleetSlots[preferredSlot] = fleet;
            return preferredSlot;
        }

        for (int i = 0; i < fleetSlots.Length; i++)
        {
            if (fleetSlots[i] == null)
            {
                fleetSlots[i] = fleet;
                return i;
            }
        }

        return -1;
    }

    // For a fleet that has actually arrived: a free slot, or else one only reserved by a fleet still on its
    // way here (that fleet loses the reservation and claims again when it arrives). A fleet that's here
    // should never be left without a slot while one is merely spoken for - slotless fleets are invisible to
    // everything that looks for fleets by slot (battles, tooltips, the AI).
    public int ClaimSlotOnArrival(GalacticFleet fleet)
    {
        int slot = ClaimSlot(fleet);
        if (slot >= 0) return slot;

        for (int i = 0; i < fleetSlots.Length; i++)
        {
            GalacticFleet holder = fleetSlots[i];
            if (holder == null || holder == fleet || holder.IsPresentAt(this)) continue;
            holder.LoseReservation(this);
            fleetSlots[i] = fleet;
            return i;
        }
        return -1;
    }

    // Every fleet actually here: the parked ones in slot order, then any that arrived when every slot was taken.
    public List<GalacticFleet> FleetsPresent()
    {
        List<GalacticFleet> present = new List<GalacticFleet>();
        for (int i = 0; i < fleetSlots.Length; i++)
        {
            GalacticFleet fleet = fleetSlots[i];
            if (fleet != null && fleet.IsPresentAt(this) && !present.Contains(fleet)) present.Add(fleet);
        }
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet != null && fleet.ships.Count > 0 && fleet.IsPresentAt(this) && !present.Contains(fleet)) present.Add(fleet);
        }
        return present;
    }

    public void ReleaseSlot(GalacticFleet fleet)
    {
        for (int i = 0; i < fleetSlots.Length; i++)
        {
            if (fleetSlots[i] == fleet)
            {
                fleetSlots[i] = null;
            }
        }
    }

    public GalacticFleet GetFleetInSlot(int slot)
    {
        return fleetSlots[slot];
    }

    public int FindFreeSlot()
    {
        for (int i = 0; i < fleetSlots.Length; i++)
        {
            if (fleetSlots[i] == null) return i;
        }
        return -1;
    }

    public int SlotOf(GalacticFleet fleet)
    {
        for (int i = 0; i < fleetSlots.Length; i++)
        {
            if (fleetSlots[i] == fleet) return i;
        }
        return -1;
    }

    public bool MoveFleetToSlot(GalacticFleet fleet, int slot)
    {
        if (slot < 0 || slot >= fleetSlots.Length) return false;
        if (fleetSlots[slot] != null && fleetSlots[slot] != fleet) return false;

        ReleaseSlot(fleet);
        fleetSlots[slot] = fleet;
        return true;
    }

    public static Planet FindNearestSlot(Vector3 point, float maxDistance, out int slot)
    {
        Planet nearest = null;
        slot = -1;
        float best = maxDistance * maxDistance;

        foreach (Planet planet in All)
        {
            for (int i = 0; i < FleetSlotCount; i++)
            {
                Vector3 offset = planet.GetSlotPosition(i) - point;
                offset.y = 0f;
                float distance = offset.sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = planet;
                    slot = i;
                }
            }
        }

        return nearest;
    }

    public void ForceClaimSlot(GalacticFleet fleet, int slot)
    {
        fleetSlots[slot] = fleet;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = owner != null ? owner.color : Color.gray;
        Gizmos.DrawWireSphere(transform.position, 1f);

        if (IsShipyardSite)
        {
            Gizmos.color = new Color(1f, 0.6f, 0f, 0.9f);
            Gizmos.DrawWireCube(transform.position, Vector3.one * 2.4f);
        }

        Gizmos.color = new Color(0f, 1f, 1f, 0.4f);
        foreach (Planet connection in connections)
        {
            if (connection != null)
            {
                Gizmos.DrawLine(transform.position, connection.transform.position);
            }
        }

        Gizmos.color = new Color(1f, 1f, 0f, 0.6f);
        for (int i = 0; i < FleetSlotCount; i++)
        {
            Gizmos.DrawWireSphere(GetSlotPosition(i), 0.5f);
        }
    }
}
