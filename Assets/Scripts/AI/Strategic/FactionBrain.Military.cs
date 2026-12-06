using System.Collections.Generic;
using UnityEngine;

public partial class FactionBrain
{
    public class MilitaryTask
    {
        public string key;
        public OrderKind kind;
        public string planetName;
        public float required;
        public float priority;
        public float assigned;
        public float lastNeededAt;
        public bool critical;
        // Strike tasks gather at planetName (an owned staging world) and then hit targetName.
        public string targetName;
        // Worth pulling ships from anywhere in the empire, however far away, and splitting fleets to do it.
        public bool urgent;
        // Defences: when the current threat here started (or last came to blows), and whether the guard has
        // been cut to a deterrent because the enemy has just sat there (see StandoffTime).
        public float threatSince = -1f;
        public bool standoff;
    }

    public const string StrikePrefix = "Strike:";

    // Guarding a world against a stack parked next door. Matching the enemy ship for ship at one choke lets a
    // single parked fleet pin the whole navy there while raiders burn the back line, and neither side ever
    // moves. Instead:
    //   * even a critical world never holds more than CriticalDefenseShare of the navy;
    //   * a guard keeps DeterrentShare of what it needs - enough to make an attack expensive - and anything
    //     above that may be pulled away to answer a raid;
    //   * after StandoffTime with the enemy just sitting there (no battle at the world), the guard drops to
    //     the deterrent and the rest is released for other work. A fight there resets the clock.
    private const float CriticalDefenseShare = 0.65f;
    private const float DeterrentShare = 0.6f;
    private const float StandoffTime = 240f;

    // Dev comparison switch (GalacticSim -legacy): the old match-the-enemy defence. Always off in play.
    public static bool LegacyDefense;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSwitches() => LegacyDefense = false;

    public class Assignment
    {
        public string taskKey;
        public OrderKind kind;
        public string planetName;
        public float since;
        // When the fleet reached its post (-1 while still on the way).
        public float arrivedAt = -1f;
    }

    // Minimum time a fleet stays committed to its order after reaching the post.
    private bool Committed(GalacticFleet fleet, Assignment assignment)
    {
        if (fleet.IsTraveling) return true;
        return assignment.arrivedAt >= 0f && now - assignment.arrivedAt < personality.commitmentTime;
    }

    public const string RallyKey = "Rally";

    public readonly Dictionary<Faction, float> targetScores = new Dictionary<Faction, float>();
    public readonly Dictionary<string, MilitaryTask> taskBook = new Dictionary<string, MilitaryTask>();
    public readonly Dictionary<string, Assignment> assignments = new Dictionary<string, Assignment>();
    public readonly List<MilitaryTask> activeTasks = new List<MilitaryTask>();
    public float RequiredPower { get; private set; }
    public string RallyPlanet { get; private set; }
    public bool CampaignsSuspended { get; private set; }

    private readonly Dictionary<Faction, Planet> bestObjectives = new Dictionary<Faction, Planet>();
    private readonly Dictionary<Faction, float> bestObjectiveScores = new Dictionary<Faction, float>();
    private readonly HashSet<string> neededThisThink = new HashSet<string>();
    private readonly HashSet<string> liveFleetNames = new HashSet<string>();
    private readonly List<GalacticFleet> idle = new List<GalacticFleet>();
    private readonly List<string> expiredKeys = new List<string>();

    private float ShipPower
    {
        get
        {
            float best = 0f;
            foreach (Ship ship in faction.Buildable)
            {
                if (ship != null && ship.fleetRole == FleetRole.Line) best = Mathf.Max(best, ship.combatPower);
            }
            return best > 0f ? best : Strength.DefaultShipPower;
        }
    }

