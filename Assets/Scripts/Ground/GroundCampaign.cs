using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class GroundCampaign
{
    public const float BatteryKillChance = 0.001f;
    public const int SmallShipPopulation = 1;
    public const float RepairInterval = 90f;
    public const float UnrestRate = 1f / 240f;
    public const float CityUnrest = 1.5f;
    public const float DeportUnrest = 2f;
    public const float UprisingStrength = 0.4f;
    public const float UprisingCasualties = 0.12f;
    public const int DeportCost = 150;
    public const float DeportBaseRate = 1f / 180f;
    public const float DeportPerTransport = 1f / 360f;
    public const float ColonistRate = 1f / 300f;
    public const float SlaughterKeep = 0.3f;
    public const float SiegeGrace = 90f;
    public const float SiegeInterval = 10f;
    public const float SiegeAttrition = 0.015f;
    public const int SiegeUpkeepPerRegiment = 2;
    public const float UnsuppliedPenalty = 0.15f;
    public const float BombardInterval = 20f;
    public const float BombardStep = 0.25f;
    public const float BombardDecay = 1f / 240f;
    public const float BombardFortification = 0.5f;
    public const float BombardTroopLoss = 0.06f;
    public const float BombardPopulationLoss = 0.05f;
    public const float BombardRuinChance = 0.25f;

    public static event Action<Planet, GalacticFleet, ShipEntry> BatteryKill;
    public static event Action<Planet, Sector> Uprising;
    public static event Action<Planet> Settled;

    private static float repairTimer;
    private static float siegeTimer;
    private static float bombardTimer;
    private static readonly HashSet<string> settledAnnounced = new HashSet<string>();
    private static readonly Dictionary<string, Faction> bombarding = new Dictionary<string, Faction>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        BatteryKill = null;
        Uprising = null;
        Settled = null;
        repairTimer = siegeTimer = bombardTimer = 0f;
        settledAnnounced.Clear();
        bombarding.Clear();
    }

    public static bool IsHuman(Faction faction) => faction != null && !faction.IsAvanti;
    public static bool IsAvanti(Faction faction) => faction != null && faction.IsAvanti;
    public static bool IsCity(Sector sector) => sector != null && (sector.capital || sector.slots.Any(b => b.Complete && b.kind == GroundBuildingKind.Spaceport) || sector.slots.Count(b => b.Complete) >= 2);
    public static bool IsSmall(ShipEntry ship) => ship != null && ship.type != null && !ship.IsHero && ship.type.populationCost <= SmallShipPopulation;

    public static void Populate(Planet planet, Sector sector, Faction owner)
    {
        if (sector.peopled) return;
        sector.peopled = true;
        if (owner == null) return;
        if (owner.IsAvanti)
        {
            sector.avanti = 1f;
            if (!sector.capital && planet != null && planet.GroundBattlesEnabled && Seed(planet.planetName, sector.index, 1) < SlaveCampShare)
                sector.captives = Mathf.Lerp(0.3f, 0.7f, Seed(planet.planetName, sector.index, 2));
        }
        else sector.humans = 1f;
    }

    public const float SlaveCampShare = 0.45f;

    private static float Seed(string name, int index, int salt)
    {
        uint hash = 2166136261u;
        foreach (char c in name ?? "") hash = (hash ^ c) * 16777619u;
        hash = (hash ^ (uint)(index * 31 + salt * 977)) * 16777619u;
        hash ^= hash >> 13;
        hash *= 0x5bd1e995u;
        hash ^= hash >> 15;
        return (hash & 0xFFFFFF) / (float)0x1000000;
    }

    public static void EnsurePeople(Planet planet)
    {
        foreach (Sector sector in planet.Sectors) Populate(planet, sector, sector.owner ?? planet.owner);
    }

    public static bool IsSettled(Planet planet) => planet != null && !planet.Sectors.Any(s => s.HasAvanti);

    public static bool ConstructionBlocked(Planet planet) =>
        planet != null && IsHuman(planet.owner) && planet.GroundBattlesEnabled && !IsSettled(planet);

    public static string ConstructionBlockedReason(Planet planet) =>
        ConstructionBlocked(planet) ? "Avanti remain on this world - purge or deport them before building" : null;

    public static bool OrbitDenied(Planet planet)
    {
        if (planet == null || planet.owner == null) return false;
        Faction orbit = GroundWar.OrbitHolder(planet);
        return orbit != null && orbit != planet.owner;
    }

    public static string OrbitalBlockedReason(Planet planet) =>
        OrbitDenied(planet) ? "Enemy ships hold orbit - drive them off before building here" : ConstructionBlockedReason(planet);

    public static string StructureBlockedReason(Planet planet)
    {
        string reason = OrbitalBlockedReason(planet);
        if (reason != null || planet == null) return reason;
        if (planet.HostileInOrbit()) return "Enemy ships are in orbit";
        if (planet.LockoutLeft > 0f) return $"Enemy ships were just here - orbital construction resumes in {Mathf.CeilToInt(planet.LockoutLeft)}s";
        if (planet.UnderConstruction) return "Orbital construction already under way";
        return null;
    }

    public static float AverageHumans(Planet planet) => planet.Sectors.Count == 0 ? 1f : planet.Sectors.Average(s => s.humans);
    public static float AverageAvanti(Planet planet) => planet.Sectors.Count == 0 ? 1f : planet.Sectors.Average(s => s.avanti);
    public static float AverageCaptives(Planet planet) => planet.Sectors.Count == 0 ? 0f : planet.Sectors.Average(s => s.captives);

    public static float IncomeFactor(Planet planet)
    {
        if (planet == null || planet.owner == null || !planet.GroundBattlesEnabled || planet.Sectors.Count == 0) return 1f;
        if (IsBesieged(planet) && SiegeTime(planet) > SiegeGrace) return 0f;
        if (planet.owner.IsAvanti) return Mathf.Clamp(0.5f + 0.5f * AverageAvanti(planet) + 0.3f * AverageCaptives(planet), 0.25f, 1.2f);
        return Mathf.Clamp(0.35f + 0.65f * AverageHumans(planet), 0.25f, 1f);
    }

    public static bool BatteryActive(Planet planet, out Faction holder)
    {
        holder = null;
        return GroundBuildings.HasAny(planet, GroundBuildingKind.DefenseBattery, out holder);
    }

    public static bool Supplied(Planet planet, Sector sector)
    {
        if (planet == null || sector == null || sector.owner == null) return false;
        if (GroundWar.HoldsOrbit(planet, sector.owner)) return true;
        return GroundRegions.Connected(planet, sector);
    }

    public static bool IsBesieged(Planet planet)
    {
        if (planet == null || planet.owner == null || planet.Sectors.Count == 0) return false;
        Faction orbit = GroundWar.OrbitHolder(planet);
        return (orbit != null && orbit != planet.owner) || GroundWar.IsContested(planet);
    }

    public static Sector SiegeSector(Planet planet) => GroundWar.Capital(planet) ?? planet.Sectors.FirstOrDefault();

    public static float SiegeTime(Planet planet)
    {
        Sector sector = SiegeSector(planet);
        return sector != null ? sector.siegeTime : 0f;
    }

    public static float Fortification(Sector sector) => 1f - BombardFortification * Mathf.Clamp01(sector.bombardment);

    public static void Tick(float deltaTime)
    {
        Minefields.Tick(deltaTime);
        foreach (Planet planet in Planet.All.ToArray())
        {
            if (planet == null || planet.Sectors.Count == 0) continue;
            EnsurePeople(planet);
            BatteryFire(planet, deltaTime);
            PopulationTick(planet, deltaTime);
            SiegeClock(planet, deltaTime);
            foreach (Sector sector in planet.Sectors) sector.bombardment = Mathf.Max(0f, sector.bombardment - BombardDecay * deltaTime);
        }

        repairTimer += deltaTime;
        if (repairTimer >= RepairInterval)
        {
            repairTimer -= RepairInterval;
            Repair();
        }

        siegeTimer += deltaTime;
        if (siegeTimer >= SiegeInterval)
        {
            siegeTimer -= SiegeInterval;
            SiegeAttritionTick();
        }

        bombardTimer += deltaTime;
        if (bombardTimer >= BombardInterval)
        {
            bombardTimer -= BombardInterval;
            BombardTick();
        }
    }

    private static void BatteryFire(Planet planet, float deltaTime)
    {
        if (!BatteryActive(planet, out Faction holder)) return;
        float chance = 1f - Mathf.Pow(1f - BatteryKillChance, deltaTime);
        foreach (GalacticFleet fleet in GalacticFleet.All.ToArray())
        {
            if (fleet == null || fleet.faction == null || fleet.faction == holder || fleet.AwaitingBattle || !fleet.IsPresentAt(planet)) continue;
            if (UnityEngine.Random.value >= chance) continue;
            List<ShipEntry> small = fleet.ships.Where(IsSmall).ToList();
            if (small.Count == 0) continue;
            ShipEntry victim = small[UnityEngine.Random.Range(0, small.Count)];
            string label = victim.IsTransport ? victim.army.armyName : victim.shipName;
            fleet.RemoveShip(victim);
            if (fleet != null && fleet.ships.Count > 0) fleet.EnsureValidLead();
            BatteryKill?.Invoke(planet, fleet, victim);
            if (Strength.IsPlayer(fleet.faction)) Toast.Show($"The defence battery on {planet.planetName} destroyed {label}.");
            else if (Strength.IsPlayer(holder)) Toast.Show($"Our guns on {planet.planetName} destroyed the enemy {label}.");
        }
    }

    private static void PopulationTick(Planet planet, float deltaTime)
    {
        foreach (Sector sector in planet.Sectors)
        {
            if (IsHuman(sector.owner) && sector.HasAvanti)
            {
                float suppression = 1f / (1f + sector.Power / 200f);
                float rate = UnrestRate * sector.avanti * suppression * (IsCity(sector) ? CityUnrest : 1f) * (sector.deporting ? DeportUnrest : 1f);
                float before = sector.unrest;
                sector.unrest += rate * deltaTime;
                if (before < SabotageAt && sector.unrest >= SabotageAt) Sabotage(planet, sector, suppression);
                if (sector.unrest >= 1f) Rise(planet, sector);

                if (sector.deporting && sector.owner != null)
                {
                    if (!CanDeport(planet, sector, sector.owner, out _))
                    {
                        sector.deporting = false;
                    }
                    else
                    {
                        float speed = DeportBaseRate + DeportPerTransport * GroundWar.TransportsAt(planet, sector.owner);
                        sector.avanti = Mathf.Max(0f, sector.avanti - speed * deltaTime);
                        sector.deportProgress = 1f - sector.avanti;
                        if (!sector.HasAvanti)
                        {
                            sector.avanti = 0f;
                            sector.deporting = false;
                            sector.unrest = 0f;
                            if (Strength.IsPlayer(sector.owner)) Toast.Show($"{planet.planetName}: the last Avanti of the {sector.name} have been shipped off-world.");
                        }
                    }
                }
            }
            else
            {
                sector.unrest = Mathf.Max(0f, sector.unrest - deltaTime / 60f);
                sector.deporting = false;
            }
        }

        if (IsHuman(planet.owner) && IsSettled(planet))
        {
            if (settledAnnounced.Add(planet.planetName) && planet.Sectors.Any(s => s.humans < 1f))
            {
                Settled?.Invoke(planet);
                if (Strength.IsPlayer(planet.owner)) Toast.Show($"{planet.planetName} is clear of Avanti. Colonists are arriving through the Orion stargate.");
            }
            if (!IsBesieged(planet))
            {
                foreach (Sector sector in planet.Sectors)
                {
                    if (sector.owner == planet.owner) sector.humans = Mathf.Min(1f, sector.humans + ColonistRate * deltaTime);
                }
            }
        }
        else
        {
            settledAnnounced.Remove(planet.planetName);
        }
    }

    public const float SabotageAt = 0.5f;
    public const float SabotageChance = 0.35f;

    private static void Sabotage(Planet planet, Sector sector, float suppression)
    {
        List<int> targets = Enumerable.Range(0, sector.slots.Count).Where(i => GroundBuildings.Working(sector, i)).ToList();
        if (targets.Count == 0) return;
        float chance = (SabotageChance + 0.5f * sector.avanti) * suppression;
        if (UnityEngine.Random.value >= chance)
        {
            if (Strength.IsPlayer(sector.owner)) Toast.Show($"Our patrols foiled an Avanti sabotage plot in the {sector.name} on {planet.planetName}.");
            return;
        }
        int slot = targets[UnityEngine.Random.Range(0, targets.Count)];
        string building = GroundBuildings.Name(sector.slots[slot].kind);
        sector.SetRuined(slot, true);
        if (Strength.IsPlayer(sector.owner)) Toast.Show($"Avanti saboteurs wrecked the {building} in the {sector.name} on {planet.planetName}.");
    }

    private static void Rise(Planet planet, Sector sector)
    {
        sector.unrest = 0f;
        RegimentType partisans = GroundRoster.Partisans ?? GroundRoster.Militia(null);
        float rising = UprisingStrength + 0.6f * sector.avanti;
        float holders = sector.Power;
        float insurgents = partisans != null ? partisans.power * rising * (1 + (int)(sector.avanti * 2f)) : 0f;
        float roll = UnityEngine.Random.Range(0.7f, 1.3f);
        Faction owner = sector.owner;

        if (holders * roll >= insurgents)
        {
            sector.avanti = Mathf.Max(0f, sector.avanti - UprisingCasualties);
            float loss = Mathf.Clamp01(insurgents / Mathf.Max(1f, holders)) * 0.35f;
            foreach (ArmyEntry army in sector.troops) army.strength = Mathf.Max(ArmyEntry.DestroyedBelow, army.strength - loss);
            if (Strength.IsPlayer(owner)) Toast.Show($"Avanti insurgents rose in the {sector.name} on {planet.planetName} - our garrison put them down.");
            return;
        }

        sector.troops.Clear();
        sector.owner = null;
        sector.deporting = false;
        int cells = 1 + Mathf.FloorToInt(sector.avanti * 2f);
        for (int i = 0; i < cells && partisans != null; i++) sector.troops.Add(ArmyEntry.New(partisans, rising));
        Uprising?.Invoke(planet, sector);
        if (Strength.IsPlayer(owner)) Toast.Show($"UPRISING on {planet.planetName}: Avanti partisans have seized the {sector.name}.");
    }

    public static bool CanDeport(Planet planet, Sector sector, Faction faction, out string reason)
    {
        reason = null;
        if (planet == null || sector == null || faction == null) { reason = "Nothing to deport."; return false; }
        if (!IsHuman(faction)) { reason = "Only the Titans deport."; return false; }
        if (sector.owner != faction) { reason = "Hold the region first."; return false; }
        if (!sector.HasAvanti) { reason = "No Avanti left here."; return false; }
        if (!GroundWar.HoldsOrbit(planet, faction)) { reason = "Hold orbit to ship them out."; return false; }
        if (!Planet.All.Any(p => p != null && IsAvanti(p.owner))) { reason = "No Avanti world left to send them to."; return false; }
        return true;
    }

    public static bool StartDeport(Planet planet, Sector sector, Faction faction, out string reason)
    {
        if (!CanDeport(planet, sector, faction, out reason)) return false;
        if (sector.deporting) { reason = "Already under way."; return false; }
        if (GalacticState.Instance == null || !GalacticState.Instance.TrySpend(faction, DeportCost)) { reason = "Not enough credits."; return false; }
        sector.deporting = true;
        return true;
    }

    public static void OnSectorTaken(Planet planet, Sector sector, Faction previous, Faction taker)
    {
        if (!sector.peopled) Populate(planet, sector, previous ?? planet.owner);
        sector.unrest = 0f;
        sector.deporting = false;
        sector.siegeTime = 0f;
        if (IsAvanti(taker))
        {
            if (sector.humans > 0f)
            {
                sector.captives = Mathf.Clamp01(sector.captives + sector.humans * SlaughterKeep);
                sector.humans = 0f;
            }
        }
        else if (IsHuman(taker))
        {
            if (sector.HasCaptives)
            {
                sector.humans = Mathf.Clamp01(sector.humans + sector.captives);
                sector.captives = 0f;
                if (Strength.IsPlayer(taker)) Toast.Show($"{planet.planetName}: human captives freed in the {sector.name}.");
            }
        }
        if (sector.HasCaptiveHero && taker != null && HeroRace(sector.captiveHero) == taker.IsAvanti)
        {
            GroundHeroes.Free(planet, sector, taker);
        }
    }

    private static bool HeroRace(string heroId)
    {
        GroundHeroDefinition hero = GroundHeroes.Find(heroId);
        return hero != null && hero.avanti;
    }

    private static void SiegeClock(Planet planet, float deltaTime)
    {
        Sector sector = SiegeSector(planet);
        if (sector == null) return;
        if (IsBesieged(planet)) sector.siegeTime += deltaTime;
        else sector.siegeTime = Mathf.Max(0f, sector.siegeTime - deltaTime * 4f);
    }

    private static void SiegeAttritionTick()
    {
        foreach (Planet planet in Planet.All)
        {
            float time = SiegeTime(planet);
            if (time <= SiegeGrace || !IsBesieged(planet)) continue;
            float loss = SiegeAttrition * (1f + (time - SiegeGrace) / 300f);
            foreach (Sector sector in planet.Sectors)
            {
                float factor = Supplied(planet, sector) ? 1f : 2f;
                foreach (ArmyEntry army in sector.troops) army.strength = Mathf.Max(ArmyEntry.DestroyedBelow * 0.5f, army.strength - loss * factor);
                sector.troops.RemoveAll(a => a.strength < ArmyEntry.DestroyedBelow);
            }

            Faction orbit = GroundWar.OrbitHolder(planet);
            if (orbit == null || orbit == planet.owner) continue;
            int regiments = 0;
            foreach ((GalacticFleet fleet, ShipEntry transport) in GroundWar.TransportsInOrbit(planet, orbit).ToList())
            {
                regiments++;
                transport.army.strength -= loss;
                if (transport.army.strength < ArmyEntry.DestroyedBelow) fleet.RemoveShip(transport);
            }
            regiments += planet.Sectors.Where(s => s.owner == orbit).Sum(s => s.troops.Count);
            if (regiments > 0 && GalacticState.Instance != null)
            {
                int upkeep = regiments * SiegeUpkeepPerRegiment;
                if (!GalacticState.Instance.TrySpend(orbit, upkeep)) GalacticState.Instance.AddCurrency(orbit, -Mathf.Min(upkeep, GalacticState.Instance.GetCurrency(orbit)));
            }
        }
    }

    private static void Repair()
    {
        foreach (Planet planet in Planet.All)
        {
            foreach (Sector sector in planet.Sectors)
            {
                if (sector.owner == null || !sector.Damaged) continue;
                Faction orbit = GroundWar.OrbitHolder(planet);
                if (orbit != null && orbit != sector.owner) continue;
                if (IsHuman(sector.owner) && ConstructionBlocked(planet)) continue;
                foreach (int structure in sector.Structures)
                {
                    if (!sector.IsRuined(structure)) continue;
                    sector.SetRuined(structure, false);
                    break;
                }
            }
        }
    }

    public static bool CanBombard(Planet planet, Sector sector, Faction faction, out string reason)
    {
        reason = null;
        if (planet == null || sector == null || faction == null) { reason = "Nothing to bombard."; return false; }
        if (sector.owner == faction) { reason = "We hold it."; return false; }
        if (!GroundWar.HoldsOrbit(planet, faction)) { reason = "Hold orbit first."; return false; }
        if (!GroundWar.FleetsInOrbit(planet, faction).Any(f => f.ships.Any(s => s != null && !s.IsTransport))) { reason = "Needs warships in orbit."; return false; }
        return true;
    }

    public static bool IsBombarding(Planet planet, Sector sector) => bombarding.ContainsKey(Key(planet, sector));

    public static bool ToggleBombard(Planet planet, Sector sector, Faction faction, out string reason)
    {
        string key = Key(planet, sector);
        if (bombarding.Remove(key))
        {
            reason = null;
            return true;
        }
        if (!CanBombard(planet, sector, faction, out reason)) return false;
        bombarding[key] = faction;
        return true;
    }

    private static string Key(Planet planet, Sector sector) => planet.planetName + "|" + sector.index;

    private static void BombardTick()
    {
        foreach (KeyValuePair<string, Faction> entry in bombarding.ToList())
        {
            string[] parts = entry.Key.Split('|');
            Planet planet = Planet.All.Find(p => p != null && p.planetName == parts[0]);
            Sector sector = planet != null ? GroundWar.Region(planet, int.Parse(parts[1])) : null;
            if (sector == null || !CanBombard(planet, sector, entry.Value, out _))
            {
                bombarding.Remove(entry.Key);
                continue;
            }
            Bombard(planet, sector);
        }
    }

    public static void Bombard(Planet planet, Sector sector)
    {
        sector.bombardment = Mathf.Clamp01(sector.bombardment + BombardStep);
        foreach (ArmyEntry army in sector.troops) army.strength = Mathf.Max(ArmyEntry.DestroyedBelow, army.strength - BombardTroopLoss);
        sector.humans = Mathf.Max(0f, sector.humans - BombardPopulationLoss);
        sector.avanti = Mathf.Max(0f, sector.avanti - BombardPopulationLoss);
        sector.captives = Mathf.Max(0f, sector.captives - BombardPopulationLoss);
        List<int> standing = sector.Structures.Where(i => !sector.IsRuined(i)).ToList();
        if (standing.Count > 0 && UnityEngine.Random.value < BombardRuinChance)
            sector.SetRuined(standing[UnityEngine.Random.Range(0, standing.Count)], true);
    }

    public static void AIBombard(Planet planet, Faction faction)
    {
        foreach (Sector sector in planet.Sectors)
        {
            if (sector.owner == faction || sector.bombardment > 0.5f || IsBombarding(planet, sector)) continue;
            if (!sector.capital && !sector.slots.Any(b => b.Complete && b.kind == GroundBuildingKind.DefenseBattery)) continue;
            if (!CanBombard(planet, sector, faction, out _)) continue;
            FactionBrain.TeacherBombard(planet, faction, sector);
            bombarding[Key(planet, sector)] = faction;
        }
    }

    public const float RevoltPerRescue = 0.4f;
    public const int RecruitsPerCaptive = 4;

    public static void Liberate(Planet planet, Sector freedFrom, Faction liberator, float freed)
    {
        if (planet == null || liberator == null) return;
        RegimentType recruit = GroundRoster.Trainable(liberator).Where(t => t.role == GroundRole.Infantry && !t.commander).OrderBy(t => t.cost).FirstOrDefault();
        Sector held = planet.Sectors.Where(s => s.owner == liberator).OrderByDescending(s => s.troops.Count).FirstOrDefault();
        int recruits = Mathf.Clamp(Mathf.RoundToInt(freed * RecruitsPerCaptive), 0, 3);
        if (recruit != null && held != null)
        {
            for (int i = 0; i < recruits; i++)
            {
                ArmyEntry army = ArmyEntry.New(recruit, 0.6f);
                army.armyName = $"Freedmen {army.armyName}";
                held.troops.Add(army);
            }
            if (recruits > 0 && Strength.IsPlayer(liberator)) Toast.Show($"{recruits} regiment{(recruits == 1 ? "" : "s")} of freed slaves took up arms on {planet.planetName}.");
        }

        foreach (Sector sector in planet.Sectors)
        {
            if (sector == freedFrom || sector.owner == null || IsHuman(sector.owner) || sector.captives <= 0.05f) continue;
            sector.revolt += RevoltPerRescue;
            if (sector.revolt >= 1f) SlaveRevolt(planet, sector, liberator);
            else if (Strength.IsPlayer(liberator)) Toast.Show($"Word of the breakout spreads through the camps in the {sector.name} ({sector.revolt * 100f:0}% to revolt).");
        }
    }

    private static void SlaveRevolt(Planet planet, Sector sector, Faction liberator)
    {
        sector.revolt = 0f;
        RegimentType rebels = GroundRoster.Civilians ?? GroundRoster.Partisans;
        float rising = 0.5f + 0.5f * sector.captives;
        float insurgents = rebels != null ? rebels.power * rising * (2 + Mathf.RoundToInt(sector.captives * 4f)) : 0f;
        float holders = sector.Power * UnityEngine.Random.Range(0.7f, 1.3f);
        Faction owner = sector.owner;
        if (holders >= insurgents)
        {
            float killed = Mathf.Min(sector.captives, 0.3f);
            sector.captives -= killed;
            foreach (ArmyEntry army in sector.troops) army.strength = Mathf.Max(ArmyEntry.DestroyedBelow, army.strength - 0.2f);
            if (Strength.IsPlayer(liberator)) Toast.Show($"The slaves of the {sector.name} on {planet.planetName} rose and were cut down.");
            return;
        }

        sector.troops.Clear();
        sector.deporting = false;
        bool liberatorHere = GroundWar.HoldsAnySector(planet, liberator) || GroundWar.HoldsOrbit(planet, liberator);
        sector.owner = liberatorHere && !sector.capital ? liberator : null;
        int cells = 1 + Mathf.FloorToInt(sector.captives * 2f);
        for (int i = 0; i < cells && rebels != null; i++) sector.troops.Add(ArmyEntry.New(rebels, rising));
        sector.humans = Mathf.Clamp01(sector.humans + sector.captives);
        sector.captives = 0f;
        OnSectorTaken(planet, sector, owner, sector.owner);
        if (Strength.IsPlayer(liberator)) Toast.Show($"Slave revolt! The {sector.name} on {planet.planetName} has thrown off its Avanti masters.");
        else if (Strength.IsPlayer(owner)) Toast.Show($"The slaves of the {sector.name} on {planet.planetName} have revolted.");
    }

    public static void Rescued(Faction faction, float amount)
    {
        if (faction == null || amount <= 0f) return;
        Planet home = Planet.All
            .Where(p => p != null && p.owner == faction && p.Sectors.Count > 0)
            .OrderBy(p => AverageHumans(p))
            .FirstOrDefault();
        if (home != null)
        {
            foreach (Sector sector in home.Sectors.OrderBy(s => s.humans))
            {
                float room = 1f - sector.humans;
                float moved = Mathf.Min(room, amount);
                sector.humans += moved;
                amount -= moved;
                if (amount <= 0f) break;
            }
        }
        GalacticState.Instance?.AddCurrency(faction, Mathf.RoundToInt(200f * (1f + amount)));
    }
}
