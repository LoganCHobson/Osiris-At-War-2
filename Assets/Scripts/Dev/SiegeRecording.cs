using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Dev recording: a large Human (Titans of Osiris) fleet assaults an Avanti Empire world defended by a capital
// shipyard AND a battle station, with asteroid fields and nebulae guaranteed on the map. Unlike the older
// showcases this is a real battle: it is set up through BattleContext exactly as the galactic map would,
// and BOTH sides are run by the game's own AI battle commander (the Titans get a recording-only, non-player
// copy of their faction). Heroes lead both fleets (Von Wolfgang on the Chimera, Kaal on the Throne of Ashes).
//
// Run with -executeMethod ShowcaseRunner.RunSiege (frames to Logs/SiegeRecording, then ffmpeg), or add
// -nebulaPreview to just take a few stills of a nebula and quit.
//
// Live mode (a standalone build from SiegeRecorderBuild, launched with -siege): the battle plays at normal
// speed on screen for a screen recorder and nothing is captured in-game. It writes the wall-clock start and
// end of the battle (live_times.txt, to trim the recording) and logs the frame rate through the fight.
[DefaultExecutionOrder(-1000)]
public class SiegeRecording : MonoBehaviour
{
    public int width = 1920;
    public int height = 1080;
    public int frameRate = 30;
    public float duration = 2400f; // Until the battle is decided, capped at 40 minutes.
    public int populationCap = 90;

    private static readonly (string key, int count)[] HumanFleet =
    {
        ("Human/Human_Battleship", 8), ("Human/Human_Carrier", 4), ("Human/Human_Cruiser", 10), ("Human/Human_Destroyer", 13),
        ("Human/Human_Corvette", 11), ("Human/Human_FighterSquadron", 6), ("Human/Human_InterceptorSquadron", 4), ("Human/Human_BomberSquadron", 5),
    };

    private static readonly (string key, int count)[] AvantiFleet =
    {
        ("Avanti/Avanti_Capital", 3), ("Avanti/Avanti_Carrier", 2), ("Avanti/Avanti_Cruiser", 5), ("Avanti/Avanti_Destroyer", 6),
        ("Avanti/Avanti_Corvette", 6), ("Avanti/Avanti_FighterSquadron", 3), ("Avanti/Avanti_InterceptorSquadron", 2), ("Avanti/Avanti_BomberSquadron", 3),
    };

    // Dev balance runs (-balance cost|pop|siege, -timeScale N): headless, sped up, no heroes. "cost" and "pop" are
    // open-field fights (no station or shipyard) between fleets of about equal cost or equal population; "siege"
    // is this recording's battle. The report gives losses per class and in credits.
    private static readonly (string key, int count)[] HumanCostFleet =
    {
        ("Human/Human_Battleship", 4), ("Human/Human_Cruiser", 5), ("Human/Human_Destroyer", 6), ("Human/Human_Corvette", 7), ("Human/Human_Carrier", 1),
    };
    // -mock: a small fight with no strike craft, to check replays frame by frame.
    private static readonly (string key, int count)[] MockHumans = { ("Human/Human_Battleship", 1), ("Human/Human_Cruiser", 2), ("Human/Human_Destroyer", 2) };
    private static readonly (string key, int count)[] MockAvanti = { ("Avanti/Avanti_Cruiser", 2), ("Avanti/Avanti_Destroyer", 2) };
    private static readonly (string key, int count)[] AvantiCostFleet =
    {
        ("Avanti/Avanti_Capital", 3), ("Avanti/Avanti_Cruiser", 3), ("Avanti/Avanti_Destroyer", 3), ("Avanti/Avanti_Corvette", 3), ("Avanti/Avanti_Carrier", 1),
    };
    private static readonly (string key, int count)[] AvantiPopFleet =
    {
        ("Avanti/Avanti_Capital", 4), ("Avanti/Avanti_Cruiser", 4), ("Avanti/Avanti_Destroyer", 3), ("Avanti/Avanti_Corvette", 4), ("Avanti/Avanti_Carrier", 1),
    };
    private string balance;

    private readonly StringBuilder report = new StringBuilder();
    private bool live;

    // In a standalone build, -siege turns the player into the recording.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void BootFromCommandLine()
    {
        if (Application.isEditor || !HasFlag("-siege")) return;
        GameObject go = new GameObject("SiegeRecording");
        DontDestroyOnLoad(go);
        go.AddComponent<SiegeRecording>();
    }
    private string outputDir;
    private bool preview;
    private Camera mainCamera;
    private Camera captureCamera;
    private CinematicCamera cinematic;
    private RenderTexture target;
    private Texture2D readback;
    private int frame;
    private bool capturing;
    private float startedAt;