    private void UpdateCampaigns()
    {
        ScoreTargets();

        float pressure = MaxBorderThreat * personality.defensiveness / Mathf.Max(1f, TotalPower * (0.8f + personality.aggression * 0.5f));
        bool wasSuspended = CampaignsSuspended;
        CampaignsSuspended = wasSuspended ? pressure > 0.7f : pressure > 1f;

        if (CampaignsSuspended != wasSuspended && campaigns.Count > 0)
        {
            Log(CampaignsSuspended ? "Home front threatened - offensives paused" : "Home front stable - offensives resumed");
        }

        for (int i = campaigns.Count - 1; i >= 0; i--)
        {
            Campaign campaign = campaigns[i];

            if (!targetScores.TryGetValue(campaign.target, out float score))
            {
                EndCampaign(i, $"No front left with {Name(campaign.target)}");
                continue;
            }

            float age = now - campaign.startedAt;
            bool matured = age >= personality.minCampaignDuration;
            campaign.score = score * 1.25f * (matured ? Mathf.Clamp(campaign.Success, 0.25f, 2f) : 1f);
            if (campaign.lastProgressAt < campaign.startedAt) campaign.lastProgressAt = campaign.startedAt;

            if (matured && campaign.powerLost >= ShipPower * 2f && campaign.Success < 1f / personality.campaignGiveUpRatio)
            {
                EndCampaign(i, $"Giving up on {Name(campaign.target)} (lost {campaign.powerLost:0}, took {campaign.planetsTaken})");
                continue;
            }

            // Stalemate: we've been massing at the border for ages without ever being strong enough to go,
            // because the other side keeps matching us. Stand down so the fleet can do something useful.
            float idleFor = now - campaign.lastProgressAt;
            bool needsMostOfArmy = campaign.requiredPower > TotalPower * 0.6f;
            if (campaign.stagedPower < campaign.requiredPower
                && ((idleFor > StalemateTime && needsMostOfArmy) || idleFor > StalemateTime * 2f))
            {
                campaignCooldownUntil[campaign.target] = now + StalemateTime;
                EndCampaign(i, $"Stalemate with {Name(campaign.target)} - standing down (needs {campaign.requiredPower:0}, has {campaign.stagedPower:0})");
            }
        }

        if (personality.canSwitchCampaigns)
        {
            for (int i = campaigns.Count - 1; i >= 0; i--)
            {
                if (now - campaigns[i].startedAt < personality.minCampaignDuration) continue;

                Faction alternative = BestUntargetedFaction(out float alternativeScore);
                if (alternative == null) break;

                if (alternativeScore > campaigns[i].score * (1f + personality.campaignSwitchMargin))
                {
                    Faction previousTarget = campaigns[i].target;
                    EndCampaign(i, $"Dropping {Name(previousTarget)} - {Name(alternative)} looks more fruitful");
                    StartCampaign(alternative);
                }
            }
        }

        float surplus = Mathf.Max(0f, TotalPower - RequiredPower) / Mathf.Max(1f, ShipPower * personality.strikeMinShips);
        float startThreshold = personality.campaignStartThreshold / (1f + surplus);
        int campaignLimit = personality.maxCampaigns + (surplus >= 3f ? 1 : 0);

        while (campaigns.Count < campaignLimit && !CampaignsSuspended)
        {
            Faction candidate = BestUntargetedFaction(out float candidateScore);
            if (candidate == null || candidateScore < startThreshold) break;

            StartCampaign(candidate);
        }

        // Someone is taking our planets behind the lines: offensives against anyone else wait until that's
        // dealt with (an offensive against the raider itself carries on - it's the same war).
        foreach (Campaign campaign in campaigns)
        {
            bool raided = RecentLosses > 0 && campaign.target != Raider;
            bool suspend = CampaignsSuspended || raided;
            if (raided && !campaign.suspended) Log($"Raided by {Name(Raider)} - pausing offensive vs {Name(campaign.target)}");

            campaign.suspended = suspend;
            RefreshCampaignObjective(campaign);
        }
    }

    private float StalemateTime => Mathf.Max(240f, personality.minCampaignDuration * 4f);

    private bool OnCooldown(Faction target)
    {
        return campaignCooldownUntil.TryGetValue(target, out float until) && now < until;
    }

    private void ScoreTargets()
    {
        targetScores.Clear();
        bestObjectives.Clear();
        bestObjectiveScores.Clear();

        foreach (Planet planet in owned)
        {
            foreach (Planet neighbor in planet.connections)
            {
                if (neighbor == null || neighbor.owner == null || neighbor.owner == faction) continue;

                float score = ScoreObjective(neighbor);
                if (!bestObjectiveScores.TryGetValue(neighbor.owner, out float best) || score > best)
                {
                    bestObjectiveScores[neighbor.owner] = score;
                    bestObjectives[neighbor.owner] = neighbor;
                }
            }
        }

        foreach (KeyValuePair<Faction, float> entry in bestObjectiveScores)
        {
            Faction target = entry.Key;
            float grudge = Mathf.Clamp(Grievance(target) / GrievanceScale, 0f, 2f);
            float weakness = Mathf.Clamp(TotalPower / (EstimatedFactionPower(target) + ShipPower), 0.25f, 3f);
            targetScores[target] = entry.Value * personality.aggression * (1f + personality.vengefulness * grudge) * Mathf.Sqrt(weakness);
        }
    }

    private float ScoreObjective(Planet target)
    {
        float required = RequiredToTake(target);
        float feasibility = Mathf.Clamp01(TotalPower / required);
        return world.PlanetValue(target) * feasibility / (1f + required / (ShipPower * 5f));
    }

    private float RequiredToTake(Planet target)
    {
        float defense = EstimatedFleetPower(target) + Strength.Defenses(target);
        return Mathf.Max(ShipPower * personality.strikeMinShips, defense * personality.attackPowerMargin);
    }

    private Faction BestUntargetedFaction(out float bestScore)
    {
        Faction best = null;
        bestScore = 0f;

        foreach (KeyValuePair<Faction, float> entry in targetScores)
        {
            if (IsCampaignTarget(entry.Key) || OnCooldown(entry.Key)) continue;

            if (entry.Value > bestScore)
            {
                bestScore = entry.Value;
                best = entry.Key;
            }
        }
        return best;
    }

    private bool IsCampaignTarget(Faction target)
    {
        foreach (Campaign campaign in campaigns)
        {
            if (campaign.target == target) return true;
        }
        return false;
    }

    private void StartCampaign(Faction target)
    {
        Campaign campaign = new Campaign { target = target, startedAt = now, lastProgressAt = now };
        campaigns.Add(campaign);
        RefreshCampaignObjective(campaign);
        Log($"Campaign started against {Name(target)}");
    }

    private void EndCampaign(int index, string reason)
    {
        campaigns.RemoveAt(index);
        Log(reason);
    }

