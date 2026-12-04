using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

// Pits AI difficulty levels against each other in real battles to check that harder really is harder.
// Every matchup is played four times - each level gets each faction once, on each side once - with the
// same asteroid layout for both halves of a side-swap, so faction and map differences cancel out.
// Driven by DifficultySimRunner (Osiris > Run Difficulty Sim); writes a report and quits.
public class DifficultySim : MonoBehaviour
{
    public Faction factionA;
    public Faction factionB;
    public float simSpeed = 6f;
    public float battleTimeLimit = 420f;
    public string reportPath;
    [Tooltip("Grand Admiral self-play: only Grand Admiral vs Admiral, exploring, with records and win rates sent to the server.")]
    public bool selfPlay;
    public int selfPlayRounds = 10;
    [Tooltip("Only Grand Admiral vs Admiral (selfPlayRounds x 4 battles), offline: no model check, nothing reported.")]
    public bool grandAdmiralOnly;
    [Tooltip("Test commander (-probe <mode>, GAProbe): self-play's battles with some of the model's calls made at random or fixed. Plays the server's model, uploads nothing.")]
    public string probe;
    private bool Probing => !string.IsNullOrEmpty(probe);
    [Tooltip("Experiment (-matchup Admiral:Cadet): only that pairing, farm-style (equal cost, fresh maps), one GASTAT line per battle, nothing uploaded. Answers \"does better play win at equal cost?\".")]
    public string matchup;
    private (DifficultyLevel stronger, DifficultyLevel weaker)? fixedMatchup;
    private bool FarmBattles => selfPlay || Probing || fixedMatchup.HasValue; // Equal-cost fleets, fresh maps, campaign-style share.

    private static readonly (DifficultyLevel stronger, DifficultyLevel weaker)[] Matchups =
    {
        (DifficultyLevel.GrandAdmiral, DifficultyLevel.Admiral),
        (DifficultyLevel.Admiral, DifficultyLevel.Cadet),
        (DifficultyLevel.Admiral, DifficultyLevel.Captain),
        (DifficultyLevel.Captain, DifficultyLevel.Cadet)
    };

    private readonly StringBuilder report = new StringBuilder();
    private readonly List<AIBattleCommander> commanders = new List<AIBattleCommander>();

