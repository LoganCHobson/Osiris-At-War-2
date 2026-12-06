using System;
using System.Collections.Generic;
using System.Linq;
using Osiris.GrandAdmiral;
using UnityEngine;

public partial class FactionBrain
{
    public enum StrategistMode { Off, Strategist, Teacher }

    public static bool TeacherMode;
    public static bool StrategistSelfPlay;
    public const double StrategistSelfPlayExploration = 0.2;
    public const int MaxAttackCandidates = 3;
    public const int MaxMoveCandidates = 2;
    public const int AttackRadius = 4;
    public const int MoveRadius = 6;
    public const int MergeRadius = 3;
    public const float PendingMergeTimeout = 120f;

    private enum GAOrder { Continue, Hold, Move, Attack, Detach, Merge }

    private struct GAFleetAction
    {
        public GAOrder order;
        public Planet target;
        public GalacticFleet other;
    }

    private struct GAFleetView
    {
        public GalacticFleet fleet;
        public Planet planet;
        public float power;
        public int ships;
        public int transports;
    }

    private enum GABuildKind { Save, Ship, Shipyard, YardUpgrade, Station, TaxOffice, GroundBuilding, Regiment, Probe }

    private class GABuildOption
    {
        public GABuildKind kind;
        public Ship ship;
        public Planet site;
        public int cost;
        public Func<bool> execute;
    }

    private static readonly FleetRole[] StrategistRoles =
        { FleetRole.Line, FleetRole.Screen, FleetRole.Carrier, FleetRole.Fighter, FleetRole.Interceptor, FleetRole.Bomber };

    public StrategistMode Mode { get; private set; }
    public string StrategistIntent { get; private set; } = "";

    private GAStrategistPolicy gaPolicy;
    private GAStrategicState gaState;
    private GACampaignRecord gaRecord;
    private GACampaignRecord.Tick gaTick;
    private float gaSegmentStart;
    private float gaNextTickAt;
    private readonly Dictionary<Planet, float> gaInbound = new Dictionary<Planet, float>();
    private readonly Dictionary<string, (string into, float since)> gaPendingMerge = new Dictionary<string, (string, float)>();
    private readonly Dictionary<string, float> gaLastDecided = new Dictionary<string, float>();
    private readonly List<(string label, Ship ship)> economyDone = new List<(string, Ship)>();
    private Ship lastQueuedShip;

    private readonly Dictionary<string, (GAFleetView view, List<GAFleetAction> actions, Planet destination)> gaTeacherFleets =
        new Dictionary<string, (GAFleetView, List<GAFleetAction>, Planet)>();
    private List<GABuildOption> gaTeacherBuilds;
    private int gaTeacherCredits;

    private StrategistMode ResolveMode()
    {
        GAModel model = GrandAdmiral.Model;
        if (Difficulty.Current == DifficultyLevel.GrandAdmiral && faction.CanBeGrandAdmiral && model?.Galactic != null)
        {
            if (gaPolicy == null || gaPolicy.ModelVersion != model.Version)
            {
                FinishSegment("ongoing");
                gaPolicy = new GAStrategistPolicy(model, UnityEngine.Random.Range(int.MinValue, int.MaxValue),
                    StrategistSelfPlay ? StrategistSelfPlayExploration : (double?)null);
            }
            return StrategistMode.Strategist;
        }
        if (gaPolicy != null)
        {
            FinishSegment("ongoing");
            gaPolicy = null;
        }
        return TeacherMode ? StrategistMode.Teacher : StrategistMode.Off;
    }

    private double Knob(GASpec.Knob knob, double fallback)
    {
        GAModel model = GrandAdmiral.Model;
        return model != null ? model.Knob(knob) : fallback;
    }

    private bool StrategistTickDue => now >= gaNextTickAt;

    private void BeginStrategistTick()
    {
        gaNextTickAt = now + (float)Knob(GASpec.Knob.StrategistTickSeconds, 10);
        if (gaRecord != null && (now - gaSegmentStart >= Knob(GASpec.Knob.SegmentSeconds, 200) || gaRecord.Full)) FinishSegment("ongoing");
        if (gaRecord == null) StartSegment();

        double[] x = StrategicFeatures();
        gaState = gaPolicy != null ? gaPolicy.Evaluate(x) : new GAStrategicState { Features = GAStrategistPolicy.Round(x) };
        FlushTick();
        gaTick = new GACampaignRecord.Tick { Time = now - gaSegmentStart, Features = gaState.Features };

        gaInbound.Clear();
        foreach (GalacticFleet fleet in myFleets)
        {
            Planet destination = fleet.Destination;
            if (destination == null) continue;
            gaInbound.TryGetValue(destination, out float power);
            gaInbound[destination] = power + Strength.Of(fleet);
        }
    }

    private void StrategistThink()
    {
        if (!StrategistTickDue)
        {
            DispatchProbes();
            return;
        }

        BeginStrategistTick();
        PruneOrders();
        RunPendingMerges();
        DecideFleets();
        DecideBuilds();
        DispatchProbes();
        CheckOutcome();
    }

    public bool Recording => gaRecord != null;

    public float ValueShare => TrueValueShare();

    public void EndStrategistRecording()
    {
        if (world == null) return;
        if (IsEliminated) FinishSegment("lost");
        else FinishSegment(TrueValueShare() >= 0.999f ? "won" : "ongoing");
    }

    private void PruneOrders()
    {
        List<string> stale = null;
        foreach (string fleetName in orders.Keys)
        {
            GalacticFleet fleet = world.FindFleet(fleetName);
            if (fleet == null || !fleet.IsTraveling) (stale ??= new List<string>()).Add(fleetName);
        }
        if (stale == null) return;
        foreach (string fleetName in stale) orders.Remove(fleetName);
    }