    private void RefreshCampaignObjective(Campaign campaign)
    {
        if (!bestObjectives.TryGetValue(campaign.target, out Planet objective)) return;

        Planet current = world.FindPlanet(campaign.objectivePlanet);
        bool currentValid = current != null && current.owner == campaign.target && BordersOwned(current);
        if (currentValid && current != objective && ScoreObjective(objective) < ScoreObjective(current) * (1f + personality.objectiveSwitchMargin))
        {
            objective = current;
        }

        Planet staging = world.FindPlanet(campaign.stagingPlanet);
        if (staging == null || !ownedSet.Contains(staging) || !staging.IsConnectedTo(objective))
        {
            staging = ChooseStaging(objective);
        }

        if (staging == null) return;

        if (campaign.objectivePlanet != objective.planetName)
        {
            campaign.objectivePlanet = objective.planetName;
            Log($"Next objective vs {Name(campaign.target)}: {objective.planetName} (staging {staging.planetName})");
        }

        campaign.stagingPlanet = staging.planetName;
        campaign.requiredPower = RequiredToTake(objective);
    }

    private Planet ChooseStaging(Planet objective)
    {
        Planet staging = null;
        float bestScore = float.MinValue;

        foreach (Planet neighbor in objective.connections)
        {
            if (neighbor == null || !ownedSet.Contains(neighbor)) continue;

            float score = OwnPowerAt(neighbor) - (ThreatAt(neighbor) - EstimatedFleetPower(objective)) * 0.5f + (neighbor.hasCapitalShipyard ? ShipPower : 0f);
            if (score > bestScore)
            {
                bestScore = score;
                staging = neighbor;
            }
        }
        return staging;
    }

    private bool BordersOwned(Planet planet)
    {
        foreach (Planet neighbor in planet.connections)
        {
            if (neighbor != null && ownedSet.Contains(neighbor)) return true;
        }
        return false;
    }

    private float OwnPowerAt(Planet planet)
    {
        float power = 0f;
        foreach (GalacticFleet fleet in myFleets)
        {
            if (!fleet.IsTraveling && fleet.currentPlanet == planet)
            {
                power += Strength.Of(fleet);
            }
        }
        return power;
    }

    private void PlanMilitary()
    {
        RefreshTasks();
        CollectFleets();
        ReleaseSurplus();

        foreach (MilitaryTask task in activeTasks)
        {
            FillTask(task);
        }

        HandleEmergencies();
        LaunchAttacks();
        LaunchStrikes();
        SendIdleToRally();
        MergeIdleFleets();
        PublishOrders();
    }

    private void RefreshTasks()
    {
        neededThisThink.Clear();
        int detachment = Mathf.Max(1, personality.minDetachmentShips);

        foreach (Campaign campaign in campaigns)
        {
            if (campaign.suspended) continue;

            Planet staging = world.FindPlanet(campaign.stagingPlanet);
            if (staging == null || !ownedSet.Contains(staging)) continue;

            // Holding the staging world against whatever the enemy has parked next door is capped like any
            // other defence - otherwise an arms race at one border soaks up the entire navy.
            float defenseNeed = ThreatAt(staging) * personality.defensePowerMargin - Strength.Defenses(staging);
            defenseNeed = Mathf.Min(defenseNeed, TotalPower * personality.maxDefenseShare);
            NeedTask(OrderKind.Stage, staging, Mathf.Max(campaign.requiredPower, defenseNeed), 60f * personality.aggression, false);
        }

        foreach (Planet planet in owned)
        {
            if (neededThisThink.Contains(Key(OrderKind.Stage, planet))) continue;

            float threatHere = ThreatAt(planet);
            if (threatHere <= 0f) continue;

            float need = threatHere * personality.defensePowerMargin - Strength.Defenses(planet);
            if (need <= 0f) continue;

            float value = world.PlanetValue(planet);
            bool critical = planet.hasCapitalShipyard || value >= personality.criticalPlanetValue;
            if (!critical && need > TotalPower * 1.5f) continue;

            if (critical && !LegacyDefense) need = Mathf.Min(need, Mathf.Max(ShipPower, TotalPower * CriticalDefenseShare));
            else if (!critical) need = Mathf.Min(need, Mathf.Max(ShipPower, TotalPower * personality.maxDefenseShare));

            need = Mathf.Max(need, ShipPower * detachment);

            // A threat behind the front line (a raider loose in our territory) is worth more than one at a
            // border we already watch, and is worth crossing the empire to answer.
            bool interior = InteriorShare(planet) >= 0.5f;
            float raidBonus = interior || RecentLosses > 0 ? 1.5f : 1f;
            NeedTask(OrderKind.Defend, planet, need, 100f * value * personality.defensiveness * raidBonus, critical);
            MilitaryTask defend = taskBook[Key(OrderKind.Defend, planet)];
            defend.urgent = critical || interior || RecentLosses > 0;
            if (defend.threatSince < 0f) defend.threatSince = now;
            defend.standoff = !LegacyDefense && now - defend.threatSince > StandoffTime && !interior;
            if (defend.standoff)
            {
                defend.required = Mathf.Max(ShipPower * detachment, defend.required * DeterrentShare);
            }
        }

        NeedExpansionTasks();
        NeedStrikeTasks();

        if (personality.canGarrisonChokepoints)
        {
            foreach (Planet planet in owned)
            {
                if (HostileDepth(planet) > 1) continue;
                if (!world.IsChokepoint(planet) && !planet.hasCapitalShipyard) continue;
                if (neededThisThink.Contains(Key(OrderKind.Stage, planet)) || neededThisThink.Contains(Key(OrderKind.Defend, planet))) continue;

                NeedTask(OrderKind.Garrison, planet, ShipPower * detachment * personality.defensiveness, 20f * world.PlanetValue(planet) * personality.defensiveness, false);
            }
        }

        expiredKeys.Clear();
        foreach (MilitaryTask task in taskBook.Values)
        {
            if (neededThisThink.Contains(task.key)) continue;

            // Hysteresis: a task that stops being needed stays on the books for taskMemory while it still makes
            // sense, so a flicker in the threat picture doesn't cancel orders already being carried out. Strikes
            // don't linger - launching one is a fresh decision each time.
            Planet planet = world.FindPlanet(task.planetName);
            bool stillValid = planet != null && task.targetName == null
                && (task.kind == OrderKind.Expand ? planet.owner != faction : ownedSet.Contains(planet));
            bool lingers = stillValid && now - task.lastNeededAt < personality.taskMemory;

            if (!lingers)
            {
                expiredKeys.Add(task.key);
            }
        }

        foreach (string key in expiredKeys)
        {
            taskBook.Remove(key);
        }

        activeTasks.Clear();
        activeTasks.AddRange(taskBook.Values);
        activeTasks.Sort((a, b) => b.priority.CompareTo(a.priority));

        float required = 0f;
        foreach (MilitaryTask task in activeTasks)
        {
            task.assigned = 0f;
            required += task.required;
        }
        RequiredPower = required;
    }