    private IEnumerator Start()
    {
        yield return null;
        if (!string.IsNullOrEmpty(matchup))
        {
            string[] pair = matchup.Split(':');
            if (pair.Length != 2 || !System.Enum.TryParse(pair[0], out DifficultyLevel a) || !System.Enum.TryParse(pair[1], out DifficultyLevel b)
                || a == DifficultyLevel.GrandAdmiral || b == DifficultyLevel.GrandAdmiral)
            {
                Debug.LogError($"DIFFSIM bad -matchup '{matchup}' (want e.g. Admiral:Cadet, no GrandAdmiral)");
                Application.Quit(2);
                yield break;
            }
            fixedMatchup = (a, b);
        }
        if (FarmBattles && !fixedMatchup.HasValue) yield return GrandAdmiralService.SelfPlayModel(); // The trial being tested, else the newest release.
        if (Probing)
        {
            Osiris.GrandAdmiral.GAProbe.Active = Osiris.GrandAdmiral.GAProbe.Parse(probe);
            if (Osiris.GrandAdmiral.GAProbe.Active == null) { Debug.LogError($"DIFFSIM unknown probe '{probe}'"); Application.Quit(2); yield break; }
            Debug.Log($"DIFFSIM probe {probe} with model v{(GrandAdmiral.Model != null ? GrandAdmiral.Model.Version : 0)}");
        }
        GameSpeed.SetSpeed(simSpeed);
        report.AppendLine($"DIFFICULTY SIM  {factionA?.name} vs {factionB?.name}  speed x{simSpeed}  limit {battleTimeLimit}s");

        Vector3 attackerStart = GameManager.Instance.attackerShipSpawnPoint.position;
        Vector3 defenderStart = GameManager.Instance.defenderShipSpawnPoint.position;
        int battle = 0;
        // Self-play needs fresh maps every run, or the AI learns a handful of asteroid layouts by heart.
        // The difficulty comparison keeps its fixed seeds so runs stay comparable.
        int seedBase = FarmBattles ? Random.Range(0, 1000000) : 1000;
        int gaGames = 0, gaWins = 0, gaDraws = 0;
        var matchups = new List<(DifficultyLevel stronger, DifficultyLevel weaker)>();
        if (fixedMatchup.HasValue)
        {
            for (int i = 0; i < selfPlayRounds; i++) matchups.Add(fixedMatchup.Value);
        }
        else if (FarmBattles || grandAdmiralOnly)
        {
            for (int i = 0; i < selfPlayRounds; i++) matchups.Add((DifficultyLevel.GrandAdmiral, DifficultyLevel.Admiral));
        }
        else
        {
            matchups.AddRange(Matchups);
        }

        foreach ((DifficultyLevel stronger, DifficultyLevel weaker) in matchups)
        {
            int strongerWins = 0, weakerWins = 0, draws = 0;
            int roundGames = 0, roundWins = 0, roundDraws = 0;
            float marginTotal = 0f;

            for (int variant = 0; variant < 4; variant++)
            {
                bool strongerAttacks = variant % 2 == 0;
                bool strongerGetsA = variant < 2;
                int terrainSeed = seedBase + battle / 2 * 7;
                battle++;
                float wallStarted = Time.realtimeSinceStartup;
                Heartbeat = wallStarted;

                Clear();
                if (DamageLedger.Enabled) DamageLedger.NewBattle();
                // Free the last battle's leftovers: without this a run grew past its 2Gi pod limit by
                // battle 20 and was killed before it could report anything.
                yield return Resources.UnloadUnusedAssets();
                System.GC.Collect();
                if (BattleTerrain.Instance != null) BattleTerrain.Instance.Regenerate(attackerStart, defenderStart, terrainSeed, true);
                yield return null;

                Faction strongFaction = strongerGetsA ? factionA : factionB;
                Faction weakFaction = strongerGetsA ? factionB : factionA;
                if (stronger == DifficultyLevel.GrandAdmiral || weaker == DifficultyLevel.GrandAdmiral)
                {
                    // Grand Admiral only ever plays Avanti: its records don't carry the faction, so a battle
                    // fought as Human would poison training. Sides still alternate attacker and defender.
                    Faction avanti = factionA != null && factionA.CanBeGrandAdmiral ? factionA : factionB != null && factionB.CanBeGrandAdmiral ? factionB : null;
                    if (avanti == null)
                    {
                        Debug.LogWarning("DIFFSIM skipping Grand Admiral: neither faction is Avanti");
                        continue;
                    }
                    Faction other = avanti == factionA ? factionB : factionA;
                    bool gaIsStronger = stronger == DifficultyLevel.GrandAdmiral;
                    strongFaction = gaIsStronger ? avanti : other;
                    weakFaction = gaIsStronger ? other : avanti;
                }
                if (variant % 2 == 0) // Side-swapped pairs share one budget, and one kind of battle.
                {
                    battleBudget = Random.Range(MinBudget, MaxBudget + 1);
                    campaignStyle = FarmBattles && !HasFlag("-openOnly") && Random.value < CampaignStyleShare;
                }
                List<ShipEntry> strongFleet = FleetFor(strongFaction), weakFleet = FleetFor(weakFaction);
                RetreatManager.Simulated = campaignStyle;
                RetreatManager.Instance?.ResetForBattle();
                AIBattleCommander strong = Deploy(stronger, strongFaction, strongerAttacks, strongFleet, weakFleet, ablate);
                AIBattleCommander weak = Deploy(weaker, weakFaction, !strongerAttacks, weakFleet, strongFleet, "");

                yield return new WaitForSeconds(3f); // Let ships finish setting up their health first.
                float started = Time.time;
                float strongStart = Power(strongerAttacks, strong);
                float weakStart = Power(!strongerAttacks, weak);
                while (Time.time - started < battleTimeLimit)
                {
                    if (!SideAlive(strongerAttacks, strong) || !SideAlive(!strongerAttacks, weak)) break;
                    if (RetreatManager.Instance != null && RetreatManager.Instance.Retreated.HasValue) break;
                    Heartbeat = Time.realtimeSinceStartup;
                    yield return new WaitForSeconds(1f);
                }

                // A fleet that jumped out has left the field (its escaped ships still count in its own
                // Grand Admiral record): the battle is the other side's, as in the campaign.
                bool? retreated = Retreated(strongerAttacks, strong, weak);
                float strongLeft = Power(strongerAttacks, strong) / Mathf.Max(1f, strongStart);
                float weakLeft = Power(!strongerAttacks, weak) / Mathf.Max(1f, weakStart);
                // Which side won, by side (not by level name: in an Admiral-vs-Admiral control both sides share one).
                int won;
                if (retreated.HasValue && retreated.Value != strongerAttacks) won = 1;
                else if (retreated.HasValue) won = -1;
                else if (strongLeft > weakLeft + 0.05f) won = 1;
                else if (weakLeft > strongLeft + 0.05f) won = -1;
                else won = 0;
                if (won > 0) strongerWins++; else if (won < 0) weakerWins++; else draws++;
                string outcome = won > 0 ? stronger.ToString() : won < 0 ? weaker.ToString() : "draw";
                marginTotal += strongLeft - weakLeft;

                bool strongWon = won > 0, weakWon = won < 0;
                strong.NotifyBattleEnded(strongWon, strong.Retreating, weak.Retreating);
                weak.NotifyBattleEnded(weakWon, weak.Retreating, strong.Retreating);
                if (fixedMatchup.HasValue)
                {
                    Debug.Log("GASTAT " + JsonUtility.ToJson(new BattleStat
                    {
                        result = strongWon ? "win" : weakWon ? "loss" : "draw",
                        side = strongerAttacks ? "attacker" : "defender",
                        game_seconds = Time.time - started,
                        wall_seconds = Time.realtimeSinceStartup - wallStarted,
                        ga_left = strongLeft,
                        admiral_left = weakLeft,
                        terrain = terrainSeed,
                        budget = battleBudget,
                        probe = $"{stronger}{(ablate.Length > 0 ? "[" + ablate + "]" : "")}-vs-{weaker}",
                        campaign_style = campaignStyle,
                        retreated = retreated.HasValue ? (retreated.Value == strongerAttacks ? "grand_admiral" : "admiral") : "",
                    }));
                }
                else if (stronger == DifficultyLevel.GrandAdmiral && weaker == DifficultyLevel.Admiral && strong.GrandAdmiralActive)
                {
                    // Campaign-style battles train the model but stay out of the arena: a trial is judged
                    // against the release's record, which was played without reserves or retreats.
                    if (!campaignStyle)
                    {
                        gaGames++; roundGames++;
                        if (strongWon) { gaWins++; roundWins++; }
                        else if (!weakWon) { gaDraws++; roundDraws++; }
                    }
                    // One machine-readable line per battle for the self-play dashboard (Loki parses it as JSON).
                    Debug.Log("GASTAT " + JsonUtility.ToJson(new BattleStat
                    {
                        model = GrandAdmiral.Model != null ? GrandAdmiral.Model.Version : 0,
                        result = strongWon ? "win" : weakWon ? "loss" : "draw",
                        side = strongerAttacks ? "attacker" : "defender",
                        game_seconds = Time.time - started,
                        wall_seconds = Time.realtimeSinceStartup - wallStarted,
                        ga_left = strongLeft,
                        admiral_left = weakLeft,
                        decisions = strong.GrandAdmiralRecord != null ? strong.GrandAdmiralRecord.Decisions.Count : 0,
                        terrain = terrainSeed,
                        budget = FarmBattles ? battleBudget : 0,
                        probe = probe ?? "",
                        self_play = selfPlay,
                        campaign_style = campaignStyle,
                        reserves = strong.GrandAdmiralRecord != null && strong.GrandAdmiralRecord.Decisions.Exists(d => d.Commit != null),
                        retreated = retreated.HasValue ? (retreated.Value == strongerAttacks ? "grand_admiral" : "admiral") : "",
                    }));
                }

                report.AppendLine($"  {stronger,-8}({strongFaction?.name}, {(strongerAttacks ? "attacker" : "defender")}) vs {weaker,-8}({weakFaction?.name})  "
                    + $"left {strongLeft:P0} vs {weakLeft:P0}  {Time.time - started:F0}s  terrain {terrainSeed}  winner={outcome}"
                    + $"  cost {strongFleet.Sum(e => e.type != null ? e.type.cost : 0)} vs {weakFleet.Sum(e => e.type != null ? e.type.cost : 0)}"
                    + $"  pop {strongFleet.Sum(e => e.type != null ? e.type.populationCost : 0)} vs {weakFleet.Sum(e => e.type != null ? e.type.populationCost : 0)}");
                Debug.Log($"DIFFSIM {report.ToString().Split('\n')[^2]}");
            }

            report.AppendLine($"== {stronger} vs {weaker}: {strongerWins} - {weakerWins} ({draws} draws), average margin {marginTotal / 4f:+0%;-0%}");
            report.AppendLine();
            // Self-play reports every round as it finishes (the server adds them up), so a run that dies
            // part-way still counts the battles it played.
            if (selfPlay && roundGames > 0 && GrandAdmiral.Model != null)
                yield return GrandAdmiralService.ReportArena(GrandAdmiral.Model.Version, "admiral", roundGames, roundWins, roundDraws);
        }

        Clear();
        RetreatManager.Simulated = false;
        GameSpeed.Reset();
        if (gaGames > 0 && GrandAdmiral.Model != null)
        {
            report.AppendLine($"GRAND ADMIRAL v{GrandAdmiral.Model.Version} vs Admiral: {gaWins} wins, {gaDraws} draws, {gaGames} games");
        }
        if (selfPlay) yield return GrandAdmiralService.WaitForUploads();
        report.AppendLine($"cover taken (line moved to cover): {AIBattleCommander.CoverStats}");
        if (DamageLedger.Enabled) report.AppendLine(DamageLedger.Report());
        string text = report.ToString();
        Debug.Log("DIFFSIM REPORT\n" + text);
        if (!string.IsNullOrEmpty(reportPath)) File.WriteAllText(reportPath, text);

#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(0);
#else
        Application.Quit(0);
#endif
    }