    private void StartSegment()
    {
        GAModel model = GrandAdmiral.Model;
        gaSegmentStart = now;
        gaRecord = new GACampaignRecord
        {
            ModelVersion = Mode == StrategistMode.Strategist && gaPolicy != null ? gaPolicy.ModelVersion : model?.Version ?? 0,
            ClientVersion = Application.version,
            Teacher = Mode == StrategistMode.Teacher,
            VsPlayer = PlayerIsRival(),
            Temperature = Mode == StrategistMode.Strategist && gaPolicy != null ? gaPolicy.Temperature : 1.0,
            Exploration = Mode == StrategistMode.Strategist && gaPolicy != null ? gaPolicy.Exploration : 0.0,
            GameTime = now,
            StartValueShare = TrueValueShare(),
            StartPowerShare = TruePowerShare()
        };
    }

    private void FlushTick()
    {
        if (gaTick != null && gaRecord != null) gaRecord.Add(gaTick);
        gaTick = null;
    }

    private void FinishSegment(string outcome)
    {
        FlushTick();
        GACampaignRecord record = gaRecord;
        gaRecord = null;
        if (record == null) return;

        record.Duration = now - gaSegmentStart;
        record.EndValueShare = TrueValueShare();
        record.EndPowerShare = TruePowerShare();
        record.Outcome = outcome;
        if (record.Uploadable && GameSettings.ShareBattleData) GrandAdmiralService.EnqueueCampaign(record);
    }

    private void CheckOutcome()
    {
        if (IsEliminated) FinishSegment("lost");
        else if (TrueValueShare() >= 0.999f) FinishSegment("won");
    }

    private IEnumerable<Faction> Rivals()
    {
        HashSet<Faction> seen = new HashSet<Faction>();
        foreach (Planet planet in world.planets)
        {
            Faction owner = planet.owner;
            if (owner != null && owner != faction && !owner.isNeutral && seen.Add(owner)) yield return owner;
        }
        foreach (GalacticFleet fleet in world.fleets)
        {
            Faction owner = fleet.faction;
            if (owner != null && owner != faction && !owner.isNeutral && seen.Add(owner)) yield return owner;
        }
    }

    private bool PlayerIsRival() => Rivals().Any(Strength.IsPlayer);

    private float TrueValueShare()
    {
        if (world == null) return 0f;
        float mine = 0f, total = 0f;
        foreach (Planet planet in world.planets)
        {
            float value = world.PlanetValue(planet);
            total += value;
            if (planet.owner == faction) mine += value;
        }
        return total > 0f ? mine / total : 0f;
    }

    private float TruePowerShare()
    {
        if (world == null) return 0f;
        float mine = 0f, total = 0f;
        foreach (GalacticFleet fleet in world.fleets)
        {
            if (fleet == null || fleet.faction == null || fleet.faction.isNeutral) continue;
            float power = Strength.Of(fleet);
            total += power;
            if (fleet.faction == faction) mine += power;
        }
        return total > 0f ? mine / total : 0f;
    }

    private static double LogRatio(double a, double b, double floor = 50.0) => Math.Max(-5.0, Math.Min(5.0, Math.Log((a + floor) / (b + floor))));