    private void NeedExpansionTasks()
    {
        int inFlight = 0;
        foreach (Assignment assignment in assignments.Values)
        {
            if (assignment.kind == OrderKind.Expand) inFlight++;
        }

        List<(Planet planet, float priority)> candidates = new List<(Planet, float)>();
        foreach (Planet planet in owned)
        {
            foreach (Planet neighbor in planet.connections)
            {
                if (neighbor == null || ownedSet.Contains(neighbor)) continue;
                if (EstimatedFleetPower(neighbor) > 0f || Strength.Defenses(neighbor) > 0f) continue;
                if (candidates.Exists(c => c.planet == neighbor)) continue;

                float weight = neighbor.owner == null ? 50f * personality.expansion : 45f * personality.aggression;
                candidates.Add((neighbor, weight * world.PlanetValue(neighbor)));
            }
        }

        candidates.Sort((a, b) => b.priority.CompareTo(a.priority));

        int allowed = personality.maxConcurrentExpansions;
        for (int i = 0; i < candidates.Count && i < allowed; i++)
        {
            string key = Key(OrderKind.Expand, candidates[i].planet);
            if (!taskBook.ContainsKey(key) && inFlight >= allowed) continue;

            NeedTask(OrderKind.Expand, candidates[i].planet, ShipPower * 0.5f, candidates[i].priority, false);
        }
    }

    // Enemy planets we should simply take, outside of any campaign:
    //  - pockets: an enemy world mostly surrounded by ours (a leftover enclave deep in our territory) that
    //    only helps its owner while it stands;
    //  - reclaims: a world that was ours until recently, typically left lightly held by a raider moving on.
    // Each gathers enough force at an owned neighbour and then strikes, like a mini-campaign.
    private void NeedStrikeTasks()
    {
        List<(Planet target, Planet staging, float required, float priority, bool reclaim)> candidates = new List<(Planet, Planet, float, float, bool)>();

        foreach (Planet planet in world.planets)
        {
            if (planet == null || planet.owner == null || planet.owner == faction || planet.owner.isNeutral) continue;
            if (neededThisThink.Contains(Key(OrderKind.Expand, planet))) continue;
            if (IsCampaignObjective(planet)) continue;

            float interior = InteriorShare(planet);
            bool pocket = interior >= 0.6f;
            bool reclaim = WasRecentlyLost(planet);
            if (!pocket && !reclaim) continue;

            float defense = EstimatedFleetPower(planet) + Strength.Defenses(planet);
            float required = Mathf.Max(ShipPower * 1.5f, defense * personality.attackPowerMargin);
            if (required > TotalPower * 0.6f) continue;

            Planet staging = null;
            if (taskBook.TryGetValue(StrikePrefix + planet.planetName, out MilitaryTask existing))
            {
                Planet previous = world.FindPlanet(existing.planetName);
                if (previous != null && ownedSet.Contains(previous) && previous.IsConnectedTo(planet)) staging = previous;
            }
            if (staging == null) staging = ChooseStaging(planet);
            if (staging == null) continue;

            float cheapness = Mathf.Clamp(ShipPower * 6f / required, 0.3f, 3f);
            float weight = (pocket ? 55f * personality.aggression : 0f)
                + (reclaim ? 90f * (1f + personality.vengefulness * 0.5f) : 0f);
            candidates.Add((planet, staging, required, world.PlanetValue(planet) * weight * cheapness, reclaim));
        }

        candidates.Sort((a, b) => b.priority.CompareTo(a.priority));
        int allowed = Mathf.Max(1, personality.maxConcurrentExpansions + 1);
        for (int i = 0; i < candidates.Count && i < allowed; i++)
        {
            var c = candidates[i];
            MilitaryTask task = NeedTask(StrikePrefix + c.target.planetName, OrderKind.Stage, c.staging.planetName, c.required, c.priority, false);
            task.targetName = c.target.planetName;
            task.urgent = c.reclaim;
        }
    }