    private void Awake()
    {
        preview = HasFlag("-nebulaPreview");
        if (HasFlag("-oldDents")) { HullDeformation.DentDepth = 1f; HullDeformation.ProtectMounts = false; }
        balance = Argument("-balance", "");
        if (balance != "") populationCap = balance == "siege" ? populationCap : 999;
        AIBattleCommander.ProbeEnabled = true; // This recording's Avanti send a probe out to meet the attack.
        live = HasFlag("-live") || (!Application.isEditor && !HasFlag("-frames"));
        pipeTo = Argument("-pipeTo", "");
        outputDir = Argument("-captureDir", Path.Combine(Directory.GetCurrentDirectory(), "Logs", preview ? "NebulaPreview" : "SiegeRecording"));
        if (float.TryParse(Argument("-duration", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float d)) duration = d;
        if (int.TryParse(Argument("-fps", ""), out int fps)) frameRate = fps;
        Directory.CreateDirectory(outputDir);
        foreach (string old in Directory.GetFiles(outputDir, "*.jpg")) File.Delete(old);
        foreach (string old in Directory.GetFiles(outputDir, "*.png")) File.Delete(old);

        // The map must have asteroids and nebulae for this one.
        BattleTerrain.ForceAsteroids = true;
        BattleHazards.ForceNebulae = 2;
        PresentationClock.FollowGameTime = !live; // Frame-by-frame capture: camera moves and FTL jumps at film speed.
        if (live)
        {
            Cursor.visible = false;
            Application.runInBackground = true; // Keeps playing while other windows are on top (window capture).
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
        }

        ConfigureManager();
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded; // In a build the scene loads after us.

        SetUpBattle();
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => ConfigureManager();

    private void ConfigureManager()
    {
        GameManager manager = FindFirstObjectByType<GameManager>();
        if (manager == null) return;
        manager.populationCap = populationCap;
        manager.battleEndDelay = 100000f; // Don't leave for the galactic map mid-recording.
    }

    private void SetUpBattle()
    {
#if UNITY_EDITOR
        Faction titans = UnityEditor.AssetDatabase.LoadAssetAtPath<Faction>("Assets/Data/Factions/Faction_TitansOfOsiris.asset");
        Faction avanti = UnityEditor.AssetDatabase.LoadAssetAtPath<Faction>("Assets/Data/Factions/Faction_AvantiEmpire.asset");
#else
        SiegeRecordingAssets bundle = Resources.Load<SiegeRecordingAssets>("Dev/SiegeRecordingAssets");
        Faction titans = bundle != null ? bundle.titans : null, avanti = bundle != null ? bundle.avanti : null;
#endif
        if (titans == null || avanti == null)
        {
            report.AppendLine("missing faction assets");
            return;
        }

        // A recording-only copy of the Titans that the AI commands (the real asset is untouched).
        Faction attacker = Instantiate(titans);
        attacker.name = titans.name;
        attacker.isPlayerFaction = false;

        BattleContext context = BattleContext.Instance != null ? BattleContext.Instance : new GameObject("BattleContext").AddComponent<BattleContext>();
        context.Clear();
        context.hasPendingBattle = true;
        context.attackerFaction = attacker;
        context.defenderFaction = avanti;
        context.hasDefender = true;
        context.destinationPlanetName = "Kesharra Prime";
        context.defenderHasShipyard = true;
        context.defenderShipyardTier = int.TryParse(Argument("-yardTier", ""), out int yardTier) ? yardTier : 0; // 0 = the Heavy Cruiser Yard
        context.defenderHasBattleStation = true;

        if (HasFlag("-mock"))
        {
            context.defenderHasShipyard = false;
            context.defenderHasBattleStation = false;
            Fill(context, MockHumans, attacker, "", true);
            Fill(context, MockAvanti, avanti, "", false);
        }
        else if (balance == "cost" || balance == "pop")
        {
            context.defenderHasShipyard = false;
            context.defenderHasBattleStation = false;
            Fill(context, HumanCostFleet, attacker, "", true);
            Fill(context, balance == "pop" ? AvantiPopFleet : AvantiCostFleet, avanti, "", false);
        }
        else
        {
            Fill(context, HumanFleet, attacker, balance != "" ? "" : "eric_von_wolfgang", true);
            Fill(context, AvantiFleet, avanti, balance != "" ? "" : "varethis_kaal", false);
        }
        context.attackerStartPower = Strength.Of(context.attackerRoster);
        context.defenderStartPower = Strength.Of(context.defenderRoster);
        context.attackerStartRoster = new List<ShipEntry>(context.attackerRoster);
        context.defenderStartRoster = new List<ShipEntry>(context.defenderRoster);

        report.AppendLine($"humans {context.attackerRoster.Count} ships power {context.attackerStartPower:0}  avanti {context.defenderRoster.Count} ships power {context.defenderStartPower:0} + shipyard + station  popCap {populationCap}  difficulty {Difficulty.Current}");
    }

    private void Fill(BattleContext context, (string key, int count)[] fleet, Faction faction, string heroId, bool attacker)
    {
        List<ShipEntry> roster = new List<ShipEntry>();
        HeroDefinition hero = HeroDefinition.Find(heroId);
        if (hero != null)
        {
            Ship flagship = LoadShip(hero.factionName.Contains("Titans") ? $"Human/{hero.shipClass}" : $"Avanti/{hero.shipClass}");
            if (flagship != null) roster.Add(new ShipEntry { type = flagship, shipName = hero.flagshipName, hero = hero.id });
        }
        foreach ((string key, int count) in fleet)
        {
            Ship ship = LoadShip(key);
            for (int i = 0; i < count && ship != null; i++) roster.Add(ShipEntry.New(ship, faction));
        }

        List<BattleContext.ShipToken> tokens = attacker ? context.attackerTokens : context.defenderTokens;
        (attacker ? context.attackerFleetNames : context.defenderFleetNames).Add(attacker ? "SiegeFleet" : "HomeGuard");
        foreach (ShipEntry ship in roster) tokens.Add(new BattleContext.ShipToken { ship = ship, fleet = 0 });
        if (attacker) context.attackerRoster = roster;
        else context.defenderRoster = roster;
    }

    private Ship LoadShip(string key)
    {
#if UNITY_EDITOR
        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Osiris/{key}.prefab");
        if (prefab != null && prefab.TryGetComponent(out Ship ship)) return ship;
#else
        SiegeRecordingAssets bundle = Resources.Load<SiegeRecordingAssets>("Dev/SiegeRecordingAssets");
        Ship built = bundle != null ? bundle.Find(key) : null;
        if (built != null) return built;
#endif
        report.AppendLine($"missing prefab {key}");
        return null;
    }

    private IEnumerator Start()
    {
        if (!live) StartCoroutine(CaptureLoop());
        yield return null;
        if (!live) Time.captureFramerate = frameRate;
        yield return null;
        yield return null;

        cinematic = FindFirstObjectByType<CinematicCamera>();
        mainCamera = cinematic != null && cinematic.viewCamera != null ? cinematic.viewCamera : Camera.main;
        if (!live) SetupCapture();

        report.AppendLine($"nebulae {BattleHazards.Instance?.zones.Count(z => z.kind == BattleHazards.Kind.Nebula)} ionStorms {BattleHazards.Instance?.zones.Count(z => z.kind == BattleHazards.Kind.IonStorm)} asteroidFields {BattleTerrain.Instance?.Fields.Count}");

        if (preview)
        {
            yield return NebulaStills();
            Finish();
            yield break;
        }

        if (balance != "") { yield return BalanceRun(); Finish(); yield break; }
        if (HasFlag("-gridTest")) { yield return GridTest(); Finish(); yield break; }
        if (HasFlag("-hitTest")) { Laser.DiagnoseMisses = true; yield return HitTest(); Finish(); yield break; }
        if (HasFlag("-craftStills")) { yield return CraftStills(); Finish(); yield break; }
        if (HasFlag("-openingTest")) { yield return OpeningTest(); Finish(); yield break; }
        if (HasFlag("-mock")) { yield return MockReplayTest(); Finish(); yield break; }
        if (HasFlag("-reel")) yield return DestructionReel();
        else yield return Battle();
        Finish();
    }

    // ---------------- Nebula preview ----------------

    private IEnumerator NebulaStills()
    {
        BattleHazards.Zone nebula = BattleHazards.Instance != null ? BattleHazards.Instance.zones.FirstOrDefault(z => z.kind == BattleHazards.Kind.Nebula) : null;
        if (nebula == null)
        {
            report.AppendLine("no nebula on the map");
            yield break;
        }

        Vector3 centre = new Vector3(nebula.centre.x, 0f, nebula.centre.y);
        float r = nebula.radius;
        (string name, Vector3 offset)[] shots =
        {
            ("1_gameplay_view", new Vector3(0f, r * 2.4f, -r * 1.9f)),          // Roughly the normal RTS camera angle.
            ("2_low_angle", new Vector3(r * 1.6f, r * 0.35f, -r * 1.4f)),        // Cinematic, near the plane.
            ("3_from_above", new Vector3(0.01f, r * 3.2f, 0f)),                  // Straight down.
            ("4_wide_battlefield", new Vector3(-r * 2.5f, r * 3.5f, -r * 4f)),   // Nebula in context.
        };

        foreach ((string name, Vector3 offset) in shots)
        {
            captureCamera.transform.position = centre + offset;
            captureCamera.transform.LookAt(centre);
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            SaveStill(name);
        }
        report.AppendLine($"nebula at {centre} radius {r:0}");
    }

    private void SaveStill(string name)
    {
        captureCamera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        readback.Apply(false);
        RenderTexture.active = previous;
        File.WriteAllBytes(Path.Combine(outputDir, name + ".png"), readback.EncodeToPNG());
    }

    // ---------------- The battle ----------------

    // Direction: action first. Every 14-18s the camera cuts to a ship that is firing right now - capitals
    // trading broadsides, escorts launching missiles, squadrons on attack runs, heroes in the thick of it -
    // never the same ship twice in a row. A short wide establishing shot opens, then roughly one 10s wide
    // every four minutes; the station gets one brief look. Runs until the battle is decided.
    private const float WideEvery = 600f; // Only the odd establishing shot: the film is about the fighting.
    private const float WideLength = 7f;
    private const float StationAt = 75f;
    private const float StationLength = 5f;
    private const float FiringWindow = 2.5f;

    private bool onOverview;
    private readonly List<UnitHealthManager> recent = new List<UnitHealthManager>();

    private IEnumerator Battle()
    {
        cinematic.Enter();
        cinematic.shotDuration = new Vector2(100000f, 100000f); // Angles change only on our cuts.
        cinematic.orbitSpeed *= 0.65f; // A slower, steadier orbit for film.

        capturing = true;
        startedAt = Time.time;
        wallStart = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        if (HasFlag("-profile")) StartCoroutine(ProfileFight());
        if (HasFlag("-replayTest")) StartCoroutine(ReplayTest());
        if (HasFlag("-lineCensus")) StartCoroutine(LineCensus());
        float overAt = -1f;
        float cutEndsAt = 0f;
        float nextWideAt = WideEvery;
        bool stationShown = false;
        bool first = true;
        bool filmingRetreat = false;
        float subjectDiedAt = -1f;

        float nextReportAt = 30f;
        while (Time.time - startedAt < duration)
        {
            if (replaying) { yield return null; continue; } // -replayTest: the replay has the camera now.
            float t = Time.time - startedAt;
            if (t >= nextReportAt) // Keep the report on disk as we go, so a stopped run still has one.
            {
                nextReportAt += 30f;
                File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
                File.WriteAllText(Path.Combine(outputDir, "craft_shots.txt"), craftLog.ToString());
            }
            if (GameManager.CombatOver)
            {
                if (overAt < 0f)
                {
                    overAt = Time.time;
                    report.AppendLine($"t={t:F0}s battle over - humans in play {GameManager.CountInPlay(true)}, avanti {GameManager.CountInPlay(false)}");
                    onOverview = true;
                    cinematic.ShowOverview(); // Close on the aftermath.
                }
                if (Time.time - overAt > 8f) break;
                yield return null;
                continue;
            }

            // A fleet is pulling out: stay on its flagship from the order through the FTL jump - no more cuts.
            if (!filmingRetreat && RetreatManager.Instance != null)
            {
                bool? leaving = RetreatManager.Instance.IsRetreating(true) ? true : RetreatManager.Instance.IsRetreating(false) ? false : (bool?)null;
                if (leaving.HasValue)
                {
                    filmingRetreat = true;
                    UnitHealthManager flagship = Retreater(leaving.Value);
                    if (flagship != null)
                    {
                        onOverview = false;
                        cinematic.Spectate(flagship);
                        report.AppendLine($"t={t:F0}s retreat ({(leaving.Value ? "humans" : "avanti")}) - " + Describe(flagship));
                    }
                }
            }
            if (filmingRetreat)
            {
                yield return null;
                continue;
            }

            // The subject was destroyed: stay for the explosion and the wreck (the camera orbits it) before moving on.
            bool subjectDead = !onOverview && cinematic.Target != null && cinematic.Target.IsDead;
            if (subjectDead && subjectDiedAt < 0f)
            {
                subjectDiedAt = Time.time;
                report.AppendLine($"t={t:F0}s   destroyed: {Describe(cinematic.Target)}");
            }
            bool lingering = subjectDiedAt >= 0f && Time.time - subjectDiedAt < DeathLinger;

            // Someone big is about to go: cut to them so the kill is on film.
            UnitHealthManager dying = null;
            if (!lingering && !onOverview && Time.time - lastCutAt > 5f) dying = Dying();

            bool due = Time.time >= cutEndsAt;
            bool subjectLost = !onOverview && !lingering && (cinematic.Target == null || cinematic.Target.IsDead);
            if (lingering && !due) { yield return null; continue; }
            if (dying != null && !due && !subjectLost)
            {
                onOverview = false;
                cinematic.Spectate(dying);
                Remember(dying);
                subjectDiedAt = -1f;
                lastCutAt = Time.time;
                cutEndsAt = Time.time + 12f;
                report.AppendLine($"t={t:F0}s dying {Describe(dying)}");
                yield return null;
                continue;
            }
            if (due || subjectLost)
            {
                subjectDiedAt = -1f;
                lastCutAt = Time.time;
                string what;
                if (first)
                {
                    first = false;
                    onOverview = true;
                    cinematic.ShowOverview();
                    cutEndsAt = Time.time + WideLength;
                    what = "wide (opening)";
                }
                else if (due && t >= nextWideAt)
                {
                    nextWideAt += WideEvery;
                    onOverview = true;
                    cinematic.ShowOverview();
                    cutEndsAt = Time.time + WideLength;
                    what = "wide";
                }
                else if (due && !stationShown && t >= StationAt && ShowStation())
                {
                    stationShown = true;
                    cutEndsAt = Time.time + StationLength;
                    what = "station " + Describe(cinematic.Target);
                }
                else
                {
                    UnitHealthManager pick = PickAction();
                    if (pick == null)
                    {
                        onOverview = true;
                        cinematic.ShowOverview();
                        what = "wide (nothing firing)";
                    }
                    else
                    {
                        onOverview = false;
                        cinematic.Spectate(pick);
                        Remember(pick);
                        what = Describe(pick);
                    }
                    cutEndsAt = due ? Time.time + UnityEngine.Random.Range(14f, 18f) : Mathf.Max(cutEndsAt, Time.time + 8f);
                }
                report.AppendLine($"t={t:F0}s {what}  (frame {frame})");
            }
            yield return null;
        }

        report.AppendLine($"end t={Time.time - startedAt:F0}s humans in play={GameManager.CountInPlay(true)} avanti in play={GameManager.CountInPlay(false)} frames={frame}");
        double wallEnd = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        File.WriteAllText(Path.Combine(outputDir, "live_times.txt"), string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F3} {1:F3}", wallStart, wallEnd));
        cinematic.Exit();
        capturing = false;
    }

    private const float DeathLinger = 6f;
    private float lastCutAt;
    private readonly HashSet<UnitHealthManager> deathsFilmed = new HashSet<UnitHealthManager>();

    private static float Hull(UnitHealthManager u) => u.maxHealth > 0f ? u.currentHealth / u.maxHealth : 1f;

    // A warship nearly gone and still in the fight: worth cutting to for the kill.
    private UnitHealthManager Dying()
    {
        if (cinematic.Target != null && !cinematic.Target.IsDead && Hull(cinematic.Target) < 0.25f) return null; // Already on one.
        UnitHealthManager pick = UnitHealthManager.Active
            .Where(u => u != null && !u.IsDead && !u.IsFreeUnit && u.GetComponent<Squadron>() == null && !deathsFilmed.Contains(u)
                && Hull(u) < 0.18f && Time.time - u.LastFiredAt < 6f)
            .OrderByDescending(u => u.maxHealth).FirstOrDefault();
        if (pick != null) deathsFilmed.Add(pick);
        return pick;
    }

    // The biggest ship of the retreating side, preferably its hero.
    private static UnitHealthManager Retreater(bool attackerSide)
    {
        List<UnitHealthManager> side = UnitHealthManager.Active
            .Where(u => u != null && !u.IsDead && u.isAttackerSide == attackerSide && !u.IsDefense && u.GetComponent<Squadron>() == null).ToList();
        return side.FirstOrDefault(u => u.entry != null && u.entry.IsHero) ?? side.OrderByDescending(u => u.maxHealth).FirstOrDefault();
    }

    // ---------------- Strike craft stills (-craftStills -frames) ----------------
    // Runs the battle and, as each moment comes up, saves a few PNGs of it: a Human two-ship pair in a fight
    // (cinematic chase camera), a bomber escort, a Human V bombing run and an Avanti line-astern run (framed
    // directly so the formation's shape reads).
    private IEnumerator CraftStills()
    {
        cinematic.Enter();
        cinematic.shotDuration = new Vector2(100000f, 100000f);
        startedAt = Time.time;
        var taken = new Dictionary<string, int>();
        string[] wanted = { "pair", "escort", "human_v", "avanti_line", "chase" };
        int Taken(string key) => taken.TryGetValue(key, out int n) ? n : 0;
        float lastAt = -100f;
        UnitHealthManager watching = null;
        float watchingSince = 0f;
        while (Time.time - startedAt < 900f && wanted.Any(w => Taken(w) < 3))
        {
            yield return null;
            if (GameManager.CombatOver) break;
            if (Time.time < lastAt + 1.2f) continue;
            List<Squadron> all = Squadron.Active.Where(s => s != null && s.Health != null && !s.Health.IsDead && s.LeadCraft() != null).ToList();

            // Bombing runs, framed directly.
            Squadron run = all.FirstOrDefault(s => s.FlyingBombingRuns && s.BomberPhase == Squadron.RunPhase.Run
                && s.fighters.Count(f => f != null && f.Alive) >= 3 && Taken(s.Avanti ? "avanti_line" : "human_v") < 3 && FormationTight(s));
            if (run != null)
            {
                string key = run.Avanti ? "avanti_line" : "human_v";
                int n = Taken(key);
                yield return new WaitForEndOfFrame();
                FrameFormation(run, !run.Avanti);
                SaveStill($"{key}_{n}");
                taken[key] = n + 1;
                lastAt = Time.time;
                report.AppendLine($"t={Time.time - startedAt:F0}s still {key}_{n}: {Describe(run.Health)}");
                continue;
            }

            // Escorts with their bombers, from above and behind the bombers.
            Squadron escort = all.FirstOrDefault(s => s.Escorting != null && s.EnemySquadron == null && s.Escorting.LeadCraft() != null && EscortGathered(s));
            if (escort != null && Taken("escort") < 3)
            {
                int n = Taken("escort");
                yield return new WaitForEndOfFrame();
                FrameEscort(escort);
                SaveStill($"escort_{n}");
                taken["escort"] = n + 1;
                lastAt = Time.time;
                report.AppendLine($"t={Time.time - startedAt:F0}s still escort_{n}: {Describe(escort.Health)} with {Describe(escort.Escorting.Health)}");
                continue;
            }

            // A Human pair in a fight (or any fighter in combat), through the cinematic camera's own chase shot.
            Fighter pilot = cinematic.FeaturedPilot;
            if (watching != null && !watching.IsDead && pilot != null && Time.time - watchingSince > 3f && pilot.InCombat && InView(pilot.transform.position))
            {
                bool paired = pilot.IsElementLead && Vector3.Distance(pilot.transform.position, pilot.Wingman.transform.position) < 30f;
                string key = paired ? "pair" : "chase";
                int n = Taken(key);
                if (n < 3)
                {
                    yield return new WaitForEndOfFrame();
                    captureCamera.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
                    captureCamera.fieldOfView = mainCamera.fieldOfView;
                    SaveStill($"{key}_{n}");
                    taken[key] = n + 1;
                    lastAt = Time.time + 1.5f;
                    report.AppendLine($"t={Time.time - startedAt:F0}s still {key}_{n}: {Describe(watching)}");
                }
            }
            if (watching == null || watching.IsDead || Time.time - watchingSince > 14f)
            {
                Squadron fight = all.Where(s => s.FliesPairs && s.Engaging && s.EnemySquadron != null && s.fighters.Any(f => f != null && f.IsElementLead))
                    .OrderBy(_ => UnityEngine.Random.value).FirstOrDefault()
                    ?? all.Where(s => s.Engaging && !s.FlyingBombingRuns).OrderBy(_ => UnityEngine.Random.value).FirstOrDefault();
                if (fight != null && fight.Health != watching)
                {
                    watching = fight.Health;
                    watchingSince = Time.time;
                    cinematic.Spectate(watching);
                }
            }
        }
        report.AppendLine("stills: " + string.Join(", ", taken.Select(kv => $"{kv.Key}={kv.Value}")));
        cinematic.Exit();
    }

    // Dev check (-openingTest -frames [-pipeTo]): the first minute on Human and Avanti fighter squadrons
    // before contact, logging every two seconds how many idle craft are turning hard (a loop) and how far
    // they are from their slots.
    private IEnumerator OpeningTest()
    {
        cinematic.Enter();
        cinematic.shotDuration = new Vector2(100000f, 100000f);
        capturing = true;
        startedAt = Time.time;
        var lastForward = new Dictionary<Fighter, Vector3>();
        // Loops: each idle craft's signed turning, summed over 8s windows; 300 degrees one way is a loop.
        var lastYaw = new Dictionary<Fighter, float>();
        var turned = new Dictionary<Fighter, float>();
        float nextLogAt = 0f, nextCutAt = 0f, windowEndsAt = 8f;
        int loopsTotal = 0;
        bool human = true;
        while (Time.time - startedAt < 64f)
        {
            yield return null;
            float t = Time.time - startedAt;
            foreach (Squadron s in Squadron.Active)
            {
                if (s == null || s.Engaging || s.Escorting != null) continue;
                foreach (Fighter f in s.fighters)
                {
                    if (f == null || !f.Alive) continue;
                    float yaw = f.transform.eulerAngles.y;
                    if (lastYaw.TryGetValue(f, out float before))
                        turned[f] = (turned.TryGetValue(f, out float sum) ? sum : 0f) + Mathf.DeltaAngle(before, yaw);
                    lastYaw[f] = yaw;
                }
            }
            if (t >= windowEndsAt)
            {
                int loops = turned.Values.Count(v => Mathf.Abs(v) >= 300f);
                loopsTotal += loops;
                report.AppendLine($"t={windowEndsAt - 8f:F0}-{windowEndsAt:F0}s idle craft that looped (300+ deg one way): {loops} of {turned.Count}");
                turned.Clear();
                windowEndsAt += 8f;
            }
            if (t >= nextCutAt)
            {
                nextCutAt = t + 16f;
                Squadron pick = Squadron.Active.FirstOrDefault(s => s != null && s.CraftRole != Squadron.Role.Bomber && s.Avanti != human && s.LeadCraft() != null);
                human = !human;
                if (pick != null) { cinematic.Spectate(pick.Health); report.AppendLine($"t={t:F0}s camera on {Describe(pick.Health)}  (frame {frame})"); }
            }
            if (t < nextLogAt) continue;
            nextLogAt = t + 2f;
            int idle = 0, hard = 0;
            float farthest = 0f;
            foreach (Squadron s in Squadron.Active)
            {
                if (s == null || s.CraftRole == Squadron.Role.Bomber || s.Engaging || s.Escorting != null) continue;
                foreach (Fighter f in s.fighters)
                {
                    if (f == null || !f.Alive) continue;
                    idle++;
                    if (lastForward.TryGetValue(f, out Vector3 before) && Vector3.Angle(before, f.transform.forward) > 60f) hard++; // Over 30 deg/s held for 2s.
                    lastForward[f] = f.transform.forward;
                    farthest = Mathf.Max(farthest, Vector3.Distance(f.transform.position, s.transform.TransformPoint(s.FormationOffset(s.fighters.IndexOf(f)))));
                }
            }
            report.AppendLine($"t={t:F0}s idle craft {idle}, turned >60deg in 2s: {hard}, farthest from slot {farthest:F0}");
        }
        report.AppendLine($"LOOPS TOTAL {loopsTotal}");
        cinematic.Exit();
        capturing = false;
    }

    private static bool FormationTight(Squadron s)
    {
        Fighter lead = s.LeadCraft();
        Vector3 heading = lead.Velocity.sqrMagnitude > 1f ? lead.Velocity.normalized : lead.transform.forward;
        foreach (Fighter f in s.fighters)
            if (f != null && f.Alive && f != lead && Vector3.Distance(f.transform.position, s.FormationSlot(f, lead, heading)) > 6f) return false;
        return true;
    }

    private static bool EscortGathered(Squadron escort)
    {
        Vector3 at = escort.Escorting.LeadCraft().transform.position;
        return escort.fighters.Count(f => f != null && f.Alive && Vector3.Distance(f.transform.position, at) < 55f) >= 3;
    }

    private void Aim(Vector3 from, Vector3 at, float fov)
    {
        captureCamera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, Vector3.up));
        captureCamera.fieldOfView = fov;
    }