    private double[] StrategicFeatures()
    {
        double[] x = new double[GAStrategistSpec.NFeatures];
        List<Faction> rivals = Rivals().ToList();
        float strongest = 0f, player = 0f, rivalSum = 0f;
        int rivalPlanets = 0;
        foreach (Faction rival in rivals)
        {
            float power = EstimatedFactionPower(rival);
            strongest = Mathf.Max(strongest, power);
            rivalSum += power;
            if (Strength.IsPlayer(rival)) player += power;
            rivalPlanets = Mathf.Max(rivalPlanets, world.planets.Count(p => p.owner == rival));
        }

        int total = Mathf.Max(1, world.planets.Count);
        float valueMine = 0f, valueAll = 0f;
        foreach (Planet planet in world.planets)
        {
            float value = world.PlanetValue(planet);
            valueAll += value;
            if (planet.owner == faction) valueMine += value;
        }

        int idleFleets = 0, transports = 0;
        foreach (GalacticFleet fleet in myFleets)
        {
            if (fleet.CanTakeOrders) idleFleets++;
            transports += fleet.ships.Count(s => s != null && s.IsTransport);
        }

        int regiments = 0, contested = 0, interior = 0, frontier = 0, yards = 0, stations = 0;
        foreach (Planet planet in owned)
        {
            foreach (Sector sector in planet.Sectors)
            {
                if (sector.owner == faction) regiments += sector.troops.Count;
            }
            if (GroundWar.IsContested(planet)) contested++;
            int depth = HostileDepth(planet);
            if (depth >= 2) interior++;
            if (depth == 1) frontier++;
            if (planet.hasCapitalShipyard) yards++;
            if (planet.hasBattleStation) stations++;
        }

        int sieges = 0;
        foreach (Planet planet in world.planets)
        {
            if (planet.owner != faction && GroundWar.HoldsOrbit(planet, faction)) sieges++;
        }

        int enemySeen = 0;
        foreach (PlanetIntel entry in intel.Values)
        {
            if (entry.faction != null && entry.faction != faction && entry.power > 0f && now - entry.seenAt <= personality.intelMemory) enemySeen++;
        }

        float ownedCount = Mathf.Max(1, owned.Count);
        int credits = GalacticState.Instance != null ? GalacticState.Instance.GetCurrency(faction) : 0;
        int cap = GalacticState.Instance != null ? Mathf.Max(1, GalacticState.Instance.currencyCap) : 1;

        x[GAStrategistSpec.LogPowerRatio] = LogRatio(TotalPower, strongest);
        x[GAStrategistSpec.LogPlayerRatio] = player > 0f ? LogRatio(TotalPower, player) : 0.0;
        x[GAStrategistSpec.PowerShare] = TotalPower + rivalSum > 0f ? TotalPower / (TotalPower + rivalSum) : 0.5;
        x[GAStrategistSpec.PlanetShare] = owned.Count / (double)total;
        x[GAStrategistSpec.ValueShare] = valueAll > 0f ? valueMine / valueAll : 0.0;
        x[GAStrategistSpec.LogIncomeRatio] = LogRatio(owned.Count, rivalPlanets, 1.0);
        x[GAStrategistSpec.RecentLosses] = Mathf.Min(RecentLosses, 5) / 5.0;
        x[GAStrategistSpec.Raided] = Raider != null ? 1.0 : 0.0;
        x[GAStrategistSpec.RaiderIsPlayer] = Raider != null && Strength.IsPlayer(Raider) ? 1.0 : 0.0;
        x[GAStrategistSpec.BorderPressure] = Math.Min(10.0, MaxBorderThreat / (TotalPower + 100.0));
        x[GAStrategistSpec.TotalThreat] = Math.Min(10.0, TotalThreat / (TotalPower + 100.0));
        x[GAStrategistSpec.InteriorShare] = interior / ownedCount;
        x[GAStrategistSpec.Fleets] = Math.Min(3.0, myFleets.Count / 10.0);
        x[GAStrategistSpec.IdleFleets] = Math.Min(3.0, idleFleets / 10.0);
        x[GAStrategistSpec.Transports] = Math.Min(3.0, transports / 10.0);
        x[GAStrategistSpec.Regiments] = Math.Min(3.0, regiments / 20.0);
        x[GAStrategistSpec.Credits] = Math.Min(1.0, credits / (double)cap);
        x[GAStrategistSpec.ShipyardShare] = yards / ownedCount;
        x[GAStrategistSpec.StationShare] = stations / ownedCount;
        x[GAStrategistSpec.LostValue] = Math.Min(5, lostPlanetAt.Count) / 5.0;
        x[GAStrategistSpec.Time] = Math.Min(3.0, now / 3600.0);
        x[GAStrategistSpec.VsPlayer] = PrimaryThreat != null && Strength.IsPlayer(PrimaryThreat) ? 1.0 : 0.0;
        x[GAStrategistSpec.Rivals] = Math.Min(2.0, rivals.Count / 5.0);
        x[GAStrategistSpec.PopHeadroom] = Math.Max(0.0, Math.Min(3.0, Manpower.Free(faction) / 50.0));
        x[GAStrategistSpec.YardTier] = BestYardTier() / (double)Shipyards.MaxTier;
        x[GAStrategistSpec.Income] = Math.Min(5.0, IncomePerMinute / 1000.0);
        x[GAStrategistSpec.FrontierShare] = frontier / ownedCount;
        x[GAStrategistSpec.EnemyFleetsSeen] = Math.Min(3.0, enemySeen / 10.0);
        x[GAStrategistSpec.GroundContested] = contested / ownedCount;
        x[GAStrategistSpec.Sieges] = Math.Min(5, sieges) / 5.0;
        return x;
    }

    private GAFleetView View(GalacticFleet fleet) => new GAFleetView
    {
        fleet = fleet,
        planet = fleet.currentPlanet,
        power = Strength.Of(fleet),
        ships = fleet.ships.Count,
        transports = fleet.ships.Count(s => s != null && s.IsTransport)
    };

    private bool IsNeutralPlanet(Planet planet) => planet.owner == null || planet.owner.isNeutral;

    private List<GAFleetAction> FleetActions(GAFleetView view, Planet forced = null, GAOrder forcedOrder = GAOrder.Attack)
    {
        List<GAFleetAction> actions = new List<GAFleetAction> { new GAFleetAction { order = GAOrder.Continue, target = view.planet } };
        Planet here = view.planet;

        List<(Planet planet, float score)> attacks = new List<(Planet, float)>();
        List<(Planet planet, float score)> moves = new List<(Planet, float)>();
        foreach (Planet planet in world.planets)
        {
            if (planet == null || planet == here) continue;
            int hops = world.Hops(here, planet);
            if (hops == int.MaxValue) continue;
            if (planet.owner == faction)
            {
                if (hops > MoveRadius) continue;
                float need = ThreatAt(planet) - OwnPowerAt(planet) - Strength.Defenses(planet);
                float score = Mathf.Max(0f, need) / (TotalPower + 100f) * 4f + (HostileDepth(planet) == 1 ? world.PlanetValue(planet) : 0f)
                    + (planet.hasCapitalShipyard ? 1f : 0f) + (WasRecentlyLost(planet) ? 2f : 0f);
                moves.Add((planet, score / (1f + hops * 0.25f)));
            }
            else if (hops <= AttackRadius)
            {
                float score = world.PlanetValue(planet) * (WasRecentlyLost(planet) ? 2f : 1f) / (1f + hops);
                attacks.Add((planet, score));
            }
        }

        Planet bestAttack = null;
        foreach ((Planet planet, float _) in attacks.OrderByDescending(a => a.score).Take(MaxAttackCandidates))
        {
            actions.Add(new GAFleetAction { order = GAOrder.Attack, target = planet });
            bestAttack ??= planet;
        }
        foreach ((Planet planet, float _) in moves.OrderByDescending(m => m.score).Take(MaxMoveCandidates))
        {
            actions.Add(new GAFleetAction { order = GAOrder.Move, target = planet });
        }

        int combatShips = view.ships - view.transports;
        if (bestAttack != null && combatShips >= 4 && here.FindFreeSlot() >= 0)
        {
            actions.Add(new GAFleetAction { order = GAOrder.Detach, target = bestAttack });
        }

        GalacticFleet partner = null;
        int bestHops = int.MaxValue;
        foreach (GalacticFleet other in myFleets)
        {
            if (other == view.fleet || other.ships.Count == 0 || other.IsTraveling || other.currentPlanet == null) continue;
            int hops = world.Hops(here, other.currentPlanet);
            if (hops > MergeRadius || hops >= bestHops) continue;
            bestHops = hops;
            partner = other;
        }
        if (partner != null) actions.Add(new GAFleetAction { order = GAOrder.Merge, target = partner.currentPlanet, other = partner });

        int cap = Mathf.Clamp((int)Knob(GASpec.Knob.FleetCandidates, GAStrategistSpec.MaxFleetCandidates), 2, GAStrategistSpec.MaxFleetCandidates);
        if (forced != null && !actions.Any(a => a.order == forcedOrder && a.target == forced))
        {
            GAFleetAction extra = new GAFleetAction { order = forcedOrder, target = forced };
            if (forcedOrder == GAOrder.Merge) extra.other = myFleets.FirstOrDefault(f => f != view.fleet && f.currentPlanet == forced && !f.IsTraveling);
            if (forcedOrder != GAOrder.Merge || extra.other != null)
            {
                if (actions.Count >= cap) actions.RemoveAt(cap - 1);
                actions.Add(extra);
            }
        }
        if (actions.Count > cap) actions.RemoveRange(cap, actions.Count - cap);
        return actions;
    }