    // Share of a planet's neighbours that we own (1 = completely surrounded by us).
    private float InteriorShare(Planet planet)
    {
        int total = 0;
        int ours = 0;
        foreach (Planet neighbor in planet.connections)
        {
            if (neighbor == null) continue;
            total++;
            if (ownedSet.Contains(neighbor)) ours++;
        }
        return total > 0 ? (float)ours / total : 0f;
    }

    private bool IsCampaignObjective(Planet planet)
    {
        foreach (Campaign campaign in campaigns)
        {
            if (!campaign.suspended && campaign.objectivePlanet == planet.planetName) return true;
        }
        return false;
    }

    private void NeedTask(OrderKind kind, Planet planet, float required, float priority, bool critical)
    {
        NeedTask(Key(kind, planet), kind, planet.planetName, required, priority, critical);
    }

    private MilitaryTask NeedTask(string key, OrderKind kind, string planetName, float required, float priority, bool critical)
    {
        if (!taskBook.TryGetValue(key, out MilitaryTask task))
        {
            task = new MilitaryTask { key = key, kind = kind, planetName = planetName };
            taskBook[key] = task;
        }

        task.planetName = planetName;
        task.required = required;
        task.priority = priority;
        task.critical = critical;
        task.urgent = false;
        task.lastNeededAt = now;
        neededThisThink.Add(key);
        return task;
    }

    private static string Key(OrderKind kind, Planet planet)
    {
        return $"{kind}:{planet.planetName}";
    }

    private void CollectFleets()
    {
        idle.Clear();
        liveFleetNames.Clear();

        foreach (GalacticFleet fleet in myFleets)
        {
            if (fleet.ships.Count == 0) continue;

            string fleetName = fleet.gameObject.name;
            liveFleetNames.Add(fleetName);
            bool busy = fleet.IsTraveling || fleet.IsHolding;

            if (assignments.TryGetValue(fleetName, out Assignment assignment))
            {
                if (assignment.kind == OrderKind.Attack)
                {
                    if (busy) continue;
                    assignments.Remove(fleetName);
                }
                else if (assignment.taskKey != RallyKey)
                {
                    bool atPost = !fleet.IsTraveling && fleet.currentPlanet != null && fleet.currentPlanet.planetName == assignment.planetName;
                    if (atPost && assignment.arrivedAt < 0f) assignment.arrivedAt = now;

                    if (taskBook.TryGetValue(assignment.taskKey, out MilitaryTask task) && (busy || ReachOrStay(fleet, assignment)))
                    {
                        task.assigned += Strength.Of(fleet);
                        continue;
                    }
                    // Its job lapsed: it still holds the post for its minimum commitment before being re-tasked.
                    if (atPost && Committed(fleet, assignment)) continue;
                    assignments.Remove(fleetName);
                }
                else if (!busy && fleet.currentPlanet != null && fleet.currentPlanet.planetName == assignment.planetName && assignment.arrivedAt < 0f)
                {
                    assignment.arrivedAt = now; // Reached the rally point (still free for any real task).
                }
            }

            if (!busy)
            {
                idle.Add(fleet);
            }
        }

        expiredKeys.Clear();
        foreach (string fleetName in assignments.Keys)
        {
            if (!liveFleetNames.Contains(fleetName)) expiredKeys.Add(fleetName);
        }
        foreach (string fleetName in expiredKeys)
        {
            assignments.Remove(fleetName);
        }
    }

    private bool ReachOrStay(GalacticFleet fleet, Assignment assignment)
    {
        if (fleet.currentPlanet != null && fleet.currentPlanet.planetName == assignment.planetName) return true;

        Planet target = world.FindPlanet(assignment.planetName);
        bool sent = target != null && IsRouteSafe(fleet.currentPlanet, target) && fleet.TrySetDestination(target);
        if (sent) NoteMove(fleet, "Resend " + assignment.kind);
        return sent;
    }

    private void ReleaseSurplus()
    {
        foreach (MilitaryTask task in activeTasks)
        {
            float keep = task.standoff ? 1.15f : 1.75f; // A guard in a standoff gives its surplus back promptly.
            if (task.kind == OrderKind.Stage || task.assigned <= task.required * keep) continue;

            foreach (GalacticFleet fleet in myFleets)
            {
                if (task.assigned - task.required <= 0f) break;
                if (fleet.ships.Count == 0 || fleet.IsTraveling || fleet.IsHolding) continue;
                if (!assignments.TryGetValue(fleet.gameObject.name, out Assignment assignment) || assignment.taskKey != task.key) continue;
                if (now - assignment.since < personality.commitmentTime) continue;

                float power = Strength.Of(fleet);
                if (task.assigned - power < task.required) continue;

                task.assigned -= power;
                assignments.Remove(fleet.gameObject.name);
                idle.Add(fleet);
            }
        }
    }

    private void FillTask(MilitaryTask task)
    {
        if (task.assigned >= task.required) return;

        Planet planet = world.FindPlanet(task.planetName);
        if (planet == null) return;

        List<GalacticFleet> present = idle.FindAll(f => f.currentPlanet == planet);
        present.Sort((a, b) => Strength.Of(a).CompareTo(Strength.Of(b)));
        foreach (GalacticFleet fleet in present)
        {
            if (task.assigned >= task.required) break;
            Take(task, fleet, planet);
        }

        while (task.assigned < task.required)
        {
            GalacticFleet fleet = BestCandidate(task, planet, idle);
            if (fleet == null) break;

            Take(task, fleet, planet);
        }
    }