    [System.Serializable]
    private class BattleStat
    {
        public int model;
        public string result, side;
        public float game_seconds, wall_seconds, ga_left, admiral_left;
        public int decisions, terrain, budget;
        public bool self_play, campaign_style, reserves;
        public string retreated; // "grand_admiral", "admiral", or "" if nobody jumped out
        public string probe;     // the test commander (GAProbe), "" for a normal battle
    }

    // ---- command line (shared by the editor runner and the standalone self-play player) ----

    // Last time a battle made progress (real seconds). The watchdog ends a stuck process so whatever
    // runs it (a Kubernetes pod, the home script) can start a fresh one.
    public static float Heartbeat;
    private const float StallSeconds = 900f;

    public void Configure()
    {
        string speed = Argument("-simSpeed", ""), limit = Argument("-simLimit", ""), rounds = Argument("-selfPlayRounds", "");
        if (float.TryParse(speed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s)) simSpeed = s;
        if (float.TryParse(limit, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float l)) battleTimeLimit = l;
        if (int.TryParse(rounds, out int r)) selfPlayRounds = Mathf.Clamp(r, 1, 250);
        selfPlay = HasFlag("-selfPlay");
        grandAdmiralOnly = HasFlag("-grandAdmiralOnly");
        probe = Argument("-probe", "");
        matchup = Argument("-matchup", "");
        ablate = Argument("-ablate", "");
        equalPopulation = Argument("-fleetBy", "cost") == "pop";
        FleetDoctrine.ParseTune(Argument("-tune", ""));
        // -terrain clear|rocks|nebula|ion|all: fix what every battle map gets (default: rolled as usual).
        string terrain = Argument("-terrain", "");
        if (terrain.Length > 0)
        {
            BattleTerrain.SimAsteroids = terrain == "rocks" || terrain == "all" ? 2 : 0;
            BattleHazards.SimNebulae = terrain == "nebula" || terrain == "all" ? 2 : 0;
            BattleHazards.SimIonStorm = terrain == "ion" || terrain == "all" ? 1 : 0;
            Debug.Log($"DIFFSIM terrain {terrain}");
        }
        // -ledger: count what every anti-ship gun spends its time doing (DamageLedger), added to the report.
        if (HasFlag("-ledger")) { DamageLedger.Enabled = true; DamageLedger.StartedAt = Time.time; }
        string report = Argument("-simReport", "");
        if (!string.IsNullOrEmpty(report)) reportPath = report;
    }