    private double[] FleetFeatures(GAFleetView view, GAFleetAction action)
    {
        double[] c = new double[GAStrategistSpec.FleetWidth];
        Planet target = action.target ?? view.planet;
        c[GAStrategistSpec.FOrderContinue + (int)action.order] = 1.0;

        float mine = action.order == GAOrder.Detach ? view.power * 0.5f
            : action.order == GAOrder.Merge && action.other != null ? view.power + Strength.Of(action.other)
            : view.power;
        bool ours = target.owner == faction;
        float friendly = ours ? OwnPowerAt(target) - (target == view.planet ? view.power : 0f) : 0f;
        float enemy = ours ? ThreatAt(target) : EstimatedFleetPower(target) + Strength.Defenses(target);
        int hops = world.Hops(view.planet, target);
        gaInbound.TryGetValue(target, out float inbound);
        int sectors = target.Sectors.Count;
        int hostileSectors = target.Sectors.Count(s => s.owner != faction && s.Defended);

        c[GAStrategistSpec.FFleetPowerShare] = Math.Min(1.0, mine / (TotalPower + 1.0));
        c[GAStrategistSpec.FLogOdds] = LogRatio(mine + Mathf.Max(0f, friendly), enemy);
        c[GAStrategistSpec.FLogTargetValue] = Math.Log(1.0 + world.PlanetValue(target));
        c[GAStrategistSpec.FHops] = hops == int.MaxValue ? 1.0 : Math.Min(1.0, hops / 10.0);
        c[GAStrategistSpec.FThreatAtTarget] = Math.Min(10.0, ThreatAt(target) / (mine + 100.0));
        c[GAStrategistSpec.FFriendlyInbound] = Math.Min(10.0, inbound / (mine + 100.0));
        c[GAStrategistSpec.FTargetOwnerPlayer] = target.owner != null && Strength.IsPlayer(target.owner) ? 1.0 : 0.0;
        c[GAStrategistSpec.FTargetOwnerRaider] = Raider != null && target.owner == Raider ? 1.0 : 0.0;
        c[GAStrategistSpec.FTargetWasOurs] = WasRecentlyLost(target) ? 1.0 : 0.0;
        c[GAStrategistSpec.FTargetChokepoint] = world.IsChokepoint(target) ? 1.0 : 0.0;
        c[GAStrategistSpec.FTargetFrontline] = HostileDepth(target) <= 1 ? 1.0 : 0.0;
        c[GAStrategistSpec.FTargetOwned] = ours ? 1.0 : 0.0;
        c[GAStrategistSpec.FTransportsAboard] = Math.Min(1.0, view.transports / 5.0);
        c[GAStrategistSpec.FGroundDefenders] = sectors > 0 ? hostileSectors / (double)sectors : 0.0;
        c[GAStrategistSpec.FFleetHealth] = Math.Min(1.0, view.ships / 10.0);
        c[GAStrategistSpec.FThreatHere] = Math.Min(10.0, ThreatAt(view.planet) / (view.power + 100.0));
        c[GAStrategistSpec.FTargetHasYard] = target.hasCapitalShipyard ? 1.0 : 0.0;
        c[GAStrategistSpec.FTargetNeutral] = IsNeutralPlanet(target) ? 1.0 : 0.0;
        return c;
    }

    private double[][] FleetRows(GAFleetView view, List<GAFleetAction> actions)
    {
        double[][] rows = new double[actions.Count][];
        for (int i = 0; i < actions.Count; i++) rows[i] = FleetFeatures(view, actions[i]);
        return rows;
    }

    private List<GalacticFleet> FleetsToDecide()
    {
        int limit = Mathf.Clamp((int)Knob(GASpec.Knob.FleetsPerTick, GAStrategistSpec.MaxFleetsPerTick), 1, GAStrategistSpec.MaxFleetsPerTick);
        return myFleets
            .Where(f => f != null && f.ships.Count > 0 && f.CanTakeOrders && !gaPendingMerge.ContainsKey(f.gameObject.name))
            .Where(f => f.ships.Any(s => s != null && !s.IsTransport))
            .OrderBy(f => gaLastDecided.TryGetValue(f.gameObject.name, out float at) ? at : float.MinValue)
            .Take(limit)
            .ToList();
    }

    private void DecideFleets()
    {
        int moved = 0;
        foreach (GalacticFleet fleet in FleetsToDecide())
        {
            if (fleet == null || !fleet.CanTakeOrders) continue;
            GAFleetView view = View(fleet);
            List<GAFleetAction> actions = FleetActions(view);
            GAPick pick = gaPolicy.Choose(gaState, GADecision.Fleet, FleetRows(view, actions));
            gaLastDecided[fleet.gameObject.name] = now;
            if (pick == null) continue;
            gaTick.Fleets.Add(pick);
            if (ExecuteFleet(view, actions[pick.Action])) moved++;
        }
        StrategistIntent = $"Fleets moved {moved}";
    }