    private GalacticFleet BestCandidate(MilitaryTask task, Planet planet, List<GalacticFleet> pool)
    {
        float need = task.required - task.assigned;
        int detachment = task.kind == OrderKind.Expand ? 1 : Mathf.Max(1, personality.minDetachmentShips);
        GalacticFleet best = null;
        int bestHops = int.MaxValue;

        foreach (GalacticFleet fleet in pool)
        {
            int hops = world.Hops(fleet.currentPlanet, planet);
            if (hops == int.MaxValue || hops >= bestHops) continue;
            if (hops > personality.responseRadiusHops && !task.critical && task.kind != OrderKind.Stage) continue;

            bool bigEnough = fleet.ships.Count >= detachment || Strength.Of(fleet) >= need || hops <= 1;
            if (!bigEnough) continue;
            if (!IsRouteSafe(fleet.currentPlanet, planet)) continue;

            best = fleet;
            bestHops = hops;
        }
        return best;
    }

    private void Take(MilitaryTask task, GalacticFleet fleet, Planet planet)
    {
        float need = task.required - task.assigned;
        GalacticFleet sent = fleet;
        int detachment = task.kind == OrderKind.Expand ? 1 : Mathf.Max(1, personality.minDetachmentShips);

        if (Strength.Of(fleet) > need * 1.5f)
        {
            float perShip = Strength.Of(fleet) / fleet.ships.Count;
            int count = Mathf.Max(detachment, Mathf.CeilToInt(need * 1.1f / perShip));
            if (fleet.ships.Count - count >= Mathf.Max(1, personality.minDetachmentShips))
            {
                GalacticFleet split = SplitOff(fleet, count);
                if (split != null) sent = split;
            }
        }

        if (sent == fleet)
        {
            idle.Remove(fleet);
        }

        if (sent.currentPlanet != planet && !sent.TrySetDestination(planet))
        {
            if (sent == fleet) idle.Add(fleet);
            return;
        }

        Assign(sent, task.key, task.kind, planet);
        task.assigned += Strength.Of(sent);
    }

    // Under-filled defences and urgent strikes (taking back lost worlds) pull ships off lower-priority jobs.
    // Nearby donors first; urgent tasks then reach across the whole empire. A big donor fleet sends a
    // detachment sized to the need rather than abandoning its own post wholesale.
    private void HandleEmergencies()
    {
        foreach (MilitaryTask task in activeTasks)
        {
            bool isDefense = task.kind == OrderKind.Defend;
            bool isUrgentStrike = task.targetName != null && task.urgent;
            if (!isDefense && !isUrgentStrike) continue;
            if (task.assigned >= task.required * 0.8f) continue;

            Planet planet = world.FindPlanet(task.planetName);
            if (planet == null) continue;

            PullDonors(task, planet, personality.responseRadiusHops);
            if (task.assigned < task.required * 0.8f && (task.critical || task.urgent))
            {
                PullDonors(task, planet, int.MaxValue);
            }
        }
    }

    private void PullDonors(MilitaryTask task, Planet planet, int radius)
    {
        int detachment = Mathf.Max(1, personality.minDetachmentShips);
        List<GalacticFleet> donors = new List<GalacticFleet>(myFleets);
        donors.Sort((a, b) => world.Hops(a.currentPlanet, planet).CompareTo(world.Hops(b.currentPlanet, planet)));

        foreach (GalacticFleet fleet in donors)
        {
            if (task.assigned >= task.required) break;
            if (fleet == null || fleet.ships.Count == 0 || fleet.IsTraveling || fleet.IsHolding) continue;
            if (!assignments.TryGetValue(fleet.gameObject.name, out Assignment assignment)) continue;
            if (!taskBook.TryGetValue(assignment.taskKey, out MilitaryTask current) || current == task) continue;
            if (!task.critical && (assignment.arrivedAt < 0f || now - assignment.arrivedAt < personality.commitmentTime)) continue;

            // A raid in our territory may take from posts that outrank it, but only what they can spare above
            // their deterrent; a critical guard always keeps its deterrent.
            bool outranked = current.priority * personality.emergencyPriorityRatio > task.priority;
            bool raidResponse = !LegacyDefense && task.kind == OrderKind.Defend && task.urgent;
            if (outranked && !raidResponse) continue;
            bool guarding = current.kind == OrderKind.Defend || current.kind == OrderKind.Garrison || current.kind == OrderKind.Stage;
            float floor = (outranked || (current.kind == OrderKind.Defend && current.critical)) && guarding
                ? current.required * (LegacyDefense ? 1f : DeterrentShare) : 0f;
            float spare = current.assigned - floor;
            if (spare <= 0f) continue;

            int hops = world.Hops(fleet.currentPlanet, planet);
            if (hops == int.MaxValue || hops > radius) continue;
            if (!IsRouteSafe(fleet.currentPlanet, planet)) continue;

            GalacticFleet sent = fleet;
            float need = Mathf.Min(task.required - task.assigned, spare);
            float power = Strength.Of(fleet);
            if (power > spare && fleet.ships.Count <= detachment) continue; // Can't send it without dropping below the deterrent.
            if ((power > need * 1.5f || power > spare) && fleet.ships.Count > detachment)
            {
                float perShip = power / fleet.ships.Count;
                int count = Mathf.Clamp(Mathf.CeilToInt(need * 1.1f / perShip), 1, fleet.ships.Count - 1);
                GalacticFleet split = SplitOff(fleet, count);
                if (split != null) sent = split;
            }

            if (sent.currentPlanet != planet && !sent.TrySetDestination(planet))
            {
                if (sent != fleet) Merge(sent, fleet);
                continue;
            }

            float sentPower = Strength.Of(sent);
            current.assigned -= sentPower;
            Assign(sent, task.key, task.kind, planet);
            task.assigned += sentPower;
            string why = task.targetName != null ? $"retake {task.targetName}" : $"defend {planet.planetName}";
            Log($"Emergency: sent {sent.ships.Count} ships from {current.kind} {current.planetName} to {why}");
        }
    }