    // The Human V from above and behind; the Avanti line from beside and a little ahead.
    private void FrameFormation(Squadron s, bool fromAbove)
    {
        Fighter lead = s.LeadCraft();
        Vector3 heading = lead.Velocity.sqrMagnitude > 1f ? lead.Velocity.normalized : lead.transform.forward;
        Vector3 flat = new Vector3(heading.x, 0f, heading.z).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, flat).normalized;
        Vector3 centre = Vector3.zero;
        int count = 0;
        foreach (Fighter f in s.fighters) if (f != null && f.Alive) { centre += f.transform.position; count++; }
        centre /= Mathf.Max(1, count);
        Vector3 from = fromAbove
            ? centre - flat * 30f + Vector3.up * 26f + right * 8f
            : centre + right * 34f + flat * 10f + Vector3.up * 9f;
        Aim(from, centre + flat * 3f, 45f);
    }

    private void FrameEscort(Squadron escort)
    {
        Fighter bomber = escort.Escorting.LeadCraft();
        Vector3 heading = bomber.Velocity.sqrMagnitude > 1f ? bomber.Velocity.normalized : bomber.transform.forward;
        Vector3 flat = new Vector3(heading.x, 0f, heading.z).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, flat).normalized;
        Vector3 at = bomber.transform.position + Vector3.up * 5f;
        Aim(at - flat * 55f + Vector3.up * 30f + right * 12f, at + flat * 5f, 55f);
    }

    // ---------------- Destruction reel (-reel) ----------------
    // A test film of the damage and destruction effects, in a live battle: turrets wrecked one by one on a
    // warship, a hull hammered until it breaches, then a death of each class. About two and a half minutes.
    private IEnumerator DestructionReel()
    {
        cinematic.Enter();
        cinematic.shotDuration = new Vector2(100000f, 100000f);
        cinematic.orbitSpeed *= 0.65f;
        capturing = true;
        startedAt = Time.time;
        report.AppendLine("destruction reel");

        // Let the fleets close and start trading fire.
        cinematic.ShowOverview();
        yield return Wait(12f);

        // 1. Turret wrecks: a Human cruiser loses its guns one at a time.
        UnitHealthManager subject = Pick(u => u.isAttackerSide && Class(u) == ShipType.Cruiser) ?? Pick(u => Class(u) == ShipType.Cruiser);
        if (subject != null)
        {
            report.AppendLine($"t={Time.time - startedAt:F0}s turret wrecks on {Describe(subject)}");
            cinematic.SpectateOrbit(subject);
            yield return Wait(3f);
            TurretController[] guns = subject.GetComponentsInChildren<TurretController>();
            int wrecked = 0;
            foreach (TurretController gun in guns)
            {
                if (wrecked >= 6 || subject.IsDead) break;
                if (gun == null || !gun.TryGetComponent(out HardpointHealth hp) || hp.currentHealth <= 0f) continue;
                hp.DealDamage(hp.currentHealth + 1f);
                wrecked++;
                yield return Wait(2.2f);
            }
            yield return Wait(3f);
        }

        // 2. Hull scarring: sustained fire on one patch of an Avanti cruiser's hull until it breaches.
        UnitHealthManager anvil = Pick(u => !u.isAttackerSide && Class(u) == ShipType.Cruiser) ?? Pick(u => Class(u) == ShipType.Destroyer);
        if (anvil != null)
        {
            report.AppendLine($"t={Time.time - startedAt:F0}s hull scarring on {Describe(anvil)}");
            cinematic.SpectateOrbit(anvil);
            HullDamage hull = anvil.GetComponent<HullDamage>();
            for (int i = 0; i < 60 && anvil != null && !anvil.IsDead; i++)
            {
                float flank = i % 2 == 0 ? 1f : -1f; // Both sides, so the orbiting camera sees one of them.
                Vector3 aim = anvil.transform.TransformPoint(hull.LocalBounds.center + Vector3.forward * hull.LocalBounds.extents.z * 0.25f) + UnityEngine.Random.insideUnitSphere * hull.Size * 0.01f;
                Vector3 from = aim + anvil.transform.right * hull.Size * flank;
                Collider struck = null;
                foreach (Collider c in anvil.GetComponentsInChildren<Collider>()) if (c is MeshCollider && c.name.Contains("Hull")) { struck = c; break; }
                if (struck == null) struck = anvil.GetComponentInChildren<Collider>();
                HullScarring.Impact(struck, aim, (aim - from).normalized, anvil.maxHealth * 0.003f);
                yield return Wait(0.15f);
            }
            yield return Wait(4f);
            report.AppendLine($"t={Time.time - startedAt:F0}s   marks on {Describe(anvil)}: {anvil.GetComponent<HullScarring>()?.MarkCount}");
        }

        // 2b. A ship worn down by spread-out fire to 30%: its worst patches should scar and breach.
        UnitHealthManager worn = Pick(u => u.isAttackerSide && Class(u) == ShipType.Battleship) ?? Pick(u => Class(u) == ShipType.Cruiser && u != subject);
        if (worn != null)
        {
            report.AppendLine($"t={Time.time - startedAt:F0}s wearing down {Describe(worn)}");
            cinematic.SpectateOrbit(worn);
            HullDamage wornHull = worn.GetComponent<HullDamage>();
            Collider[] wornColliders = worn.GetComponentsInChildren<MeshCollider>();
            for (int i = 0; i < 80 && worn != null && !worn.IsDead && worn.currentHealth > worn.maxHealth * 0.3f; i++)
            {
                Vector3 local = wornHull.LocalBounds.center + Vector3.Scale(wornHull.LocalBounds.extents, new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-0.5f, 1f), UnityEngine.Random.Range(-0.8f, 0.8f)));
                Vector3 aim = worn.transform.TransformPoint(local);
                Vector3 dir = (aim - (aim + UnityEngine.Random.onUnitSphere * wornHull.Size)).normalized;
                float hit = worn.maxHealth * 0.009f;
                if (wornColliders.Length > 0) HullScarring.Impact(wornColliders[0], aim, dir, hit);
                worn.DealRandomDamage(hit);
                yield return Wait(0.12f);
            }
            yield return Wait(5f);
            report.AppendLine($"t={Time.time - startedAt:F0}s   marks on {Describe(worn)}: {worn.GetComponent<HullScarring>()?.MarkCount}");
        }

        // 3. Missiles: a Human destroyer's salvos leaving its launch cells; then its tubes are knocked out (cook-off).
        UnitHealthManager launcherShip = Pick(u => u.isAttackerSide && Class(u) == ShipType.Destroyer && u.GetComponent<MissileLauncher>() != null);
        if (launcherShip != null)
        {
            report.AppendLine($"t={Time.time - startedAt:F0}s missiles from {Describe(launcherShip)}");
            cinematic.SpectateOrbit(launcherShip);
            yield return Wait(12f);
            Transform tubes = launcherShip.transform.Find("MissileTubes");
            if (tubes != null && tubes.TryGetComponent(out HardpointHealth tubeHealth) && tubeHealth.currentHealth > 0f)
            {
                report.AppendLine($"t={Time.time - startedAt:F0}s   tubes destroyed");
                tubeHealth.DealDamage(tubeHealth.currentHealth + 1f);
            }
            yield return Wait(5f);
        }

        // 4. Strike craft: a bomber squadron's runs, then fighters of each side in a dogfight.
        foreach ((string label, System.Func<UnitHealthManager, bool> filter, float hold) in new (string, System.Func<UnitHealthManager, bool>, float)[]
        {
            ("bombers", u => u.TryGetComponent(out Squadron q) && q.CraftRole == Squadron.Role.Bomber && q.Engaging, 14f),
            ("human fighters", u => u.TryGetComponent(out Squadron q) && !q.Avanti && q.CraftRole != Squadron.Role.Bomber && q.Engaging, 11f),
            ("avanti fighters", u => u.TryGetComponent(out Squadron q) && q.Avanti && q.CraftRole != Squadron.Role.Bomber && q.Engaging, 11f),
        })
        {
            UnitHealthManager craft = UnitHealthManager.Active.FirstOrDefault(u => u != null && !u.IsDead && filter(u));
            if (craft == null) { report.AppendLine($"t={Time.time - startedAt:F0}s no {label} engaged"); continue; }
            report.AppendLine($"t={Time.time - startedAt:F0}s {label}: {Describe(craft)}");
            cinematic.Spectate(craft);
            yield return Wait(hold);
        }

        // 5. Deaths: one of each class, held long enough to see the whole thing.
        ShipType[] classes = { ShipType.Corvette, ShipType.Destroyer, ShipType.Cruiser, ShipType.Battleship, ShipType.Carrier };
        bool attackers = false;
        foreach (ShipType type in classes)
        {
            attackers = !attackers;
            bool side = attackers;
            UnitHealthManager victim = Pick(u => Class(u) == type && u.isAttackerSide == side && u != subject) ?? Pick(u => Class(u) == type && u != subject);
            if (victim == null) continue;
            report.AppendLine($"t={Time.time - startedAt:F0}s death {Describe(victim)}");
            cinematic.SpectateOrbit(victim);
            yield return Wait(3f);
            foreach (HardpointHealth hp in victim.GetComponentsInChildren<HardpointHealth>())
            {
                if (hp.currentHealth > 0f) hp.DealDamage(hp.currentHealth + 1f);
            }
            yield return Wait(type == ShipType.Corvette ? 9f : 13f);
        }

        report.AppendLine($"end t={Time.time - startedAt:F0}s frames={frame}");
        cinematic.Exit();
        capturing = false;
    }

    // Dev check (-gridTest): put an enemy ship below the battle plane and fire click rays at it from where the
    // player's camera would be, logging everything each ray passes through and what the click code's own
    // raycasts would pick.
    private IEnumerator GridTest()
    {
        yield return Wait(4f);
        PlayerSpaceManager psm = FindFirstObjectByType<PlayerSpaceManager>();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        LayerMask Mask(string field) => psm != null ? (LayerMask)typeof(PlayerSpaceManager).GetField(field, flags).GetValue(psm) : (LayerMask)0;
        LayerMask enemyMask = Mask("enemyUnitLayer"), friendlyMask = Mask("friendlyUnitLayer"), groundMask = Mask("groundLayer"), uiMask = Mask("uiLayer");
        report.AppendLine($"masks enemy {enemyMask.value} friendly {friendlyMask.value} ground {groundMask.value} ui {uiMask.value} playerIsAttacker {GameManager.Instance.PlayerIsAttacker}");

        foreach (bool enemySide in new[] { true, false })
        {
            UnitHealthManager ship = Pick(u => (u.isAttackerSide != GameManager.Instance.PlayerIsAttacker) == enemySide && Class(u) == ShipType.Cruiser) ?? Pick(u => (u.isAttackerSide != GameManager.Instance.PlayerIsAttacker) == enemySide);
            if (ship == null) continue;
            ShipAltitude altitude = ship.GetComponent<ShipAltitude>();
            altitude?.SnapAltitude(-45f);
            yield return Wait(2f);
            Physics.SyncTransforms();
            report.AppendLine($"{(enemySide ? "ENEMY" : "FRIENDLY")} {Describe(ship)} layer {LayerMask.LayerToName(ship.gameObject.layer)} pos {ship.transform.position:F1}");
            foreach (Collider c in ship.GetComponentsInChildren<Collider>())
                if (!c.enabled || c.isTrigger) continue; else { }
            int byLayer = 0;
            foreach (Collider c in ship.GetComponentsInChildren<Collider>())
            {
                if (!c.enabled) continue;
                byLayer++;
                if (byLayer <= 6) report.AppendLine($"   collider {c.name} {c.GetType().Name} layer {LayerMask.LayerToName(c.gameObject.layer)} trigger {c.isTrigger} centre y {c.bounds.center.y:F1}");
            }
            report.AppendLine($"   enabled colliders {byLayer}");
            foreach (Vector3 eye in new[] { new Vector3(0f, 70f, -40f), new Vector3(30f, 25f, -60f), new Vector3(0f, -70f, -40f) })
            {
                Vector3 from = ship.transform.position + eye - Vector3.up * ship.transform.position.y; // Eye positions relative to the plane.
                Ray ray = new Ray(from, (ship.transform.position - from).normalized);
                string all = string.Join(", ", Physics.RaycastAll(ray, 500f).OrderBy(h => h.distance).Take(6).Select(h => $"{h.collider.name}[{LayerMask.LayerToName(h.collider.gameObject.layer)}]@{h.distance:F0}"));
                bool enemyHit = Physics.Raycast(ray, out RaycastHit eh, Mathf.Infinity, enemyMask);
                bool friendlyHit = Physics.Raycast(ray, out RaycastHit fh, Mathf.Infinity, friendlyMask);
                report.AppendLine($"   eye {eye} -> all: {all}");
                report.AppendLine($"      enemyMask hit {(enemyHit ? eh.collider.name : "none")}  friendlyMask hit {(friendlyHit ? fh.collider.name : "none")}  sensorsVisible {BattleSensors.PlayerCanSee(ship)}");
            }
        }
    }

    // Dev check (-hitTest): four missiles into an Avanti corvette, with its health before and after; then the
    // real battle for a few minutes, logging where every laser actually lands.
    private IEnumerator HitTest()
    {
        cinematic.Enter();
        capturing = true;
        startedAt = Time.time;
        yield return Wait(15f);

        UnitHealthManager corvette = null;
        for (float waited = 0f; waited < 120f && corvette == null; waited += 1f)
        {
            corvette = Pick(u => !u.isAttackerSide && Class(u) == ShipType.Corvette && u.GetComponent<ShieldGenerator>() != null);
            if (corvette == null) yield return Wait(1f);
        }
        if (corvette == null) report.AppendLine("MISSILE TEST: no Avanti corvette appeared");
        if (corvette != null)
        {
            HardpointManager hpm = corvette.GetComponent<HardpointManager>();
            report.AppendLine($"MISSILE TEST on {Describe(corvette)} health {corvette.currentHealth:F0}/{corvette.maxHealth:F0} hardpoints {hpm.hardpoints.Count}: " +
                string.Join(", ", hpm.hardpoints.Select(h => $"{h.name}={h.currentHealth:F0}")));
            int struckBefore = Missile.Struck, launchedBefore = Missile.Launched;
            int marksBefore = corvette.GetComponent<HullScarring>()?.MarkCount ?? 0;
            MissileArsenal.Warhead warhead = MissileArsenal.Instance.conventional;
            report.AppendLine($"   warhead {warhead.name} damage {warhead.damage} hullMultiplier {warhead.hullMultiplier} passesShields {warhead.passesThroughShields}");
            for (int i = 0; i < 4; i++)
            {
                Vector3 from = corvette.transform.position + corvette.transform.right * 70f + Vector3.up * 10f + UnityEngine.Random.insideUnitSphere * 5f;
                Missile.Fire(warhead, from, (corvette.transform.position - from).normalized, corvette, LayerMask.NameToLayer(GameManager.Instance.PlayerIsAttacker ? "FriendlyUnit" : "EnemyUnit"), 1 << corvette.gameObject.layer, 12f);
                yield return Wait(0.3f);
            }
            yield return Wait(8f);
            report.AppendLine($"   after: dead {corvette.IsDead} health {corvette.currentHealth:F0}/{corvette.maxHealth:F0} hardpoints {(hpm != null ? hpm.hardpoints.Count : -1)} struck {Missile.Struck - struckBefore} launched {Missile.Launched - launchedBefore} shotDown {Missile.ShotDown} marks +{(corvette.GetComponent<HullScarring>()?.MarkCount ?? 0) - marksBefore}");
            if (hpm != null) report.AppendLine("   " + string.Join(", ", hpm.hardpoints.Select(h => $"{h.name}={h.currentHealth:F0}")));
        }

        Laser.ResetStats();
        for (int i = 0; i < 6; i++)
        {
            yield return Wait(30f);
            int total = Laser.StatHardpoint + Laser.StatHullFoundHardpointBelow + Laser.StatHull + Laser.StatShield + Laser.StatOther + Laser.StatExpired;
            int marks = UnitHealthManager.Active.Where(u => u != null).Sum(u => u.GetComponent<HullScarring>()?.MarkCount ?? 0);
            report.AppendLine($"LASERS t={Time.time - startedAt:F0}s total {total}: hardpoint {Laser.StatHardpoint}  hull(child hardpoint) {Laser.StatHullFoundHardpointBelow}  bare hull {Laser.StatHull}  shield {Laser.StatShield}  wreck/rock/fighter {Laser.StatOther}  missed {Laser.StatExpired}   marks on living ships {marks}");
            report.AppendLine($"   bolt speed avg {(Laser.SpeedCount > 0 ? Laser.SpeedSum / Laser.SpeedCount : 0):F0} max {Laser.SpeedMax:F0}");
            foreach ((string label, Laser.MissStats m) in new[] { ("at ships", Laser.MissShip), ("at fighters/missiles", Laser.MissCraft) })
            {
                int measured = Mathf.Max(1, m.count - m.noTarget);
                report.AppendLine($"   misses {label}: {m.count} (target gone {m.noTarget})  closest pass avg {m.closest / measured:F1}  near<3 {m.near} mid<10 {m.mid} wild {m.wild}  fired from {m.fireDistance / measured:F0}  bolt {m.boltSpeed / measured:F0}  target moving {m.targetSpeed / measured:F1}  shooter moving {m.shooterSpeed / measured:F1}");
            }
        }
        cinematic.Exit();
        capturing = false;
    }

    private IEnumerator Wait(float seconds)
    {
        float until = Time.time + seconds;
        while (Time.time < until) yield return null;
    }

    private static ShipType Class(UnitHealthManager unit) => unit.TryGetComponent(out SpaceUnit su) ? su.shipType : ShipType.Station;

    private static UnitHealthManager Pick(System.Func<UnitHealthManager, bool> filter)
    {
        return UnitHealthManager.Active.Where(u => u != null && !u.IsDead && !u.IsDefense && u.GetComponent<Squadron>() == null && filter(u))
            .OrderByDescending(u => u.currentHealth).FirstOrDefault();
    }

    private bool ShowStation()
    {
        UnitHealthManager station = UnitHealthManager.Active.FirstOrDefault(u => u != null && !u.IsDead && u.isBattleStation)
            ?? UnitHealthManager.Active.FirstOrDefault(u => u != null && !u.IsDead && u.IsDefense);
        if (station == null) return false;
        onOverview = false;
        cinematic.Spectate(station);
        return true;
    }

    private void Remember(UnitHealthManager unit)
    {
        recent.Add(unit);
        if (recent.Count > 3) recent.RemoveAt(0);
    }

    // A squadron worth filming: some of its craft are dogfighting, being chased or strafing a ship right now.
    private static bool InTheFight(Squadron squadron)
    {
        int busy = 0;
        foreach (Fighter fighter in squadron.fighters)
            if (fighter != null && fighter.Alive && (fighter.Prey != null || fighter.Pursuer != null || fighter.ShipAim != null || fighter.IsFiring)) busy++;
        return busy >= 2;
    }

    // Something firing right now, weighted towards the big guns and missile boats.
    private UnitHealthManager PickAction()
    {
        // Carriers hang back launching craft and barely fight: they're not worth the screen time.
        List<UnitHealthManager> firing = UnitHealthManager.Active
            .Where(u => u != null && !u.IsDead && !u.IsDefense && !recent.Contains(u) && Time.time - u.LastFiredAt < FiringWindow && Class(u) != ShipType.Carrier)
            .ToList();

        List<UnitHealthManager> heroes = firing.Where(u => u.entry != null && u.entry.IsHero).ToList();
        List<UnitHealthManager> squadrons = firing.Where(u => u.TryGetComponent(out Squadron s) && s.Engaging && InTheFight(s)).ToList();
        // Strike craft flying together: bombers forming up for or flying a run (the Human V, the Avanti line),
        // and escorts riding with them. Firing or not.
        List<UnitHealthManager> formations = UnitHealthManager.Active
            .Where(u => u != null && !u.IsDead && !recent.Contains(u) && u.TryGetComponent(out Squadron s)
                && ((s.FlyingBombingRuns && s.BomberPhase != Squadron.RunPhase.Egress) || (s.Escorting != null && s.Escorting.FlyingBombingRuns)))
            .ToList();
        List<UnitHealthManager> missiles = firing.Where(u => u.GetComponentInChildren<MissileLauncher>() != null).ToList();
        List<UnitHealthManager> capitals = firing.Where(u => u.TryGetComponent(out SpaceUnit su)
            && (su.shipType == ShipType.Battleship || su.shipType == ShipType.Cruiser)).ToList();
        List<UnitHealthManager> escorts = firing.Where(u => u.GetComponent<Squadron>() == null).Except(capitals).ToList();

        float roll = UnityEngine.Random.value;
        List<UnitHealthManager> pool =
            roll < 0.1f && heroes.Count > 0 ? heroes :
            roll < 0.27f && missiles.Count > 0 ? missiles :
            roll < 0.52f && capitals.Count > 0 ? capitals :
            roll < 0.66f && formations.Count > 0 ? formations :
            roll < 0.86f && squadrons.Count > 0 ? squadrons :
            escorts.Count > 0 ? escorts :
            capitals.Count > 0 ? capitals : firing;
        if (pool.Count == 0)
        {
            List<UnitHealthManager> all = UnitHealthManager.Active.Where(u => u != null && !u.IsDead).ToList();
            return MostEngaged(all);
        }
        return pool[UnityEngine.Random.Range(0, pool.Count)];
    }

    // A warship in the thick of it: the most enemy warships close by.
    private static UnitHealthManager MostEngaged(List<UnitHealthManager> all)
    {
        List<UnitHealthManager> ships = all.Where(u => !u.IsDefense && u.GetComponent<Squadron>() == null && !u.IsFreeUnit && Class(u) != ShipType.Carrier).ToList();
        return ships.OrderByDescending(u => ships.Count(o => o.isAttackerSide != u.isAttackerSide && Vector3.Distance(o.transform.position, u.transform.position) < 220f))
            .FirstOrDefault();
    }

    private static string Describe(UnitHealthManager unit)
    {
        string name = unit.entry != null && !string.IsNullOrEmpty(unit.entry.shipName) ? unit.entry.shipName : unit.name.Replace("(Clone)", "");
        string craft = "";
        if (unit.TryGetComponent(out Squadron s))
        {
            int pairs = s.fighters.Count(f => f != null && f.IsElementLead);
            craft = s.FlyingBombingRuns ? $" [bombing run: {s.BomberPhase}]" : s.Escorting != null ? $" [escort{(s.EnemySquadron != null ? ", engaging" : "")}]" : s.Engaging ? $" [{(s.EnemySquadron != null ? "dogfight" : "strafing")}]" : " [formation]";
            if (pairs > 0) craft += $" pairs={pairs}";
        }
        return $"{name} ({(unit.isAttackerSide ? "human" : "avanti")}) hp={(unit.maxHealth > 0f ? unit.currentHealth / unit.maxHealth : 0f):P0}{craft}";
    }

    // Strike craft on camera, every couple of seconds, against the frame number (for pulling stills).
    private float nextCraftLogAt;
    private readonly StringBuilder craftLog = new StringBuilder();

    private void LogCraftShot()
    {
        if (cinematic == null || !capturing || Time.time < nextCraftLogAt) return;
        nextCraftLogAt = Time.time + 2f;
        UnitHealthManager on = cinematic.Target;
        if (on == null || !on.TryGetComponent(out Squadron s)) return;
        Fighter pilot = cinematic.FeaturedPilot;
        string who = pilot == null ? "formation" : pilot.IsElementLead ? "pair lead" : pilot.IsWingman ? "wingman" : "solo";
        float partner = pilot != null && pilot.Partner != null ? Vector3.Distance(pilot.transform.position, pilot.Partner.transform.position) : -1f;
        bool inView = pilot == null || InView(pilot.transform.position);
        craftLog.AppendLine($"frame {frame} t={Time.time - startedAt:F0}s {Describe(on)} shot={who} combat={(pilot != null && pilot.InCombat)} partnerDist={partner:F0} inView={inView}");
    }

    private bool InView(Vector3 point)
    {
        Vector3 v = mainCamera.WorldToViewportPoint(point);
        return v.z > 0f && v.x > 0.1f && v.x < 0.9f && v.y > 0.1f && v.y < 0.9f;
    }

    // ---------------- Capture ----------------

    private void SetupCapture()
    {
        GameObject go = new GameObject("CaptureCamera");
        captureCamera = go.AddComponent<Camera>();
        if (mainCamera != null) captureCamera.CopyFrom(mainCamera);
        UniversalAdditionalCameraData data = captureCamera.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        captureCamera.allowHDR = true;
        captureCamera.farClipPlane = Mathf.Max(captureCamera.farClipPlane, 6000f);
        target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        captureCamera.targetTexture = target;
        readback = new Texture2D(width, height, TextureFormat.RGB24, false);
    }

    private double wallStart;
    private float fpsWindowStart = -1f, fpsWorst = float.MaxValue;
    private int fpsFrames;

    // Live mode: the frame rate through the fight, every 10 seconds (average and worst frame).
    // The soundtrack's cues, for scoring the film afterwards the way MusicManager plays it in game: calm until
    // a shot is fired (within 6s), combat until 25s pass without one. Video time = frame / frameRate.
    private bool musicCombat;
    private readonly StringBuilder musicCues = new StringBuilder();

    private void LogMusicCue()
    {
        if (!capturing) return;
        float sinceShot = Time.time - UnitHealthManager.LastShotAnywhere;
        bool want = musicCombat ? sinceShot < 25f : sinceShot < 6f;
        if (musicCues.Length == 0) musicCues.AppendLine($"{(float)frame / frameRate:F2} calm");
        if (want == musicCombat) return;
        musicCombat = want;
        musicCues.AppendLine($"{(float)frame / frameRate:F2} {(want ? "combat" : "calm")}");
    }

    private void Update()
    {
        LogCraftShot();
        LogMusicCue();
        if (!live || !capturing) return;
        if (fpsWindowStart < 0f) fpsWindowStart = Time.unscaledTime;
        fpsFrames++;
        if (Time.unscaledDeltaTime > 0f) fpsWorst = Mathf.Min(fpsWorst, 1f / Time.unscaledDeltaTime);
        float span = Time.unscaledTime - fpsWindowStart;
        if (span < 10f) return;
        report.AppendLine($"  fps t={Time.time - startedAt:F0}s avg {fpsFrames / span:F0} worst {fpsWorst:F0}");
        fpsWindowStart = Time.unscaledTime;
        fpsFrames = 0;
        fpsWorst = float.MaxValue;
    }

    private void LateUpdate()
    {
        if (preview || captureCamera == null || mainCamera == null) return;
        captureCamera.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
        captureCamera.fieldOfView = mainCamera.fieldOfView;
    }

    // ---------------- Piped capture ----------------
    // -frames -pipeTo <file.mkv>: every frame is copied off the GPU in the background (AsyncGPUReadback, a few
    // frames in flight) and streamed as raw pixels into ffmpeg, which encodes on its own threads. No image files,
    // and the game never stalls waiting for a readback. Frames stay in order: the oldest request is written first.
    private string pipeTo;
    private System.Diagnostics.Process encoder;
    private Stream encoderInput;
    private readonly Queue<UnityEngine.Rendering.AsyncGPUReadbackRequest> inFlight = new Queue<UnityEngine.Rendering.AsyncGPUReadbackRequest>();
    private byte[] frameBytes;
    private const int MaxInFlight = 4;

    private bool StartEncoder()
    {
        if (string.IsNullOrEmpty(pipeTo) || encoder != null) return encoder != null;
        string flip = HasFlag("-noFlip") ? "" : "-vf vflip ";
        var info = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = $"-hide_banner -loglevel error -y -f rawvideo -pix_fmt rgba -s {width}x{height} -r {frameRate} -i - {flip}-c:v h264_amf -quality quality -rc cqp -qp_i 16 -qp_p 18 \"{pipeTo}\"",
            UseShellExecute = false,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };
        encoder = System.Diagnostics.Process.Start(info);
        encoderInput = encoder.StandardInput.BaseStream;
        frameBytes = new byte[width * height * 4];
        report.AppendLine("encoding to " + pipeTo);
        return true;
    }

    private void WriteFrame(UnityEngine.Rendering.AsyncGPUReadbackRequest request)
    {
        if (request.hasError) { report.AppendLine($"readback error at frame {frame}"); return; }
        request.GetData<byte>().CopyTo(frameBytes);
        encoderInput.Write(frameBytes, 0, frameBytes.Length);
        frame++;
    }

    private void DrainReadbacks(bool all)
    {
        while (inFlight.Count > 0)
        {
            UnityEngine.Rendering.AsyncGPUReadbackRequest oldest = inFlight.Peek();
            if (!oldest.done)
            {
                if (!all && inFlight.Count < MaxInFlight) return;
                oldest.WaitForCompletion();
            }
            WriteFrame(inFlight.Dequeue());
        }
    }

    private void StopEncoder()
    {
        if (encoder == null) return;
        DrainReadbacks(true);
        encoderInput.Flush();
        encoderInput.Close();
        encoder.WaitForExit(120000);
        report.AppendLine($"encoder exit {(encoder.HasExited ? encoder.ExitCode.ToString() : "timeout")} frames={frame}");
        encoder = null;
    }

    private IEnumerator CaptureLoop()
    {
        while (true)
        {
            if (!string.IsNullOrEmpty(pipeTo))
            {
                yield return new WaitForEndOfFrame();
                if (!capturing || captureCamera == null) { if (encoder != null && !capturing) StopEncoder(); continue; }
                if (!StartEncoder()) continue;
                if (Application.isBatchMode) captureCamera.Render(); // Headless: nothing draws cameras on its own.
                inFlight.Enqueue(UnityEngine.Rendering.AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32));
                DrainReadbacks(false);
                continue;
            }

            yield return new WaitForEndOfFrame();
            if (!capturing || captureCamera == null) continue;

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = previous;
            readback.Apply(false);
            File.WriteAllBytes(Path.Combine(outputDir, $"f{frame:D5}.jpg"), readback.EncodeToJPG(90));
            frame++;
        }
    }

    private void Finish()
    {
        StopEncoder();
        if (!report.ToString().Contains("BOLTS ")) report.Append(Laser.OutcomeReport());
        File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
        if (craftLog.Length > 0) File.WriteAllText(Path.Combine(outputDir, "craft_shots.txt"), craftLog.ToString());
        if (musicCues.Length > 0) File.WriteAllText(Path.Combine(outputDir, "music_cues.txt"), musicCues.ToString() + $"{(float)frame / frameRate:F2} end\n");
        Debug.Log("SIEGE REPORT\n" + report);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(0);
#else
        Application.Quit();
#endif
    }

    // Dev check (-replayTest): at -replayAt seconds (default 90) the battle so far is replayed: cinematic and
    // free cameras, normal and fast speed, jumps back and forward. Stills and timings go to the capture dir.
    private bool replaying;

    private IEnumerator ReplayTest()
    {
        float.TryParse(Argument("-replayAt", "90"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float at);
        // Stills of the real battle at a few moments, with the camera that took them, to compare with the replay.
        List<(float t, Vector3 pos, Quaternion rot, float fov)> moments = new List<(float, Vector3, Quaternion, float)>();
        foreach (float fraction in new[] { 0.35f, 0.55f, 0.75f, 0.95f })
        {
            while (Time.time < startedAt + at * fraction) yield return null;
            yield return new WaitForEndOfFrame();
            Camera live = Camera.main;
            moments.Add((Time.time, live.transform.position, live.transform.rotation, live.fieldOfView));
            ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"pair{moments.Count - 1}_live.png"));
        }
        while (Time.time < startedAt + at) yield return null;
        ReplayRecorder recorder = ReplayRecorder.Instance;
        if (recorder == null) { report.AppendLine("replay test: no recorder"); Finish(); yield break; }
        report.AppendLine($"replay test at t={Time.time - startedAt:F0}s fps-so-far recording avg {recorder.TotalMs / Mathf.Max(1, recorder.Frames):F2} ms worst {recorder.WorstMs:F1} ms");
        replaying = true;
        StartCoroutine(ReplayPlayer.Run());
        yield return null;
        yield return null;
        ReplayPlayer player = ReplayPlayer.Instance;
        report.AppendLine(recorder.Summary());
        float span = player.End - player.Start0;

        IEnumerator Watch(string label, float from, float seconds, float speed, ReplayCamera.Mode mode)
        {
            player.Camera.SetMode(mode);
            player.SetSpeed(speed);
            player.SetPaused(false);
            player.Seek(player.Start0 + from);
            float until = Time.unscaledTime + seconds;
            float worst = 0f, total = 0f;
            int frames = 0;
            while (Time.unscaledTime < until)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime * 1000f;
                if (frames > 3) { worst = Mathf.Max(worst, dt); total += dt; }
                frames++;
            }
            int shown = 0;
            foreach (ReplayItem item in player.Data.items) if (item.ghostOn) shown++;
            ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"replay_{label}.png"));
            yield return null;
            report.AppendLine($"replay {label}: t={player.Now - player.Start0:F1}s speed {speed} {mode} frame avg {total / Mathf.Max(1, frames - 4):F1} ms worst {worst:F0} ms ghosts shown {shown} shot '{player.Camera.ShotName}'");
        }

        // The same moments from the same cameras, replayed.
        player.Camera.SetMode(ReplayCamera.Mode.Free);
        player.SetPaused(true);
        for (int i = 0; i < moments.Count; i++)
        {
            player.Seek(moments[i].t);
            player.Camera.SetMode(ReplayCamera.Mode.Cinematic);
            Camera.main.transform.SetPositionAndRotation(moments[i].pos, moments[i].rot);
            player.Camera.SetMode(ReplayCamera.Mode.Free); // (takes its heading from where the camera now looks)
            Camera.main.fieldOfView = moments[i].fov;
            for (int f = 0; f < 4; f++) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"pair{i}_replay.png"));
            yield return null;
            report.AppendLine($"pair{i}: t={moments[i].t - startedAt:F1}s cam {moments[i].pos} fov {moments[i].fov:F1}");
        }
        Camera.main.fieldOfView = 60f;
        System.Text.StringBuilder lines = new System.Text.StringBuilder();
        foreach (var m in moments) lines.AppendLine(string.Join(",", new[] { m.t, m.pos.x, m.pos.y, m.pos.z, m.rot.x, m.rot.y, m.rot.z, m.rot.w, m.fov }.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        File.WriteAllText(Path.Combine(outputDir, "moments.txt"), lines.ToString());

        yield return Watch("cinematic_early", Mathf.Min(20f, span * 0.2f), 6f, 1f, ReplayCamera.Mode.Cinematic);
        yield return Watch("cinematic_mid_fast", span * 0.6f, 6f, 4f, ReplayCamera.Mode.Cinematic);
        // Free camera: high over the middle of the fight, looking down at it.
        player.Camera.SetMode(ReplayCamera.Mode.Free);
        Transform eye = Camera.main.transform;
        eye.position = eye.position - eye.forward * 250f + Vector3.up * 120f;
        yield return Watch("free_late", span * 0.9f, 4f, 1f, ReplayCamera.Mode.Free);
        yield return Watch("rewind_early", Mathf.Min(35f, span * 0.4f), 4f, 1f, ReplayCamera.Mode.Cinematic);
        yield return Watch("forward_end", span - 3f, 5f, 1f, ReplayCamera.Mode.Cinematic);
        report.AppendLine($"replay stage scale after playback: {player.Stage.localScale}, puffs recorded {player.Data.puffs.Count}");
        player.Exit();
        yield return null;

        // Saved as the game saves it, timed; the file's path goes in the report (-watchReplay opens it).
        float saveStarted = Time.realtimeSinceStartup;
        System.DateTime before = System.DateTime.Now.AddSeconds(-1);
        yield return ReplayFile.Save(recorder);
        float mainThread = Time.realtimeSinceStartup - saveStarted;
        string saved = null;
        while (saved == null && Time.realtimeSinceStartup - saveStarted < 300f)
        {
            yield return new WaitForSecondsRealtime(1f);
            if (!Directory.Exists(ReplayFile.Folder)) continue;
            foreach (string f in Directory.GetFiles(ReplayFile.Folder, "*" + ReplayFile.Extension, SearchOption.AllDirectories))
                if (File.GetLastWriteTime(f) > before) saved = f;
        }
        report.AppendLine(saved == null ? "replay save: no file after 300 s"
            : $"replay save: {saved} {new FileInfo(saved).Length / 1048576f:F1} MB, main thread {mainThread:F1} s, written after {Time.realtimeSinceStartup - saveStarted:F0} s");
        report.AppendLine(ReplayFile.LastSizes);

        // Round trip: the saved file read back, compared value by value with what was recorded.
        if (saved != null)
        {
            ReplayRecorder loaded = null;
            yield return ReplayFile.Load(saved, (r, e) => loaded = r);
            if (loaded == null) report.AppendLine("round trip: load failed");
            else
            {
                int bad = 0;
                void Diff(string what) { if (bad++ < 25) report.AppendLine("  round trip: " + what); }
                report.AppendLine($"round trip: anchors {recorder.anchors.Count}/{loaded.anchors.Count} items {recorder.items.Count}/{loaded.items.Count}");
                for (int i = 0; i < Mathf.Min(recorder.anchors.Count, loaded.anchors.Count); i++)
                {
                    ReplayAnchor a = recorder.anchors[i], b = loaded.anchors[i];
                    foreach (float f in new[] { 0f, 0.5f, 1f })
                    {
                        float t = Mathf.Lerp(a.born, Mathf.Min(a.gone, recorder.EndTime), f);
                        int c1 = 0, c2 = 0;
                        ReplayPose pa = a.pose.Evaluate(t, ref c1), pb = b.pose.Evaluate(t, ref c2);
                        if ((pa.p - pb.p).magnitude > 0.01f || (pa.s - pb.s).magnitude > 0.001f) Diff($"anchor {a.name} t={t:F1} pos {pa.p} vs {pb.p} scale {pa.s} vs {pb.s}");
                    }
                }
                for (int i = 0; i < Mathf.Min(recorder.items.Count, loaded.items.Count); i++)
                {
                    ReplayItem a = recorder.items[i], b = loaded.items[i];
                    if (a.GetType() != b.GetType()) { Diff($"item {i} type {a.GetType().Name} vs {b.GetType().Name}"); continue; }
                    foreach (float f in new[] { 0f, 0.5f, 1f })
                    {
                        float t = Mathf.Lerp(a.born, Mathf.Min(a.gone, recorder.EndTime), f);
                        int c1 = 0, c2 = 0, c3 = 0, c4 = 0;
                        ReplayPose pa = a.pose.Evaluate(t, ref c1), pb = b.pose.Evaluate(t, ref c2);
                        ReplayAnchor aa = a.anchors.Evaluate(t, ref c3), ab = b.anchors.Evaluate(t, ref c4);
                        if ((pa.p - pb.p).magnitude > 0.01f || (pa.s - pb.s).magnitude > 0.001f || ReplayPose.AngleBetween(pa.r, pb.r) > 0.5f)
                            Diff($"item {a.label} ({a.GetType().Name}) t={t:F1} pos {pa.p} vs {pb.p} scale {pa.s} vs {pb.s} keys {a.pose.Count}/{b.pose.Count} scales {(a.pose.scales != null ? a.pose.scales.Count : -1)}/{(b.pose.scales != null ? b.pose.scales.Count : -1)}");
                        if ((aa != null ? aa.id : -1) != (ab != null ? ab.id : -1)) Diff($"item {a.label} t={t:F1} anchor {aa?.id} vs {ab?.id}");
                    }
                    if (a is ReplayMeshItem ma && b is ReplayMeshItem mb)
                    {
                        int c5 = 0, c6 = 0;
                        Mesh xa = ma.meshes.Evaluate(a.born + 0.01f, ref c5), xb = mb.meshes.Evaluate(a.born + 0.01f, ref c6);
                        if (xa != null && xb != null && (xa.bounds.size - xb.bounds.size).magnitude > 0.01f * Mathf.Max(1f, xa.bounds.size.magnitude))
                            Diff($"mesh {a.label}: {xa.name} {xa.bounds.size} vs {xb.name} {xb.bounds.size}");
                    }
                }
                report.AppendLine($"round trip: {bad} differences");
                Destroy(loaded.gameObject);
            }
        }
        Finish();
    }

    // -mock: the small fight is played out, then its replay is watched with a still free camera on the first
    // exchange of fire, every frame captured, and every warship hull's size on screen logged frame by frame.
    private IEnumerator MockReplayTest()
    {
        startedAt = Time.time;
        if (cinematic != null && CinematicCamera.Active) cinematic.Exit();
        float firstShot = -1f, firstHit = -1f;
        Vector3 front = Vector3.zero;
        string hitName = null;
        Transform hitRoot = null;
        // Live stills of lit shields, from a camera put right on them (the replay is shown the same moments).
        List<(float t, Vector3 pos, Quaternion rot)> shieldShots = new List<(float, Vector3, Quaternion)>();
        Dictionary<UnitHealthManager, int> avantiBands = new Dictionary<UnitHealthManager, int>(), avantiIds = new Dictionary<UnitHealthManager, int>();
        float nextShieldShot = 0f;
        foreach (RTSCameraController c in FindObjectsByType<RTSCameraController>(FindObjectsSortMode.None)) c.enabled = false;
        while (!GameManager.CombatOver && Time.time - startedAt < 300f)
        {
            if (shieldShots.Count < 4 && Time.time >= nextShieldShot)
            {
                foreach (ShieldGenerator g in FindObjectsByType<ShieldGenerator>(FindObjectsSortMode.None))
                {
                    MeshRenderer bubble = g.BubbleRenderer;
                    if (bubble == null || !bubble.enabled || !bubble.gameObject.activeInHierarchy) continue;
                    Bounds b = bubble.bounds;
                    Transform eye = Camera.main.transform;
                    eye.position = b.center + (g.transform.right * 1.2f + Vector3.up * 0.5f).normalized * b.extents.magnitude * 2.5f;
                    eye.LookAt(b.center);
                    Camera.main.fieldOfView = 60f;
                    yield return new WaitForEndOfFrame();
                    shieldShots.Add((Time.time, eye.position, eye.rotation));
                    ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"shield{shieldShots.Count - 1}_live.png"));
                    report.AppendLine($"mock: shield still {shieldShots.Count - 1} t={Time.time - startedAt:F2}s on {g.name}, bubble scale {bubble.transform.lossyScale} rot {bubble.transform.rotation.eulerAngles}");
                    nextShieldShot = Time.time + 6f;
                    break;
                }
            }
            // -avantiStills: close-ups of each Avanti warship as its hull drops past 75%, 50% and 25%.
            if (HasFlag("-avantiStills"))
            {
                UnitHealthManager pick = null; int band = 0;
                foreach (UnitHealthManager u in UnitHealthManager.Active)
                {
                    if (u == null || u.IsDead || !u.name.StartsWith("Avanti") || u.GetComponent<Squadron>() != null) continue;
                    float f = u.currentHealth / Mathf.Max(1f, u.maxHealth);
                    int b = f < 0.25f ? 3 : f < 0.5f ? 2 : f < 0.75f ? 1 : 0;
                    avantiBands.TryGetValue(u, out int seen);
                    if (b > seen) { pick = u; band = b; break; }
                }
                if (pick != null)
                {
                    avantiBands[pick] = band;
                    Renderer body = null;
                    foreach (MeshRenderer r in pick.GetComponentsInChildren<MeshRenderer>())
                        if (r.enabled && (body == null || r.bounds.size.sqrMagnitude > body.bounds.size.sqrMagnitude)) body = r;
                    if (body != null)
                    {
                        int id = avantiIds.TryGetValue(pick, out int known) ? known : (avantiIds[pick] = avantiIds.Count);
                        Transform eye = Camera.main.transform;
                        Camera.main.fieldOfView = 50f;
                        Vector3[] views = { pick.transform.right + Vector3.up * 0.6f, -pick.transform.right + Vector3.up * 0.6f };
                        for (int v = 0; v < views.Length; v++)
                        {
                            eye.position = body.bounds.center + views[v].normalized * body.bounds.extents.magnitude * 1.3f;
                            eye.LookAt(body.bounds.center);
                            yield return new WaitForEndOfFrame();
                            ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"avanti{id}_{pick.name.Replace("(Clone)", "")}_{100 - band * 25}pct_{(v == 0 ? "right" : "left")}.png"));
                            yield return null;
                        }
                        int dents = 0;
                        MeshFilter mf = body.GetComponent<MeshFilter>();
                        if (mf != null && ReplayRecorder.Instance != null && ReplayRecorder.Instance.meshes.TryGetValue(mf.sharedMesh, out var hist) && hist.Source != null)
                        {
                            Vector3[] now = mf.sharedMesh.vertices, was = hist.Source.vertices;
                            for (int i = 0; i < Mathf.Min(now.Length, was.Length); i++) if ((now[i] - was[i]).sqrMagnitude > 1e-6f) dents++;
                        }
                        report.AppendLine($"mock: avanti still {id} {pick.name} hull {pick.currentHealth / pick.maxHealth:P0}, body {body.name} mesh {(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + "/" + mf.sharedMesh.vertexCount : "-")}, verts moved {dents}, hardpoints lost {System.Array.FindAll(pick.GetComponentsInChildren<HardpointHealth>(), h => h.Destroyed).Length}/{pick.GetComponentsInChildren<HardpointHealth>().Length}");
                    }
                }
            }
            if (firstHit < 0f)
            {
                foreach (UnitHealthManager u in UnitHealthManager.Active)
                {
                    if (u == null || u.IsDead || u.GetComponent<Squadron>() != null) continue;
                    ShieldGenerator shield = u.GetComponent<ShieldGenerator>();
                    bool hurt = u.currentHealth < u.maxHealth - 0.01f || (shield != null && shield.RippleCount > 0);
                    if (!hurt) continue;
                    firstHit = Time.time; hitName = u.name; hitRoot = u.transform;
                    report.AppendLine($"mock: first hit t={firstHit - startedAt:F2}s on {u.name} at {u.transform.position}");
                    break;
                }
            }
            if (firstShot < 0f && UnitHealthManager.LastShotAnywhere > startedAt)
            {
                firstShot = UnitHealthManager.LastShotAnywhere;
                // Where the two lines meet.
                Vector3 a = Vector3.zero, b = Vector3.zero; int na = 0, nb = 0;
                foreach (UnitHealthManager u in UnitHealthManager.Active)
                {
                    if (u == null || u.IsDead) continue;
                    if (u.isAttackerSide) { a += u.transform.position; na++; } else { b += u.transform.position; nb++; }
                }
                front = (a / Mathf.Max(1, na) + b / Mathf.Max(1, nb)) * 0.5f;
                report.AppendLine($"mock: first shot t={firstShot - startedAt:F1}s, lines meet at {front}");
            }
            yield return null;
        }
        report.AppendLine($"mock: battle over={GameManager.CombatOver} at t={Time.time - startedAt:F0}s");

        // Turrets left floating: for each intact hardpoint on a dented hull, how much further the hull surface under
        // it now is than on the undamaged model.
        {
            int checkedMounts = 0, floating = 0;
            float worst = 0f;
            string worstName = "";
            ReplayRecorder rec = ReplayRecorder.Instance;
            MeshFilter[] filters = FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
            int still = 0;
            foreach (var pair in rec.meshes)
            {
                Mesh copy = pair.Key, source = pair.Value.Source;
                if (copy == null || source == null) continue;
                MeshFilter filter = System.Array.Find(filters, f => f != null && f.sharedMesh == copy);
                if (filter == null) continue;
                Vector3[] now = copy.vertices, before = source.vertices;
                foreach (HardpointHealth h in filter.transform.root.GetComponentsInChildren<HardpointHealth>())
                {
                    if (h.Destroyed) continue;
                    Vector3 local = filter.transform.InverseTransformPoint(h.transform.position);
                    float dNow = float.MaxValue, dBefore = float.MaxValue;
                    foreach (Vector3 v in now) dNow = Mathf.Min(dNow, (v - local).sqrMagnitude);
                    foreach (Vector3 v in before) dBefore = Mathf.Min(dBefore, (v - local).sqrMagnitude);
                    float gap = (Mathf.Sqrt(dNow) - Mathf.Sqrt(dBefore)) * filter.transform.lossyScale.x;
                    checkedMounts++;
                    if (gap > 0.05f) floating++;
                    if (gap > worst) { worst = gap; worstName = filter.transform.root.name + "/" + h.name; }
                }
                if (still < 3)
                {
                    Renderer body = filter.GetComponent<Renderer>();
                    Transform eye = Camera.main.transform;
                    eye.position = body.bounds.center + (filter.transform.root.right + Vector3.up * 0.7f).normalized * body.bounds.extents.magnitude * 1.4f;
                    eye.LookAt(body.bounds.center);
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"dented{still}.png"));
                    still++;
                    yield return null;
                }
            }
            report.AppendLine($"mock: dented hulls {rec.meshes.Count}, intact mounts checked {checkedMounts}, floating (gap > 0.05) {floating}, worst {worst:F3} on {worstName}");
        }
        yield return new WaitForSecondsRealtime(3f);

        StartCoroutine(ReplayPlayer.Run());
        yield return null; yield return null;
        ReplayPlayer player = ReplayPlayer.Instance;
        if (player == null || firstShot < 0f) { report.AppendLine("mock: no replay / no shots"); yield break; }

        // The live shield stills' moments, replayed from the same cameras.
        for (int i = 0; i < shieldShots.Count; i++)
        {
            player.SetPaused(true);
            player.Seek(shieldShots[i].t);
            player.Camera.SetMode(ReplayCamera.Mode.Cinematic);
            Camera.main.transform.SetPositionAndRotation(shieldShots[i].pos, shieldShots[i].rot);
            player.Camera.SetMode(ReplayCamera.Mode.Free);
            Camera.main.fieldOfView = 60f;
            for (int f = 0; f < 5; f++) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"shield{i}_replay.png"));
            foreach (ReplayItem item in player.Data.items)
            {
                if (!(item is ReplayShieldItem) || !item.ghostOn) continue;
                if (Vector3.Distance(item.ghostT.position, shieldShots[i].pos) > 200f) continue;
                report.AppendLine($"mock: replay shield {i} {item.label} ghost scale {item.ghostT.lossyScale} rot {item.ghostT.rotation.eulerAngles} local {item.ghostT.localScale}");
            }
            yield return null;
        }

        // A still camera on the first ship hit, from a couple of seconds before.
        if (firstHit > 0f) firstShot = firstHit;
        player.SetPaused(true);
        player.Seek(firstShot - 2f);
        yield return null; yield return null;
        Vector3 aim = front;
        float nearest = float.MaxValue;
        float frameSize = 20f;
        foreach (ReplayItem item in player.Data.items)
        {
            if (item.subject != ReplayKind.Ship || !item.ghostOn) continue;
            bool target = hitName != null && item.ghostParent != null && item.ghostParent.name == hitName;
            float d = target ? -1f : Vector3.Distance(item.ghostT.position, front);
            if (d < nearest)
            {
                nearest = d; aim = item.ghostT.position;
                Renderer r = item.ghost.GetComponent<Renderer>();
                if (r != null) { aim = r.bounds.center; frameSize = r.bounds.extents.magnitude; }
            }
        }
        player.Camera.SetMode(ReplayCamera.Mode.Cinematic);
        Camera.main.transform.position = aim + new Vector3(0.6f, 0.45f, -1f).normalized * frameSize * 3.5f;
        Camera.main.transform.LookAt(aim);
        player.Camera.SetMode(ReplayCamera.Mode.Free);
        Camera.main.fieldOfView = 60f;
        report.AppendLine($"mock: camera {Camera.main.transform.position} looking at {aim}");
        yield return null;

        Dictionary<ReplayItem, float> last = new Dictionary<ReplayItem, float>();
        StringBuilder frames = new StringBuilder();
        int jumps = 0;
        player.SetSpeed(1f);
        player.SetPaused(false);
        Camera view = Camera.main;
        for (int frame = 0; frame < 600 && player.Now < firstShot + 6f; frame++)
        {
            yield return new WaitForEndOfFrame();
            Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(outputDir, $"mock_{frame:000}.jpg"), shot.EncodeToJPG(80));
            Destroy(shot);
            frames.Append($"frame {frame} t={player.Now - startedAt:F3}");
            foreach (ReplayItem item in player.Data.items)
            {
                if (item.subject != ReplayKind.Ship || !item.ghostOn) continue;
                Renderer r = item.ghost.GetComponent<Renderer>();
                if (r == null) continue;
                Bounds b = r.bounds;
                Vector3 c = view.WorldToScreenPoint(b.center);
                if (c.z <= 0f) continue;
                float px = (view.WorldToScreenPoint(b.center + view.transform.up * b.extents.magnitude) - c).magnitude; // its radius on screen
                MeshFilter f = item.ghost.GetComponent<MeshFilter>();
                frames.Append($" | {item.label} r={px:F1}px lossy={item.ghostT.lossyScale.x:F3} anchor={(item.ghostParent != null ? item.ghostParent.ghost.lossyScale.x : 0f):F3} mesh={(f != null && f.sharedMesh != null ? f.sharedMesh.name + "/" + f.sharedMesh.vertexCount : "-")} ext={b.extents.magnitude:F2}");
                if (last.TryGetValue(item, out float before) && before > 3f && Mathf.Abs(px - before) / before > 0.15f)
                {
                    jumps++;
                    report.AppendLine($"mock: SIZE JUMP frame {frame} t={player.Now - startedAt:F3} {item.label} {before:F1}px -> {px:F1}px (lossy {item.ghostT.lossyScale.x:F3}, mesh {(f != null && f.sharedMesh != null ? f.sharedMesh.name + "/" + f.sharedMesh.vertexCount + " bounds " + f.sharedMesh.bounds.size : "-")}, drawn ext {b.extents.magnitude:F2})");
                }
                last[item] = px;
            }
            frames.AppendLine();
        }
        File.WriteAllText(Path.Combine(outputDir, "mock_frames.txt"), frames.ToString());
        report.AppendLine($"mock: {jumps} size jumps");
        player.Exit();
        yield return null;

        // Saved, for the same shield moments to be shown from the file (ReplayWatchTest -moments shield_moments.txt).
        StringBuilder lines = new StringBuilder();
        foreach (var m in shieldShots) lines.AppendLine(string.Join(",", new[] { m.t, m.pos.x, m.pos.y, m.pos.z, m.rot.x, m.rot.y, m.rot.z, m.rot.w, 60f }.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        File.WriteAllText(Path.Combine(outputDir, "shield_moments.txt"), lines.ToString());
        System.DateTime savedFrom = System.DateTime.Now.AddSeconds(-1);
        yield return ReplayFile.Save(ReplayRecorder.Instance);
        for (float waited = 0f; waited < 120f; waited += 1f)
        {
            yield return new WaitForSecondsRealtime(1f);
            bool done = false;
            if (Directory.Exists(ReplayFile.Folder))
                foreach (string f in Directory.GetFiles(ReplayFile.Folder, "*" + ReplayFile.Extension, SearchOption.AllDirectories))
                    if (File.GetLastWriteTime(f) > savedFrom) { report.AppendLine($"mock: saved {f}"); done = true; }
            if (done) break;
        }
    }

    // Development builds: -profile records Unity's profiler through the main engagement (-profileFrom seconds in,
    // default 45, for -profileFor seconds, default 60) to <captureDir>/siege_profile.raw, then quits.
    // SiegeProfileReport (editor) turns it into a summary.
    private IEnumerator ProfileFight()
    {
        float.TryParse(Argument("-profileFrom", "45"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float profileFrom);
        if (!float.TryParse(Argument("-profileFor", "60"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float profileFor)) profileFor = 60f;
        float from = startedAt + profileFrom;
        while (Time.time < from) yield return null;
        string path = Path.Combine(outputDir, "siege_profile.raw");
        UnityEngine.Profiling.Profiler.logFile = path;
        UnityEngine.Profiling.Profiler.enableBinaryLog = true;
        UnityEngine.Profiling.Profiler.maxUsedMemory = 256 * 1024 * 1024;
        UnityEngine.Profiling.Profiler.enabled = true;
        report.AppendLine($"profiling from t={Time.time - startedAt:F0}s units={UnitHealthManager.Active.Count}");
        float until = Time.time + profileFor;
        while (Time.time < until) yield return null;
        UnityEngine.Profiling.Profiler.enabled = false;
        UnityEngine.Profiling.Profiler.logFile = "";
        report.Append(Laser.OutcomeReport());
        report.AppendLine($"profiling done t={Time.time - startedAt:F0}s units={UnitHealthManager.Active.Count} particles={FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length} lights={FindObjectsByType<Light>(FindObjectsSortMode.None).Length} lines={FindObjectsByType<LineRenderer>(FindObjectsSortMode.None).Length} rigidbodies={FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Length}");
        Finish();
    }

    // Dev check (-lineCensus): every 5s, every visible renderer in the camera's view that stands tall and thin
    // (a vertical bar or line: altitude stalks and the like), by name, parent chain, type and colour.
    private IEnumerator LineCensus()
    {
        while (true)
        {
            yield return Wait(5f);
            Camera view = Camera.main;
            if (view == null) continue;
            Plane[] frustum = GeometryUtility.CalculateFrustumPlanes(view);
            report.AppendLine($"census t={Time.time - startedAt:F0}s cinematic={CinematicCamera.Active}");
            int listed = 0;
            foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(frustum, r.bounds)) continue;
                Vector3 size = r.bounds.size;
                bool tall = size.y > 4f && size.y > 3f * Mathf.Max(size.x, size.z);
                if (!tall && !(r is LineRenderer)) continue;
                string path = r.name;
                for (Transform t = r.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                string colour = r is LineRenderer line ? line.startColor.ToString() : r.sharedMaterial != null ? r.sharedMaterial.name : "-";
                report.AppendLine($"   {r.GetType().Name} {path} size {size.x:0.0}x{size.y:0.0}x{size.z:0.0} at {r.bounds.center} {colour}");
                if (++listed >= 40) break;
            }
        }
    }

    private IEnumerator BalanceRun()
    {
        float scale = float.TryParse(Argument("-timeScale", "3"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ts) ? ts : 3f;
        Application.targetFrameRate = -1;
        Time.timeScale = scale;
        startedAt = Time.time;
        DamageLedger.Enabled = true;
        DamageLedger.StartedAt = Time.time;
        BattleContext context = BattleContext.Instance;
        int CostOf(IEnumerable<ShipEntry> roster) => roster.Sum(e => e != null && e.type != null ? e.type.cost : 0);
        int popH = context.attackerRoster.Sum(e => e.type != null ? e.type.populationCost : 0), popA = context.defenderRoster.Sum(e => e.type != null ? e.type.populationCost : 0);
        report.AppendLine($"BALANCE {balance}  timeScale {scale}  humans cost {CostOf(context.attackerRoster)} pop {popH}  avanti cost {CostOf(context.defenderRoster)} pop {popA}");

        // Every warship and station that takes part (strike craft aside), and when it died.
        Dictionary<UnitHealthManager, float> seen = new Dictionary<UnitHealthManager, float>();
        Dictionary<UnitHealthManager, (string name, ShipType type, int cost, bool attacker, bool free)> info = new Dictionary<UnitHealthManager, (string, ShipType, int, bool, bool)>();
        float limit = 1500f;
        while (Time.time - startedAt < limit)
        {
            foreach (UnitHealthManager u in UnitHealthManager.Active)
            {
                if (u == null || u.GetComponent<Squadron>() != null || info.ContainsKey(u)) continue;
                SpaceUnit su = u.GetComponent<SpaceUnit>();
                info[u] = (u.IsDefense ? u.name.Replace("(Clone)", "") : (u.sourceShip != null ? u.sourceShip.name : u.name), su != null ? su.shipType : ShipType.Station,
                    u.sourceShip != null ? u.sourceShip.cost : 0, u.isAttackerSide, u.IsFreeUnit && !u.IsDefense);
            }
            foreach (var pair in info) if (!seen.ContainsKey(pair.Key) && (pair.Key == null || pair.Key.IsDead)) seen[pair.Key] = Time.time - startedAt;
            if (GameManager.CombatOver) break;
            yield return new WaitForSeconds(1f);
        }
        float end = Time.time - startedAt;
        bool retreatH = RetreatManager.Instance != null && RetreatManager.Instance.IsRetreating(true);
        bool retreatA = RetreatManager.Instance != null && RetreatManager.Instance.IsRetreating(false);
        report.AppendLine($"ended t={end:F0}s (game)  combatOver {GameManager.CombatOver}  humans retreating {retreatH}  avanti retreating {retreatA}");
        foreach (bool attacker in new[] { true, false })
        {
            var mine = info.Where(p => p.Value.attacker == attacker).ToList();
            int deployedCost = mine.Sum(p => p.Value.cost), lostCost = mine.Where(p => seen.ContainsKey(p.Key)).Sum(p => p.Value.cost);
            float hpLeft = 0f, hpMax = 0f;
            foreach (var p in mine) if (p.Key != null) { hpMax += p.Key.maxHealth; if (!p.Key.IsDead) hpLeft += p.Key.currentHealth; }
            report.AppendLine($"  {(attacker ? "HUMANS" : "AVANTI")}: lost {mine.Count(p => seen.ContainsKey(p.Key))}/{mine.Count} units, cost lost {lostCost}/{deployedCost} ({(deployedCost > 0 ? 100f * lostCost / deployedCost : 0f):F0}%), hull left {(hpMax > 0 ? 100f * hpLeft / hpMax : 0f):F0}%");
            foreach (var g in mine.GroupBy(p => (p.Value.name, p.Value.free)).OrderBy(g => g.Key.name))
            {
                var deaths = g.Where(p => seen.ContainsKey(p.Key)).Select(p => seen[p.Key]).OrderBy(t => t).ToList();
                report.AppendLine($"     {g.Key.name}{(g.Key.free ? " (shipyard guard)" : "")}: {deaths.Count}/{g.Count()} lost{(deaths.Count > 0 ? " at " + string.Join(", ", deaths.Select(t => $"{t:F0}s")) : "")}");
            }
        }
        report.AppendLine(DamageLedger.Report());
        Time.timeScale = 1f;
    }

    private static bool HasFlag(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

    private static string Argument(string name, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
        return fallback;
    }
}