    private bool Send(GalacticFleet fleet, Planet target, OrderKind kind)
    {
        Func<Planet, bool> avoid = p => p != target && !ownedSet.Contains(p) && (EstimatedFleetPower(p) > 0f || Strength.Defenses(p) > 0f);
        bool sent = fleet.TrySetDestination(target, -1, avoid) || fleet.TrySetDestination(target);
        if (!sent) return false;
        NoteMove(fleet, "GA " + kind);
        string fleetName = fleet.gameObject.name;
        orders[fleetName] = new FleetOrder { fleetName = fleetName, kind = kind, planetName = target.planetName };
        return true;
    }

    private bool ExecuteFleet(GAFleetView view, GAFleetAction action)
    {
        GalacticFleet fleet = view.fleet;
        switch (action.order)
        {
            case GAOrder.Move:
                return Send(fleet, action.target, OrderKind.Defend);
            case GAOrder.Attack:
                return Send(fleet, action.target, IsNeutralPlanet(action.target) ? OrderKind.Expand : OrderKind.Attack);
            case GAOrder.Detach:
                int count = (view.ships - view.transports) / 2;
                GalacticFleet split = count > 0 ? SplitOff(fleet, count) : null;
                return split != null && Send(split, action.target, OrderKind.Attack);
            case GAOrder.Merge:
                GalacticFleet into = action.other;
                if (into == null || into.ships.Count == 0) return false;
                if (fleet.CanReorganizeWith(into)) return fleet.MergeInto(into);
                if (!Send(fleet, into.currentPlanet, OrderKind.Rally)) return false;
                gaPendingMerge[fleet.gameObject.name] = (into.gameObject.name, now);
                return true;
            default:
                return false;
        }
    }

    private void RunPendingMerges()
    {
        List<string> done = null;
        foreach (KeyValuePair<string, (string into, float since)> entry in gaPendingMerge)
        {
            GalacticFleet from = world.FindFleet(entry.Key);
            GalacticFleet into = world.FindFleet(entry.Value.into);
            bool expired = from == null || into == null || into.ships.Count == 0 || now - entry.Value.since > PendingMergeTimeout;
            if (!expired && from.IsTraveling) continue;
            if (!expired && from.CanReorganizeWith(into)) from.MergeInto(into);
            (done ??= new List<string>()).Add(entry.Key);
        }
        if (done == null) return;
        foreach (string key in done) gaPendingMerge.Remove(key);
    }

    private Planet BestYardFor(Ship ship)
    {
        Planet best = null;
        float bestScore = float.MinValue;
        foreach (Planet planet in owned)
        {
            if (!planet.hasCapitalShipyard || planet.shipBuildQueue.Count >= personality.shipsQueuedPerShipyard) continue;
            if (!Shipyards.CanBuild(planet, ship)) continue;
            if (planet.FindFreeSlot() < 0 && !HasOwnFleetInSlot(planet)) continue;

            int depth = HostileDepth(planet);
            float score = -planet.shipBuildQueue.Count * 2f - (depth == int.MaxValue ? 0f : Mathf.Abs(depth - 1)) - (ThreatAt(planet) > OwnPowerAt(planet) + Strength.Defenses(planet) ? 5f : 0f);
            if (score > bestScore)
            {
                bestScore = score;
                best = planet;
            }
        }
        return best;
    }

    private List<Ship> RosterShips()
    {
        List<Ship> ships = new List<Ship>();
        foreach (Ship ship in faction.roster)
        {
            if (ship != null && !ships.Contains(ship)) ships.Add(ship);
        }
        return ships;
    }