    // Strike tasks fire once enough has gathered at the staging world.
    private void LaunchStrikes()
    {
        foreach (MilitaryTask task in activeTasks)
        {
            if (task.targetName == null) continue;

            Planet staging = world.FindPlanet(task.planetName);
            Planet target = world.FindPlanet(task.targetName);
            if (staging == null || target == null || target.owner == faction) continue;

            List<GalacticFleet> gathered = new List<GalacticFleet>();
            float power = 0f;
            foreach (GalacticFleet fleet in myFleets)
            {
                if (fleet.ships.Count == 0 || fleet.IsTraveling || fleet.IsHolding || fleet.currentPlanet != staging) continue;
                if (!assignments.TryGetValue(fleet.gameObject.name, out Assignment assignment) || assignment.taskKey != task.key) continue;

                gathered.Add(fleet);
                power += Strength.Of(fleet);
            }

            if (gathered.Count == 0 || power < task.required) continue;

            gathered.Sort((a, b) => Strength.Of(b).CompareTo(Strength.Of(a)));
            GalacticFleet strike = gathered[0];
            for (int i = 1; i < gathered.Count; i++)
            {
                Merge(gathered[i], strike);
            }

            if (strike.TrySetDestination(target))
            {
                idle.Remove(strike);
                Assign(strike, $"{OrderKind.Attack}:{target.planetName}", OrderKind.Attack, target);
                Log($"Strike on {target.planetName} ({(WasRecentlyLost(target) ? "retake" : "clearing pocket")}) with {Strength.Of(strike):0}");
            }
        }
    }

    private bool IsRouteSafe(Planet from, Planet to)
    {
        List<Planet> path = GalacticPathfinder.FindPath(from, to, faction);
        if (path.Count < 2) return from == to;

        for (int i = 1; i < path.Count - 1; i++)
        {
            Planet waypoint = path[i];
            if (EstimatedFleetPower(waypoint) > 0f || (waypoint.owner == faction && GroundCampaign.OrbitDenied(waypoint))) return false;
            if (!ownedSet.Contains(waypoint) && Strength.Defenses(waypoint) > 0f) return false;
        }
        return true;
    }

    // Dev measurement (GalacticSim report): every hyperspace departure the brain orders, and how many of them
    // set off again soon after the fleet's previous order - the "can't make up its mind" moves.
    public int MovesOrdered { get; private set; }
    public readonly Dictionary<string, int> QuickMoves = new Dictionary<string, int>();
    private readonly Dictionary<string, (float at, string what)> lastMove = new Dictionary<string, (float, string)>();
    public const float QuickMoveWindow = 90f;

    private void NoteMove(GalacticFleet fleet, string what)
    {
        if (fleet == null || !fleet.IsTraveling) return;
        MovesOrdered++;
        string fleetName = fleet.gameObject.name;
        if (lastMove.TryGetValue(fleetName, out (float at, string what) previous) && now - previous.at < QuickMoveWindow)
        {
            string key = previous.what + " -> " + what;
            QuickMoves[key] = QuickMoves.TryGetValue(key, out int n) ? n + 1 : 1;
        }
        lastMove[fleetName] = (now, what);
    }

    private void Assign(GalacticFleet fleet, string taskKey, OrderKind kind, Planet planet)
    {
        string fleetName = fleet.gameObject.name;
        NoteMove(fleet, kind.ToString());
        if (assignments.TryGetValue(fleetName, out Assignment existing) && existing.taskKey == taskKey && existing.planetName == planet.planetName)
        {
            return;
        }

        bool alreadyThere = !fleet.IsTraveling && fleet.currentPlanet == planet;
        assignments[fleetName] = new Assignment { taskKey = taskKey, kind = kind, planetName = planet.planetName, since = now, arrivedAt = alreadyThere ? now : -1f };
    }

    private GalacticFleet SplitOff(GalacticFleet source, int count)
    {
        Planet planet = source.currentPlanet;
        if (planet == null || FleetPanel.Instance == null) return null;

        int slot = planet.FindFreeSlot();
        if (slot < 0) return null;

        GalacticFleet split = FleetPanel.Instance.CreateFleetInSlot(planet, slot);
        if (split == null) return null;

        split.faction = faction;
        for (int i = 0; i < count && source.ships.Count > 1; i++)
        {
            source.TransferShipTo(source.ships[source.ships.Count - 1], split);
        }
        return split;
    }

    private void Merge(GalacticFleet from, GalacticFleet into)
    {
        for (int i = from.ships.Count - 1; i >= 0; i--)
        {
            from.TransferShipTo(from.ships[i], into);
        }
        assignments.Remove(from.gameObject.name);
    }