    public static bool HasFlag(string name) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), name) >= 0;

    public static string Argument(string name, string fallback)
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name) return args[i + 1];
        }
        return fallback;
    }

    // In a standalone player (the self-play farm), -selfPlay or -grandAdmiralOnly turns the battle scene
    // into the sim. The factions come from the asset SelfPlayBuild fills in (no AssetDatabase in a player).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootFromCommandLine()
    {
        if (Application.isEditor || (!HasFlag("-selfPlay") && !HasFlag("-grandAdmiralOnly") && !HasFlag("-probe") && !HasFlag("-matchup"))) return;
        SiegeRecordingAssets assets = Resources.Load<SiegeRecordingAssets>("Dev/SiegeRecordingAssets");
        if (assets == null || assets.titans == null || assets.avanti == null || GameManager.Instance == null)
        {
            Debug.LogError("DIFFSIM can't start: this build has no faction assets or no battle scene");
            Application.Quit(2);
            return;
        }
        Application.runInBackground = true;
        Application.targetFrameRate = -1;
        // The farm's logs go to the cluster's Loki: plain lines without a stack trace each (errors keep theirs).
        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
        DifficultySim sim = new GameObject("DifficultySim").AddComponent<DifficultySim>();
        sim.factionA = assets.titans;
        sim.factionB = assets.avanti;
        sim.Configure();

        Heartbeat = Time.realtimeSinceStartup;
        System.Threading.Thread watchdog = new System.Threading.Thread(() =>
        {
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            float offset = Heartbeat;
            while (true)
            {
                System.Threading.Thread.Sleep(30000);
                float now = offset + (float)clock.Elapsed.TotalSeconds;
                if (now - Heartbeat > StallSeconds)
                {
                    System.Console.Error.WriteLine($"DIFFSIM watchdog: no progress for {StallSeconds:F0}s, exiting");
                    System.Environment.Exit(3);
                }
            }
        }) { IsBackground = true, Name = "DifficultySim watchdog" };
        watchdog.Start();
    }

    // Campaign-style self-play battles: the share of side-swapped pairs fought the way campaign battles are,
    // with the game's population cap, each side knowing what the other brings (so the AI holds reserves and
    // brings them in), and retreat allowed. Without them self-play never decides when to commit reserves or
    // whether to retreat: 21 and 7 of 4,040 battles had those decisions, too few to train either.
    private const float CampaignStyleShare = 1f / 3f;
    private bool campaignStyle;
    private readonly List<GameObject> departed = new List<GameObject>();

    private void OnEnable() { RetreatManager.ShipDeparted += OnShipDeparted; }
    private void OnDisable() { RetreatManager.ShipDeparted -= OnShipDeparted; }
    private void OnShipDeparted(UnitHealthManager unit) { if (unit != null) departed.Add(unit.gameObject); }

    private List<ShipEntry> FleetFor(Faction faction)
    {
        List<Ship> fleet = !FarmBattles ? FleetBuilder.Standard(faction)
            : equalPopulation ? FleetBuilder.EqualPopulation(faction, GameManager.Instance.populationCap, faction != null && faction.CanBeGrandAdmiral ? FleetDoctrine.TuneAvantiPop : 1f)
            : FleetBuilder.EqualCost(faction, battleBudget);
        return fleet.ConvertAll(ship => ShipEntry.New(ship, faction));
    }

    // Which side retreated (true = attacker), if one did. Its ships vanish one by one as they jump, so the
    // loop can see that side gone before RetreatManager reports the finished jump-out.
    private static bool? Retreated(bool strongerAttacks, AIBattleCommander strong, AIBattleCommander weak)
    {
        RetreatManager retreat = RetreatManager.Instance;
        if (retreat == null) return null;
        if (retreat.Retreated.HasValue) return retreat.Retreated;
        foreach (bool attackerSide in new[] { true, false })
        {
            AIBattleCommander side = attackerSide == strongerAttacks ? strong : weak;
            if (retreat.IsRetreating(attackerSide) && !SideAlive(attackerSide, side)) return attackerSide;
        }
        return null;
    }

    // -fleetBy pop (balance runs): both fleets fill the battle's population cap instead of spending one budget.
    private bool equalPopulation;

    private int PopulationCap => FarmBattles && !campaignStyle ? 999 : GameManager.Instance.populationCap; // Equal cost, not equal population.

    // What the enemy can put on the field: its best ships up to the population cap (as a campaign battle tells the AI).
    private float FieldablePower(List<ShipEntry> fleet)
    {
        float power = 0f;
        int room = PopulationCap;
        foreach (ShipEntry ship in fleet.Where(s => s != null).OrderByDescending(s => s.combatPower))
        {
            if (ship.populationCost > room) continue;
            room -= ship.populationCost;
            power += ship.combatPower;
        }
        return power;
    }

    // -ablate "focusFire=false,holdReserves=false": the first side's profile with those settings changed, to test what
    // each of a difficulty's behaviours is worth.
    private string ablate = "";

    private static DifficultyProfile Ablated(DifficultyProfile profile, string changes)
    {
        if (string.IsNullOrEmpty(changes)) return profile;
        foreach (string change in changes.Split(','))
        {
            string[] kv = change.Split('=');
            if (kv.Length != 2) continue;
            System.Reflection.FieldInfo field = typeof(DifficultyProfile).GetField(kv[0].Trim());
            if (field == null) { Debug.LogError($"DIFFSIM unknown profile setting '{kv[0]}'"); continue; }
            object value = field.FieldType == typeof(bool) ? bool.Parse(kv[1]) : field.FieldType == typeof(int) ? (object)int.Parse(kv[1])
                : float.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture);
            field.SetValue(profile, value);
        }
        return profile;
    }

    private AIBattleCommander Deploy(DifficultyLevel level, Faction faction, bool attackerSide, List<ShipEntry> fleet, List<ShipEntry> enemyFleet, string changes)
    {
        GameObject go = new GameObject($"Sim_{level}_{(attackerSide ? "Attacker" : "Defender")}");
        AIBattleCommander commander = go.AddComponent<AIBattleCommander>();
        if (level == DifficultyLevel.GrandAdmiral && (faction == null || !faction.CanBeGrandAdmiral)) Debug.LogError($"DIFFSIM Grand Admiral deployed as {faction?.name}; it must be Avanti");
        commander.useDifficultyOverride = true;
        commander.difficultyOverride = Ablated(DifficultyProfile.For(level), changes);
        commander.SelfPlay = selfPlay && level == DifficultyLevel.GrandAdmiral;
        if (campaignStyle) commander.KnownEnemyPower = FieldablePower(enemyFleet);

        Transform spawn = attackerSide ? GameManager.Instance.attackerShipSpawnPoint : GameManager.Instance.defenderShipSpawnPoint;
        commander.Initialize(faction, attackerSide, fleet, spawn, PopulationCap);
        commanders.Add(commander);
        return commander;
    }

    // The same recipe for every faction: a balanced battle group plus a reserve for reinforcements.
    // Self-play fights at equal cost: both fleets are bought with the same budget (a fresh one every battle),
    // each a random mix of its own roster in the usual role proportions. Fixed per-role counts would hand
    // the pricier Avanti ships an edge so large that every model wins and self-play can't tell them apart.
    private int battleBudget;
    private const int MinBudget = 1500, MaxBudget = 3500;

    private static bool SideAlive(bool attackerSide, AIBattleCommander commander)
    {
        if (commander != null && commander.ReserveCount > 0) return true;
        foreach (UnitHealthManager unit in UnitHealthManager.Active)
        {
            if (unit != null && !unit.IsDead && !unit.IsDefense && unit.isAttackerSide == attackerSide) return true;
        }
        return false;
    }

    // Combat power still standing on a side: live ships weighted by health, plus the unspent reserve.
    private static float Power(bool attackerSide, AIBattleCommander commander)
    {
        float power = 0f;
        foreach (UnitHealthManager unit in UnitHealthManager.Active)
        {
            if (unit == null || unit.IsDead || unit.IsDefense || unit.isAttackerSide != attackerSide || unit.sourceShip == null) continue;
            float health = unit.maxHealth > 0f ? Mathf.Clamp01(unit.currentHealth / unit.maxHealth) : 1f;
            power += unit.sourceShip.combatPower * health;
        }
        if (commander != null) power += commander.ReservePower;
        return power;
    }

    private void Clear()
    {
        foreach (AIBattleCommander commander in commanders)
        {
            if (commander != null) Destroy(commander.gameObject);
        }
        commanders.Clear();

        foreach (UnitHealthManager unit in new List<UnitHealthManager>(UnitHealthManager.Active))
        {
            if (unit != null && !unit.IsDefense) Destroy(unit.gameObject);
        }
        foreach (WreckChunk wreck in FindObjectsByType<WreckChunk>(FindObjectsSortMode.None))
        {
            if (wreck != null) Destroy(wreck.gameObject);
        }
        // Ships that jumped out are only deactivated, so they've left UnitHealthManager.Active.
        foreach (GameObject ship in departed)
        {
            if (ship != null) Destroy(ship);
        }
        departed.Clear();
    }
}