    private List<GABuildOption> BuildOptions()
    {
        List<GABuildOption> options = new List<GABuildOption> { new GABuildOption { kind = GABuildKind.Save } };
        List<Ship> roster = RosterShips();
        foreach (FleetRole role in StrategistRoles)
        {
            Ship best = null;
            Planet bestYard = null;
            float bestValue = float.MinValue;
            foreach (Ship ship in roster)
            {
                if (ship.fleetRole != role || !Manpower.CanAfford(faction, ship)) continue;
                Planet yard = BestYardFor(ship);
                if (yard == null) continue;
                float value = ship.combatPower / Mathf.Max(1, ship.cost) + Shipyards.RequiredTier(ship) * 0.001f;
                if (value > bestValue)
                {
                    bestValue = value;
                    best = ship;
                    bestYard = yard;
                }
            }
            if (best == null) continue;
            Ship chosen = best;
            Planet site = bestYard;
            options.Add(new GABuildOption
            {
                kind = GABuildKind.Ship, ship = chosen, site = site, cost = chosen.cost,
                execute = () =>
                {
                    if (site.owner != faction || !site.hasCapitalShipyard || !Shipyards.CanBuild(site, chosen) || !Manpower.CanAfford(faction, chosen)) return false;
                    site.shipBuildQueue.Add(new ShipBuildOrder { ship = chosen, remainingTime = faction.BuildTime(chosen) });
                    return true;
                }
            });
        }

        Planet yardSite = null;
        float yardScore = float.MinValue;
        Planet upgradeSite = null;
        float upgradeScore = float.MinValue;
        Planet taxSite = null;
        float taxSafety = 0f;
        foreach (Planet planet in owned)
        {
            int depth = HostileDepth(planet);
            bool threatened = ThreatAt(planet) > OwnPowerAt(planet) + Strength.Defenses(planet);
            if (!planet.hasCapitalShipyard && planet.canBuildCapitalShipyard)
            {
                float placement = depth == int.MaxValue ? 0.5f : 1f / (1f + Mathf.Abs(depth - 2));
                float score = placement * (ThreatAt(planet) > 0f ? 0.3f : 1f) * world.PlanetValue(planet);
                if (score > yardScore) { yardScore = score; yardSite = planet; }
            }
            int tier = planet.ShipyardTier;
            if (tier > 0 && tier < Shipyards.MaxTier)
            {
                float score = tier * 2f + (depth == int.MaxValue ? 2f : Mathf.Min(depth, 3)) - (threatened ? 5f : 0f);
                if (score > upgradeScore) { upgradeScore = score; upgradeSite = planet; }
            }
            if (!planet.hasTaxOffice)
            {
                float safety = depth >= 2 ? 1f : (ThreatAt(planet) > 0f ? 0.25f : 0.6f);
                if (safety > taxSafety) { taxSafety = safety; taxSite = planet; }
            }
        }

        if (yardSite != null)
        {
            Planet target = yardSite;
            options.Add(new GABuildOption
            {
                kind = GABuildKind.Shipyard, site = target, cost = Shipyards.BuildCost,
                execute = () => Build(target, Shipyards.Name(1), p => p.StartShipyard(1), p => !p.hasCapitalShipyard, true)
            });
        }
        if (upgradeSite != null)
        {
            Planet target = upgradeSite;
            int from = target.ShipyardTier;
            options.Add(new GABuildOption
            {
                kind = GABuildKind.YardUpgrade, site = target, cost = Shipyards.UpgradeCost(from),
                execute = () => Build(target, Shipyards.Name(from + 1), p => p.StartShipyard(from + 1), p => p.ShipyardTier == from, true)
            });
        }
        if (personality.canBuildBattleStations && CountOwnStations() < faction.maxBattleStations && !Planet.BattleStationLimitReached(faction))
        {
            Planet target = BestStationSite(out _);
            if (target != null)
            {
                options.Add(new GABuildOption
                {
                    kind = GABuildKind.Station, site = target, cost = Planet.BattleStationCost,
                    execute = () =>
                    {
                        if (Planet.BattleStationLimitReached(faction)) return false;
                        if (!Build(target, "Battle Station", p => p.StartStation(), p => !p.hasBattleStation, true)) return false;
                        stationBuiltAt[target] = now;
                        return true;
                    }
                });
            }
        }
        if (taxSite != null)
        {
            Planet target = taxSite;
            options.Add(new GABuildOption
            {
                kind = GABuildKind.TaxOffice, site = target, cost = Planet.TaxOfficeCost,
                execute = () => Build(target, "Tax Office", p => p.hasTaxOffice = true, p => !p.hasTaxOffice)
            });
        }
        if (SpyProbes.CountFor(faction) < MaxProbes)
        {
            List<Planet> yards = owned.Where(p => p.hasCapitalShipyard).ToList();
            Planet scout = yards.Count > 0 ? ProbeTarget(ProbeClaims(), out _) : null;
            if (scout != null)
            {
                Planet yard = yards.OrderBy(p => (p.transform.position - scout.transform.position).sqrMagnitude).First();
                options.Add(new GABuildOption
                {
                    kind = GABuildKind.Probe, site = yard, cost = SpyProbes.Cost,
                    execute = () =>
                    {
                        if (yard.owner != faction || !yard.hasCapitalShipyard) return false;
                        SpyProbes.Enqueue(yard);
                        ProbesOrdered++;
                        return true;
                    }
                });
            }
        }
        return options;
    }

    private List<GABuildOption> Affordable(List<GABuildOption> options, int credits) =>
        options.Where(o => o.kind == GABuildKind.Save || o.cost <= credits).Take(GAStrategistSpec.MaxBuildCandidates).ToList();

    private double[] BuildFeatures(GABuildOption option, int credits, Dictionary<FleetRole, float> desired, Dictionary<FleetRole, float> current, float ownTotal)
    {
        double[] c = new double[GAStrategistSpec.BuildWidth];
        c[GAStrategistSpec.BKindSave + (int)option.kind] = 1.0;
        if (option.ship != null)
        {
            int role = Array.IndexOf(StrategistRoles, option.ship.fleetRole);
            if (role >= 0) c[GAStrategistSpec.BRoleFirst + role] = 1.0;
            c[GAStrategistSpec.BLogPowerPerCost] = Math.Log(1.0 + 100.0 * option.ship.combatPower / Math.Max(1, option.ship.cost));
            c[GAStrategistSpec.BRoleShortfall] = desired.ContainsKey(option.ship.fleetRole) ? Shortfall(option.ship.fleetRole, desired, current, ownTotal) : 0.0;
        }
        c[GAStrategistSpec.BCostOverCredits] = Math.Min(1.0, option.cost / (double)Math.Max(1, credits));
        if (option.site != null)
        {
            c[GAStrategistSpec.BSiteThreat] = Math.Min(10.0, ThreatAt(option.site) / (TotalPower + 100.0));
            c[GAStrategistSpec.BSiteFrontline] = HostileDepth(option.site) <= 1 ? 1.0 : 0.0;
            c[GAStrategistSpec.BSiteValue] = Math.Min(2.0, world.PlanetValue(option.site) / 10.0);
        }
        if (option.kind == GABuildKind.TaxOffice)
        {
            float income = owned.Count * Planet.BaseIncome + CountTaxOffices() * Planet.TaxOfficeIncome;
            c[GAStrategistSpec.BIncomeGain] = Math.Min(2.0, Planet.TaxOfficeIncome / Math.Max(1.0, income));
        }
        return c;
    }