    private void LaunchAttacks()
    {
        foreach (Campaign campaign in campaigns)
        {
            campaign.stagedPower = 0f;
            if (campaign.suspended) continue;

            Planet staging = world.FindPlanet(campaign.stagingPlanet);
            Planet objective = world.FindPlanet(campaign.objectivePlanet);
            if (staging == null || objective == null || objective.owner == faction) continue;

            string stageKey = Key(OrderKind.Stage, staging);
            List<GalacticFleet> staged = new List<GalacticFleet>();
            foreach (GalacticFleet fleet in myFleets)
            {
                if (fleet.ships.Count == 0 || fleet.IsTraveling || fleet.IsHolding || fleet.currentPlanet != staging) continue;

                bool stagedHere = assignments.TryGetValue(fleet.gameObject.name, out Assignment assignment)
                    && (assignment.taskKey == stageKey || assignment.taskKey == RallyKey);
                if (!stagedHere) continue;

                staged.Add(fleet);
                campaign.stagedPower += Strength.Of(fleet);
            }

            if (staged.Count == 0 || campaign.stagedPower < campaign.requiredPower) continue;

            staged.Sort((a, b) => Strength.Of(b).CompareTo(Strength.Of(a)));
            GalacticFleet strike = staged[0];
            for (int i = 1; i < staged.Count; i++)
            {
                Merge(staged[i], strike);
            }

            if (strike.TrySetDestination(objective))
            {
                campaign.lastProgressAt = now;
                idle.Remove(strike);
                Assign(strike, $"{OrderKind.Attack}:{objective.planetName}", OrderKind.Attack, objective);
                Log($"Attacking {objective.planetName} with {Strength.Of(strike):0} vs est. {EstimatedFleetPower(objective) + Strength.Defenses(objective):0}");
            }
        }
    }

    private void SendIdleToRally()
    {
        Planet rally = ChooseRally();
        if (rally == null) return;

        foreach (GalacticFleet fleet in idle)
        {
            if (fleet.ships.Count == 0) continue;

            // Just reached the previous rally point (still ours): it waits there out its commitment rather than
            // chasing a rally point that has moved.
            if (fleet.currentPlanet != rally && assignments.TryGetValue(fleet.gameObject.name, out Assignment previous)
                && previous.taskKey == RallyKey && previous.planetName == fleet.currentPlanet.planetName
                && ownedSet.Contains(fleet.currentPlanet) && Committed(fleet, previous))
            {
                continue;
            }

            if (fleet.currentPlanet != rally)
            {
                if (!IsRouteSafe(fleet.currentPlanet, rally) || !fleet.TrySetDestination(rally)) continue;
            }

            Assign(fleet, RallyKey, OrderKind.Rally, rally);
        }
        idle.Clear();
    }

    private Planet ChooseRally()
    {
        foreach (Campaign campaign in campaigns)
        {
            if (campaign.suspended) continue;

            Planet staging = world.FindPlanet(campaign.stagingPlanet);
            if (staging != null && ownedSet.Contains(staging))
            {
                RallyPlanet = staging.planetName;
                return staging;
            }
        }

        Planet current = world.FindPlanet(RallyPlanet);
        Planet best = null;
        float bestScore = float.MinValue;

        foreach (Planet planet in owned)
        {
            float score = RallyScore(planet);
            if (score > bestScore)
            {
                bestScore = score;
                best = planet;
            }
        }

        if (current != null && ownedSet.Contains(current) && best != null && bestScore < RallyScore(current) + 3f)
        {
            best = current;
        }

        RallyPlanet = best != null ? best.planetName : null;
        return best;
    }

    private float RallyScore(Planet planet)
    {
        int depth = HostileDepth(planet);
        float score = world.PlanetValue(planet);
        if (planet.hasCapitalShipyard) score += 5f;
        if (depth == 1) score -= 2f;
        if (depth != int.MaxValue) score -= Mathf.Abs(depth - 2) * 0.5f;
        return score;
    }

    private void MergeIdleFleets()
    {
        for (int i = 0; i < myFleets.Count; i++)
        {
            GalacticFleet into = myFleets[i];
            if (!CanMerge(into) || !assignments.TryGetValue(into.gameObject.name, out Assignment a)) continue;

            for (int j = i + 1; j < myFleets.Count; j++)
            {
                GalacticFleet from = myFleets[j];
                if (!CanMerge(from) || from.currentPlanet != into.currentPlanet) continue;
                if (!assignments.TryGetValue(from.gameObject.name, out Assignment b)) continue;
                if (a.taskKey != b.taskKey || a.planetName != b.planetName) continue;

                if (from.ships.Count > into.ships.Count)
                {
                    Merge(into, from);
                    break;
                }

                Merge(from, into);
            }
        }
    }

    private static bool CanMerge(GalacticFleet fleet)
    {
        return fleet != null && fleet.ships.Count > 0 && !fleet.IsTraveling && !fleet.IsHolding && fleet.currentPlanet != null;
    }

    private void PublishOrders()
    {
        orders.Clear();
        foreach (KeyValuePair<string, Assignment> entry in assignments)
        {
            orders[entry.Key] = new FleetOrder { fleetName = entry.Key, kind = entry.Value.kind, planetName = entry.Value.planetName };
        }
    }
}
