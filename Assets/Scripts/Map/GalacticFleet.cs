using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GalacticFleet : MonoBehaviour
{
    public static readonly List<GalacticFleet> All = new List<GalacticFleet>();

    [Header("Roster")]
    // The fleet's individual ships (each with its own name; heroes ride here too). Built from the authored
    // `roster` below when the fleet first appears, then carried through battles, saves and scene changes.
    [System.NonSerialized] public List<ShipEntry> ships = new List<ShipEntry>();

    // Ship classes as laid out in the scene/prefab (the map's starting fleets). Kept under its original
    // serialized name and type so existing scene data loads unchanged; only used to seed `ships`.
    [SerializeField] private List<Ship> roster = new List<Ship>();

    // For editor tools that lay out starting fleets (the authored classes, not the live ships).
    public List<Ship> AuthoredRoster => roster;

    private void SeedShips()
    {
        if (ships.Count > 0 || roster == null || roster.Count == 0) return;
        foreach (Ship type in roster)
        {
            if (type != null) ships.Add(ShipEntry.New(type, faction));
        }
    }

    [Header("Map state")]
    public Faction faction;
    public Planet currentPlanet;
    public float travelSpeed = 5f;
    public float stopoverDuration = 0.75f;
    public bool preferFriendlyRoute = true;
    public float postBattleHoldDuration = 5f;

    // Production deliveries: ships collecting at a shipyard until its share of the order is done, then
    // sent to this planet (by name). Null for ordinary fleets.
    public string pendingDelivery;
    // A convoy on its way to a build order's destination (set when it leaves the yard, cleared on arrival).
    public string deliveringTo;

    [System.NonSerialized] public string launchedFrom;

    public bool IsTraveling { get; private set; }
    public bool IsHolding => holdTimer > 0f;
    public bool AwaitingBattle { get; set; }
    public bool CanTakeOrders => !IsTraveling && !IsHolding && !AwaitingBattle && currentPlanet != null;
    public float HoldTimeRemaining => Mathf.Max(0f, holdTimer);
    public Planet Destination => IsTraveling && route.Count > 0 ? route[route.Count - 1] : null;
    public Planet NextWaypoint => IsTraveling && routeIndex < route.Count ? route[routeIndex] : null;
    public bool IsRevealed { get; private set; } = true;

    private Renderer[] revealRenderers;
    private Collider[] revealColliders;
    private Canvas[] revealCanvases;

    // Everything about a fleet's movement that isn't obvious from its planet - so a save, or a trip into
    // battle and back, leaves fleets exactly where they were: mid-jump, stopped over, or holding.
    [System.Serializable]
    public class TravelState
    {
        public bool traveling;
        public List<string> route = new List<string>();
        public int routeIndex;
        public int finalSlot = -1;
        public bool stoppedOver;
        public float stopoverTimer;
        public float holdTimer;
        public Vector3 position;
        public int parkedSlot = -1;
        public string pendingDelivery;
        public string deliveringTo;
    }

    public TravelState CaptureTravel()
    {
        TravelState state = new TravelState
        {
            traveling = IsTraveling,
            routeIndex = routeIndex,
            finalSlot = finalSlot,
            stoppedOver = isStoppedOver,
            stopoverTimer = stopoverTimer,
            holdTimer = holdTimer,
            position = transform.position,
            parkedSlot = currentPlanet != null ? currentPlanet.SlotOf(this) : -1,
            pendingDelivery = pendingDelivery,
            deliveringTo = deliveringTo
        };
        foreach (Planet stop in route)
        {
            state.route.Add(stop != null ? stop.planetName : "");
        }
        return state;
    }

    // Puts the fleet back as captured. Call after it has been placed at its current planet.
    public void RestoreTravel(TravelState state, System.Func<string, Planet> findPlanet)
    {
        if (state == null) return;

        holdTimer = state.holdTimer;
        pendingDelivery = string.IsNullOrEmpty(state.pendingDelivery) ? null : state.pendingDelivery;
        deliveringTo = string.IsNullOrEmpty(state.deliveringTo) ? null : state.deliveringTo;

        if (!state.traveling)
        {
            if (currentPlanet != null && state.parkedSlot >= 0 && currentPlanet.SlotOf(this) != state.parkedSlot)
            {
                MoveToSlot(state.parkedSlot);
            }
            return;
        }

        List<Planet> restored = new List<Planet>();
        foreach (string stop in state.route)
        {
            Planet planet = findPlanet(stop);
            if (planet == null) return; // Map changed under the save - leave the fleet parked.
            restored.Add(planet);
        }
        if (restored.Count < 2) return;

        currentPlanet?.ReleaseSlot(this);
        route = restored;
        routeIndex = Mathf.Clamp(state.routeIndex, 1, route.Count - 1);
        isStoppedOver = state.stoppedOver;
        stopoverTimer = state.stopoverTimer;
        transform.position = state.position;

        Planet destination = route[route.Count - 1];
        finalSlot = destination.ClaimSlot(this, state.finalSlot);
        if (isStoppedOver && currentPlanet != null) currentPlanet.ClaimSlot(this);
        IsTraveling = true;
    }

    public bool IsPresentAt(Planet planet)
    {
        return planet != null && currentPlanet == planet && (!IsTraveling || isStoppedOver || (!AwaitingBattle && Destination == planet && routeIndex >= route.Count - 1));
    }

    private float holdTimer;

    private List<Planet> route = new List<Planet>();
    private int routeIndex;
    private int finalSlot = -1;
    private bool isStoppedOver;
    public bool IsStoppedOver => isStoppedOver;
    private float stopoverTimer;

    private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorID = Shader.PropertyToID("_Color");
    private MaterialPropertyBlock factionProperties;

    private FleetMapIcon mapIcon;

    private void Awake()
    {
        SeedShips();
        mapIcon = GetComponent<FleetMapIcon>();
        if (mapIcon == null) mapIcon = gameObject.AddComponent<FleetMapIcon>();
    }

    private void OnEnable()
    {
        All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    public void SetRevealed(bool revealed)
    {
        if (revealed == IsRevealed) return;

        IsRevealed = revealed;
        revealRenderers ??= GetComponentsInChildren<Renderer>(true);
        revealColliders ??= GetComponentsInChildren<Collider>(true);
        revealCanvases ??= GetComponentsInChildren<Canvas>(true);

        foreach (Renderer part in revealRenderers)
        {
            if (part != null) part.enabled = revealed;
        }
        foreach (Collider part in revealColliders)
        {
            if (part != null) part.enabled = revealed;
        }
        foreach (Canvas part in revealCanvases)
        {
            if (part != null) part.enabled = revealed;
        }
    }

    private void Start()
    {
        UpdateFactionVisual();

        if (currentPlanet != null && !IsTraveling)
        {
            SnapToPlanet(currentPlanet);
        }
    }

    private void OnValidate()
    {
        UpdateFactionVisual();
    }

    private void Update()
    {
        if (AwaitingBattle) return;

        if (holdTimer > 0f)
        {
            holdTimer -= Time.deltaTime;
        }

        if (!IsTraveling) return;

        WatchRoute();
        if (!IsTraveling) return;

        if (isStoppedOver)
        {
            stopoverTimer -= Time.deltaTime;
            if (stopoverTimer <= 0f)
            {
                isStoppedOver = false;
                DepartCurrentWaypoint();
            }
            return;
        }

        Planet target = route[routeIndex];
        bool isFinalHop = routeIndex == route.Count - 1;
        Vector3 targetPosition = isFinalHop && finalSlot >= 0 ? target.GetSlotPosition(finalSlot) : target.transform.position;

        transform.position = Vector3.MoveTowards(transform.position, targetPosition, travelSpeed * Time.deltaTime);

        if (Vector3.Distance(transform.position, targetPosition) <= 0.05f)
        {
            ArriveAtWaypoint(target, isFinalHop);
        }
    }

    public bool TrySetDestination(Planet planet, int preferredSlot = -1, System.Func<Planet, bool> avoid = null)
    {
        if (IsTraveling || IsHolding || currentPlanet == null || planet == null)
        {
            return false;
        }

        if (planet == currentPlanet)
        {
            // Re-parking at the same planet - just claim a fresh slot, no travel needed.
            currentPlanet.ReleaseSlot(this);
            int slot = currentPlanet.ClaimSlot(this, preferredSlot);
            transform.position = slot >= 0 ? currentPlanet.GetSlotPosition(slot) : currentPlanet.GetOverflowPosition(this);
            return true;
        }

        List<Planet> path = PlanRoute(planet, avoid);
        if (path.Count < 2)
        {
            return false; // No hyperspace route exists to that planet (that keeps clear of what we must avoid).
        }

        currentPlanet.ReleaseSlot(this);
        launchedFrom = currentPlanet != null ? currentPlanet.planetName : null;
        route = path;
        routeIndex = 1; // route[0] is the planet we're departing from.
        finalSlot = planet.ClaimSlot(this, preferredSlot);
        IsTraveling = true;
        return true;
    }

    public bool CanReorganizeWith(GalacticFleet other)
    {
        if (other == null || other == this || other.faction != faction) return false;
        if (currentPlanet == null || other.currentPlanet != currentPlanet) return false;
        return !IsTraveling && !other.IsTraveling && !AwaitingBattle && !other.AwaitingBattle;
    }

    public bool MergeInto(GalacticFleet target)
    {
        if (!CanReorganizeWith(target)) return false;

        target.ships.AddRange(ships); // The target keeps its lead ship.
        target.EnsureValidLead();
        ships.Clear();
        currentPlanet.ReleaseSlot(this);
        Destroy(gameObject);
        return true;
    }

    public bool MoveToSlot(int slot)
    {
        if (IsTraveling || AwaitingBattle || currentPlanet == null) return false;
        if (!currentPlanet.MoveFleetToSlot(this, slot)) return false;

        transform.position = currentPlanet.GetSlotPosition(slot);
        return true;
    }

    public List<Planet> PlanRoute(Planet planet, System.Func<Planet, bool> avoid = null)
    {
        if (currentPlanet == null || planet == null) return new List<Planet>();
        return GalacticPathfinder.FindPath(currentPlanet, planet, preferFriendlyRoute ? faction : null, avoid);
    }

    public float EstimateTravelTime(List<Planet> path)
    {
        if (path == null || path.Count < 2 || travelSpeed <= 0f) return 0f;

        float distance = Vector3.Distance(transform.position, path[1].transform.position);
        for (int i = 1; i < path.Count - 1; i++)
        {
            distance += Vector3.Distance(path[i].transform.position, path[i + 1].transform.position);
        }

        return distance / travelSpeed + Mathf.Max(0, path.Count - 2) * stopoverDuration;
    }

    public float RemainingTravelTime()
    {
        if (!IsTraveling || travelSpeed <= 0f || routeIndex >= route.Count) return 0f;

        float distance = Vector3.Distance(transform.position, route[routeIndex].transform.position);
        for (int i = routeIndex; i < route.Count - 1; i++)
        {
            distance += Vector3.Distance(route[i].transform.position, route[i + 1].transform.position);
        }

        int stopoversLeft = Mathf.Max(0, route.Count - 1 - routeIndex - (isStoppedOver ? 1 : 0));
        return distance / travelSpeed + stopoversLeft * stopoverDuration + (isStoppedOver ? stopoverTimer : 0f);
    }

    // Roster position 0 is the lead ship - the one that deploys first when this fleet attacks.
    public ShipEntry LeadShip => ships.Count > 0 ? ships[0] : null;

    public bool TransferShipTo(ShipEntry ship, GalacticFleet destination, int index = -1)
    {
        int from = ships.IndexOf(ship);
        return from >= 0 && destination != this && MoveShips(new List<int> { from }, destination, index);
    }

    // Moves the ships at the given roster positions into destination (which may be this fleet) so they
    // start at roster position index (-1 = the end). Index 0 makes the first moved ship the lead.
    public bool MoveShips(List<int> fromIndices, GalacticFleet destination, int index = -1)
    {
        if (destination == null || fromIndices == null || fromIndices.Count == 0) return false;
        if (IsTraveling || destination.IsTraveling) return false;
        if (destination.faction != faction) return false; // Can't reorganize ships across factions.
        if (currentPlanet == null || currentPlanet != destination.currentPlanet) return false;

        List<int> sorted = new List<int>(fromIndices);
        sorted.Sort();
        if (sorted[0] < 0 || sorted[sorted.Count - 1] >= ships.Count) return false;

        List<ShipEntry> moving = sorted.ConvertAll(i => ships[i]);
        bool sameFleet = destination == this;
        int othersInDestination = sameFleet ? ships.Count - moving.Count : destination.ships.Count;
        if (index == 0 && othersInDestination > 0 && !moving[0].CanLead) return false; // Squadrons can't lead.

        if (sameFleet && index >= 0)
        {
            if (sorted.Count == 1 && sorted[0] == index) return false; // Dropped back where it was.
            index -= sorted.FindAll(i => i < index).Count; // Account for the ships lifted out ahead of the target.
        }

        for (int i = sorted.Count - 1; i >= 0; i--)
        {
            ships.RemoveAt(sorted[i]);
        }

        List<ShipEntry> target = destination.ships;
        if (index < 0 || index > target.Count) index = target.Count;
        target.InsertRange(index, moving);
        destination.EnsureValidLead();

        if (sameFleet) return true;

        if (ships.Count == 0)
        {
            currentPlanet.ReleaseSlot(this);
            Destroy(gameObject);
        }
        else
        {
            EnsureValidLead();
        }

        return true;
    }

    // Keeps a squadron from ending up in the lead spot (e.g. after the old lead was moved away).
    public void EnsureValidLead()
    {
        if (ships.Count < 2 || ships[0] == null || ships[0].CanLead) return;

        int capital = ships.FindIndex(ship => ship != null && ship.CanLead);
        if (capital <= 0) return;

        ShipEntry lead = ships[capital];
        ships.RemoveAt(capital);
        ships.Insert(0, lead);
    }

    public void RemoveShip(ShipEntry ship)
    {
        if (!ships.Remove(ship)) return;

        if (ships.Count == 0)
        {
            currentPlanet?.ReleaseSlot(this);
            Destroy(gameObject);
        }
    }

    public void PlaceAt(Planet planet)
    {
        if (planet == null) return;

        currentPlanet?.ReleaseSlot(this);
        currentPlanet = planet;
        SnapToPlanet(planet);
    }

    private void ArriveAtWaypoint(Planet planet, bool isFinalHop)
    {
        currentPlanet = planet;

        if (!isFinalHop)
        {
            // Brief stopover parking while passing through - on the slot, not the planet itself.
            int stopoverSlot = planet.ClaimSlotOnArrival(this);
            transform.position = stopoverSlot >= 0 ? planet.GetSlotPosition(stopoverSlot) : planet.GetOverflowPosition(this);
        }

        if (TryStartBattle(planet))
        {
            return; // Battle scene is loading - stop right here, mid-route.
        }

        TryCapturePlanet(planet, isFinalHop);

        if (isFinalHop)
        {
            if (finalSlot < 0)
            {
                // A slot may have freed up during the trip, or be only reserved by a fleet still on its way.
                finalSlot = planet.ClaimSlotOnArrival(this);
                if (finalSlot >= 0)
                {
                    transform.position = planet.GetSlotPosition(finalSlot);
                }
            }

            if (finalSlot < 0 && MergeIntoParkedFleet(planet))
            {
                return; // Absorbed into one of our fleets already parked there - this fleet object is gone.
            }
            if (finalSlot < 0) transform.position = planet.GetOverflowPosition(this); // Not on the planet itself.

            IsTraveling = false;
            route.Clear();
            routeIndex = 0;
            finalSlot = -1;
            deliveringTo = null; // Delivered (or, if this wasn't the destination, no longer a delivery).
        }
        else
        {
            isStoppedOver = true;
            stopoverTimer = stopoverDuration;
        }
    }

    // No slot left at all: join one of our own fleets parked here (any slot), rather than sit slotless.
    private bool MergeIntoParkedFleet(Planet planet)
    {
        for (int slot = 0; slot < Planet.FleetSlotCount; slot++)
        {
            GalacticFleet targetFleet = planet.GetFleetInSlot(slot);
            if (targetFleet == null || targetFleet == this || targetFleet.faction != faction || targetFleet.IsTraveling || targetFleet.currentPlanet != planet)
            {
                continue;
            }

            targetFleet.ships.AddRange(ships);
            targetFleet.EnsureValidLead();
            ships.Clear();
            Destroy(gameObject);
            return true;
        }
        return false;
    }

    // Planet.ClaimSlotOnArrival gave our reserved slot at planet to a fleet that got there first; we'll
    // claim again (or merge) when we arrive.
    public void LoseReservation(Planet planet)
    {
        if (IsTraveling && route.Count > 0 && route[route.Count - 1] == planet) finalSlot = -1;
    }

    public void FinishArrival(Planet planet)
    {
        AwaitingBattle = false;
        if (planet == null || !IsTraveling || isStoppedOver || currentPlanet != planet) return;
        ArriveAtWaypoint(planet, Destination == planet);
    }

    private void DepartCurrentWaypoint()
    {
        currentPlanet.ReleaseSlot(this);
        routeIndex++;
    }

    public static System.Func<GalacticFleet, Planet, Faction, bool> FightLive;

    public bool HasBattleAt(Planet planet)
    {
        bool planetIsDefended = planet.owner != faction && planet.owner != null && (planet.hasCapitalShipyard || planet.hasBattleStation || planet.StargateActive);
        return FindOpposingFleet(planet) != null || planetIsDefended;
    }

    private bool TryStartBattle(Planet planet)
    {
        if (!HasBattleAt(planet))
        {
            return false;
        }

        GalacticFleet defender = FindOpposingFleet(planet);
        Faction defendingFaction = defender != null ? defender.faction : planet.owner;
        if (!Strength.IsPlayer(faction) && !Strength.IsPlayer(defendingFaction))
        {
            if (FightLive != null && BattleContext.Instance != null && FightLive(this, planet, defendingFaction))
            {
                LaunchBattle(planet);
                return true;
            }
            ResolveAutomatically(planet);
            return true;
        }

        AwaitingBattle = true;
        BattlePrompt.Request(this, planet);
        return true;
    }

    public bool ResolveAutomatically(Planet planet)
    {
        AwaitingBattle = false;

        if (!AutoResolver.ResolveAll(this, planet)) return false;

        HaltAt(planet);
        HoldAfterBattle();
        return true;
    }

    public void LaunchBattle(Planet planet)
    {
        AwaitingBattle = false;

        if (BattleContext.Instance == null)
        {
            Debug.LogWarning("No BattleContext in scene - can't hand off fleets to BattleScene.");
            return;
        }

        GalacticState.Instance?.CaptureFromScene();
        BattleContext.Instance.BeginBattle(this, planet);
        SceneManager.LoadScene("BattleScene");
    }

    private void TryCapturePlanet(Planet planet, bool announce)
    {
        if (planet.owner == faction) return;
        if (FindOpposingFleet(planet) != null) return;

        GroundWar.WinOrbit(planet, faction, announce);
    }

    public void HoldAfterBattle()
    {
        holdTimer = postBattleHoldDuration;
    }

    // Neutral defenders hold their home to the death - they never fall back.
    public bool CanRetreat => faction == null || !faction.isNeutral;

    public Planet RetreatFrom(Planet from)
    {
        deliveringTo = null; // Driven off: the delivery's over.
        if (from == null) from = currentPlanet;

        List<Planet> path = CanRetreat ? GalacticPathfinder.FindNearest(from, planet => planet.owner == faction) : new List<Planet>();
        if (path.Count < 2 && CanRetreat)
        {
            path = GalacticPathfinder.FindNearest(from, planet => planet.owner == null || planet.owner.isNeutral);
        }

        if (path.Count < 2)
        {
            ships.Clear();
            Destroy(gameObject);
            return null;
        }

        from.ReleaseSlot(this);
        currentPlanet = from;
        AwaitingBattle = false;
        isStoppedOver = false;
        route = path;
        routeIndex = 1;
        Planet haven = path[path.Count - 1];
        finalSlot = haven.ClaimSlot(this);
        IsTraveling = true;
        return haven;
    }

    // The world this fleet is bound for has just fallen. Unless it is already on the final lane in, it heads
    // for the nearest world its side still holds (never through the lost one). Nowhere to go: it carries on.
    public void RedirectFromLost(Planet lost)
    {
        if (!IsTraveling || AwaitingBattle || route.Count < 2 || Destination != lost) return;
        if (routeIndex >= route.Count - 1 && !isStoppedOver) return; // On the final lane: too late to turn.

        bool Friendly(Planet p) => p != null && p != lost && p.owner == faction;
        Planet next = route[routeIndex]; // Where it is stopped over, or the end of the lane it's on.
        List<Planet> onward = Friendly(next) ? new List<Planet> { next } : GalacticPathfinder.FindNearest(next, Friendly, p => p == lost);
        if (onward.Count == 0) return;

        Planet haven = onward[onward.Count - 1];
        lost.ReleaseSlot(this);

        if (isStoppedOver && onward.Count == 1)
        {
            HaltAt(haven); // Stopped over at a world of its own: stays there.
        }
        else
        {
            List<Planet> rerouted = new List<Planet>();
            if (!isStoppedOver) rerouted.Add(route[routeIndex - 1]); // The lane it's on: finish it.
            rerouted.AddRange(onward);
            route = rerouted;
            routeIndex = isStoppedOver ? 0 : 1; // A stopover moves on to index + 1 when it departs.
            finalSlot = haven.ClaimSlot(this);
        }

        if (!string.IsNullOrEmpty(deliveringTo)) deliveringTo = haven.planetName;
        if (faction != null && faction.isPlayerFaction)
        {
            Toast.Show($"{lost.planetName} has fallen - {name} turns back for {haven.planetName}");
        }
    }

    private List<Planet> checkedRoute;
    private readonly HashSet<Planet> expectedBattles = new HashSet<Planet>();
    private float nextRouteCheck;
    private const float RouteCheckInterval = 0.5f;

    private void WatchRoute()
    {
        if (!IsTraveling || AwaitingBattle || route.Count < 2 || Time.time < nextRouteCheck) return;
        nextRouteCheck = Time.time + RouteCheckInterval;
        if (faction == null || faction.isPlayerFaction || faction.isNeutral) return;

        if (!ReferenceEquals(checkedRoute, route))
        {
            checkedRoute = route;
            expectedBattles.Clear();
            for (int i = Mathf.Max(1, routeIndex); i < route.Count; i++)
            {
                if (route[i] != null && HasBattleAt(route[i])) expectedBattles.Add(route[i]);
            }
            return;
        }

        if (routeIndex >= route.Count - 1 && !isStoppedOver) return;

        int danger = -1;
        for (int i = routeIndex; i < route.Count; i++)
        {
            Planet stop = route[i];
            if (stop == null || expectedBattles.Contains(stop) || !HasBattleAt(stop)) continue;
            danger = i;
            break;
        }
        if (danger < 0) return;

        int earliest = isStoppedOver ? routeIndex : routeIndex - 1;
        int haven = -1;
        for (int k = danger - 1; k >= earliest; k--)
        {
            Planet stop = route[k];
            if (stop != null && stop.owner == faction && !HasBattleAt(stop)) { haven = k; break; }
        }
        if (haven < 0)
        {
            for (int k = danger - 1; k >= earliest; k--)
            {
                if (route[k] != null && !HasBattleAt(route[k])) { haven = k; break; }
            }
        }
        if (haven < 0) return;

        Planet havenPlanet = route[haven];
        Planet destination = Destination;
        if (isStoppedOver && haven == routeIndex)
        {
            HaltAt(havenPlanet);
        }
        else
        {
            if (destination != null && destination != havenPlanet) destination.ReleaseSlot(this);
            List<Planet> rerouted = new List<Planet>();
            if (isStoppedOver)
            {
                rerouted.AddRange(route.GetRange(routeIndex, haven - routeIndex + 1));
                routeIndex = 0;
            }
            else if (haven == routeIndex - 1)
            {
                rerouted.Add(route[routeIndex]);
                rerouted.Add(havenPlanet);
                routeIndex = 1;
            }
            else
            {
                rerouted.AddRange(route.GetRange(routeIndex - 1, haven - routeIndex + 2));
                routeIndex = 1;
            }
            route = rerouted;
            checkedRoute = route;
            finalSlot = havenPlanet.ClaimSlot(this);
        }
        if (!string.IsNullOrEmpty(deliveringTo)) deliveringTo = havenPlanet.planetName;
    }

    // Ends any journey and parks the fleet at this planet (used after a battle it fought in).
    public void HaltAt(Planet planet)
    {
        Planet destination = Destination;
        if (destination != null && destination != planet)
        {
            destination.ReleaseSlot(this);
        }

        IsTraveling = false;
        isStoppedOver = false;
        route.Clear();
        routeIndex = 0;
        finalSlot = -1;

        currentPlanet = planet;
        int slot = planet.ClaimSlot(this);
        transform.position = slot >= 0 ? planet.GetSlotPosition(slot) : planet.GetOverflowPosition(this);
    }

    public GalacticFleet FindOpposingFleet(Planet planet)
    {
        for (int slot = 0; slot < Planet.FleetSlotCount; slot++)
        {
            GalacticFleet occupant = planet.GetFleetInSlot(slot);
            if (occupant != null && occupant.faction != faction && occupant.IsPresentAt(planet))
            {
                return occupant;
            }
        }

        // A fleet that's here without a slot (every slot taken when it arrived) still has to be fought.
        foreach (GalacticFleet fleet in All)
        {
            if (fleet != null && fleet != this && fleet.faction != faction && fleet.ships.Count > 0 && fleet.IsPresentAt(planet))
            {
                return fleet;
            }
        }
        return null;
    }

    private void UpdateFactionVisual()
    {
        factionProperties ??= new MaterialPropertyBlock();
        Color tint = faction != null ? faction.color : Color.gray;

        foreach (MeshRenderer meshRenderer in GetComponentsInChildren<MeshRenderer>())
        {
            if (mapIcon != null && mapIcon.IsIconPart(meshRenderer.transform)) continue; // The map icon tints itself.

            meshRenderer.GetPropertyBlock(factionProperties);
            factionProperties.SetColor(BaseColorID, tint);
            factionProperties.SetColor(ColorID, tint);
            meshRenderer.SetPropertyBlock(factionProperties);
        }
    }

    private void SnapToPlanet(Planet planet)
    {
        int slot = planet.ClaimSlot(this);
        transform.position = slot >= 0 ? planet.GetSlotPosition(slot) : planet.GetOverflowPosition(this);
    }

    private void OnDestroy()
    {
        currentPlanet?.ReleaseSlot(this);
    }
}