    private double[][] BuildRows(List<GABuildOption> options, int credits)
    {
        Dictionary<FleetRole, float> desired = DesiredComposition();
        Dictionary<FleetRole, float> current = OwnComposition(out float ownTotal);
        double[][] rows = new double[options.Count][];
        for (int i = 0; i < options.Count; i++) rows[i] = BuildFeatures(options[i], credits, desired, current, ownTotal);
        return rows;
    }

    private void DecideBuilds()
    {
        if (GalacticState.Instance == null) return;
        IncomePerMinute = (owned.Count * Planet.BaseIncome + CountTaxOffices() * Planet.TaxOfficeIncome) * 60f / TaxInterval();
        int picks = Mathf.Clamp((int)Knob(GASpec.Knob.BuildPicks, GAStrategistSpec.MaxBuildPicks), 1, GAStrategistSpec.MaxBuildPicks);
        List<GABuildOption> all = BuildOptions();
        EconomyIntent = "Saving";
        for (int i = 0; i < picks; i++)
        {
            int credits = GalacticState.Instance.GetCurrency(faction);
            List<GABuildOption> options = Affordable(all, credits);
            GAPick pick = gaPolicy.Choose(gaState, GADecision.Build, BuildRows(options, credits));
            if (pick == null) break;
            gaTick.Builds.Add(pick);
            GABuildOption chosen = options[pick.Action];
            if (chosen.kind == GABuildKind.Save) break;
            all.Remove(chosen);
            if (!GalacticState.Instance.TrySpend(faction, chosen.cost)) continue;
            if (chosen.execute()) EconomyIntent = chosen.kind == GABuildKind.Ship ? $"Ship: {chosen.ship.name}" : chosen.kind.ToString();
            else GalacticState.Instance.AddCurrency(faction, chosen.cost);
        }
    }

    private static int GroundMissionIndex(GroundMission mission) => GAStrategistSpec.GMissionFirst + 1 + (int)mission;

    private struct GAGroundAction
    {
        public Sector sector;
        public GroundMission mission;
        public int slot;
        public bool wait;
    }

    private List<GAGroundAction> GroundActions(Planet planet)
    {
        List<(GAGroundAction action, float odds)> found = new List<(GAGroundAction, float)>();
        foreach (Sector sector in planet.Sectors)
        {
            if (sector.owner == faction) continue;
            foreach (GroundMissions.Option option in GroundMissions.Options(planet, sector, faction))
            {
                if (!GroundWar.AIMayLaunch(sector, option.mission)) continue;
                float odds = GroundMissions.Odds(planet, sector, faction, option.mission);
                found.Add((new GAGroundAction { sector = sector, mission = option.mission, slot = option.slot }, odds));
            }
        }
        List<GAGroundAction> actions = new List<GAGroundAction> { new GAGroundAction { wait = true } };
        actions.AddRange(found.OrderByDescending(f => f.odds).Take(GAStrategistSpec.MaxGroundCandidates - 1).Select(f => f.action));
        return actions;
    }

    private double[] GroundFeatures(Planet planet, GAGroundAction action)
    {
        double[] c = new double[GAStrategistSpec.GroundWidth];
        c[action.wait ? GAStrategistSpec.GMissionFirst : GroundMissionIndex(action.mission)] = 1.0;
        c[GAStrategistSpec.GOrbitHeld] = GroundWar.HoldsOrbit(planet, faction) ? 1.0 : 0.0;
        c[GAStrategistSpec.GLogPlanetValue] = Math.Log(1.0 + world.PlanetValue(planet));
        if (action.wait || action.sector == null) return c;

        Sector sector = action.sector;
        float odds = GroundMissions.Odds(planet, sector, faction, action.mission);
        float available = GroundWar.AvailablePower(planet, sector, faction);
        c[GAStrategistSpec.GLogOdds] = float.IsPositiveInfinity(odds) ? 3.0 : Math.Max(-3.0, Math.Min(3.0, Math.Log(Math.Max(odds, 0.05f))));
        c[GAStrategistSpec.GRegionValue] = sector.capital ? 1.0 : Math.Min(1.0, sector.StructureCount / 5.0);
        c[GAStrategistSpec.GCaptives] = (sector.HasCaptives ? 1.0 : 0.0) + (string.IsNullOrEmpty(sector.captiveHero) ? 0.0 : 1.0);
        c[GAStrategistSpec.GCommittedShare] = available + sector.Power > 0f ? available / (available + sector.Power) : 0.0;
        c[GAStrategistSpec.GRegionIsCapital] = sector.capital ? 1.0 : 0.0;
        return c;
    }

    private double[][] GroundRows(Planet planet, List<GAGroundAction> actions)
    {
        double[][] rows = new double[actions.Count][];
        for (int i = 0; i < actions.Count; i++) rows[i] = GroundFeatures(planet, actions[i]);
        return rows;
    }

    public static GroundWar.AIGroundResult StrategistGround(Planet planet, Faction attacker)
    {
        FactionBrain brain = AIDirector.Instance != null ? AIDirector.Instance.BrainFor(attacker) : null;
        if (brain == null || brain.Mode != StrategistMode.Strategist) return GroundWar.AIGroundResult.NotHandled;
        return brain.DecideGround(planet);
    }

    private GroundWar.AIGroundResult DecideGround(Planet planet)
    {
        if (gaPolicy == null || gaState?.Hidden == null || world == null) return GroundWar.AIGroundResult.Handled;
        List<GAGroundAction> actions = GroundActions(planet);
        GAPick pick = gaPolicy.Choose(gaState, GADecision.Ground, GroundRows(planet, actions));
        if (pick == null) return GroundWar.AIGroundResult.Handled;
        if (gaTick != null && gaTick.Ground == null) gaTick.Ground = pick;
        GAGroundAction chosen = actions[pick.Action];
        if (chosen.wait) return GroundWar.AIGroundResult.Handled;
        return GroundWar.LaunchAI(planet, chosen.sector, faction, chosen.mission, chosen.slot);
    }

    public static void TeacherGround(Planet planet, Faction attacker, Sector sector, GroundMission mission)
    {
        FactionBrain brain = AIDirector.Instance != null ? AIDirector.Instance.BrainFor(attacker) : null;
        if (brain == null || brain.Mode != StrategistMode.Teacher || brain.gaTick == null || brain.gaTick.Ground != null || brain.world == null) return;
        List<GAGroundAction> actions = brain.GroundActions(planet);
        int chosen = sector == null ? 0 : actions.FindIndex(a => !a.wait && a.sector == sector && a.mission == mission);
        if (chosen < 0) return;
        brain.gaTick.Ground = GAStrategistPolicy.Teacher(GADecision.Ground, brain.GroundRows(planet, actions), chosen);
    }

    private void BeginTeacherTick()
    {
        BeginStrategistTick();
        gaTeacherFleets.Clear();
        foreach (GalacticFleet fleet in FleetsToDecide())
        {
            GAFleetView view = View(fleet);
            gaTeacherFleets[fleet.gameObject.name] = (view, FleetActions(view), fleet.Destination);
        }
        gaTeacherBuilds = GalacticState.Instance != null ? BuildOptions() : null;
        gaTeacherCredits = GalacticState.Instance != null ? GalacticState.Instance.GetCurrency(faction) : 0;
    }

    private void EndTeacherTick()
    {
        foreach (KeyValuePair<string, (GAFleetView view, List<GAFleetAction> actions, Planet destination)> entry in gaTeacherFleets)
        {
            GAFleetView view = entry.Value.view;
            gaLastDecided[entry.Key] = now;
            if (!TeacherFleetLabel(entry.Key, view, out GAOrder order, out Planet target)) continue;

            List<GAFleetAction> actions = entry.Value.actions;
            int chosen = actions.FindIndex(a => a.order == order && (order == GAOrder.Continue || a.target == target));
            if (chosen < 0)
            {
                actions = FleetActions(view, target, order);
                chosen = actions.FindIndex(a => a.order == order && a.target == target);
            }
            if (chosen < 0) continue;
            GAPick pick = GAStrategistPolicy.Teacher(GADecision.Fleet, FleetRows(view, actions), chosen);
            if (pick != null) gaTick.Fleets.Add(pick);
        }

        if (gaTeacherBuilds != null)
        {
            List<GABuildOption> all = gaTeacherBuilds;
            int credits = gaTeacherCredits;
            int picks = 0;
            foreach ((string label, Ship ship) in economyDone)
            {
                if (picks >= GAStrategistSpec.MaxBuildPicks) break;
                List<GABuildOption> options = Affordable(all, credits);
                int chosen = options.FindIndex(o => TeacherBuildMatches(o, label, ship));
                if (chosen < 0) continue;
                GAPick pick = GAStrategistPolicy.Teacher(GADecision.Build, BuildRows(options, credits), chosen);
                if (pick == null) continue;
                gaTick.Builds.Add(pick);
                picks++;
                credits -= options[chosen].cost;
                all = all.Where(o => o != options[chosen]).ToList();
            }
            if (picks < GAStrategistSpec.MaxBuildPicks)
            {
                List<GABuildOption> options = Affordable(all, credits);
                GAPick save = GAStrategistPolicy.Teacher(GADecision.Build, BuildRows(options, credits), 0);
                if (save != null) gaTick.Builds.Add(save);
            }
        }
        gaTeacherBuilds = null;
        CheckOutcome();
    }

    private static bool TeacherBuildMatches(GABuildOption option, string label, Ship ship)
    {
        switch (option.kind)
        {
            case GABuildKind.Ship: return ship != null && label.StartsWith("Ship:") && option.ship.fleetRole == ship.fleetRole;
            case GABuildKind.TaxOffice: return label.StartsWith("Tax Office");
            case GABuildKind.Shipyard: return label.StartsWith("Shipyard @");
            case GABuildKind.YardUpgrade: return label.StartsWith("Upgrade @");
            case GABuildKind.Station: return label.StartsWith("Battle Station");
            case GABuildKind.Probe: return label.StartsWith("Spy Probe");
            default: return false;
        }
    }

    private bool TeacherFleetLabel(string fleetName, GAFleetView view, out GAOrder order, out Planet target)
    {
        order = GAOrder.Continue;
        target = view.planet;
        GalacticFleet fleet = world.FindFleet(fleetName);
        if (fleet == null || fleet.ships.Count == 0)
        {
            GalacticFleet into = myFleets.FirstOrDefault(f => f != null && f != view.fleet && f.currentPlanet == view.planet && f.ships.Count > 0);
            if (into == null) return false;
            order = GAOrder.Merge;
            target = into.currentPlanet;
            return true;
        }

        if (fleet.ships.Count < view.ships)
        {
            GalacticFleet split = myFleets.FirstOrDefault(f => f != null && f != fleet && !gaTeacherFleets.ContainsKey(f.gameObject.name)
                && f.Destination != null && f.ships.Count > 0 && world.Hops(view.planet, f.Destination) <= AttackRadius);
            if (split != null && split.Destination.owner != faction)
            {
                order = GAOrder.Detach;
                target = split.Destination;
                return true;
            }
        }

        Planet destination = fleet.Destination;
        if (destination == null || destination == view.planet) return true;
        order = destination.owner == faction ? GAOrder.Move : GAOrder.Attack;
        target = destination;
        if (orders.TryGetValue(fleetName, out FleetOrder published) && published.kind == OrderKind.Rally && destination.owner == faction)
        {
            GalacticFleet partner = myFleets.FirstOrDefault(f => f != fleet && !f.IsTraveling && f.currentPlanet == destination && f.ships.Count > 0);
            if (partner != null && world.Hops(view.planet, destination) <= MergeRadius) order = GAOrder.Merge;
        }
        return true;
    }
}
