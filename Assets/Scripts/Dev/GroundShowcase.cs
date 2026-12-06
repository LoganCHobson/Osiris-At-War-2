using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public partial class GroundShowcase : MonoBehaviour
{

    private class Segment
    {
        public string title;
        public string subtitle;
        public PlanetArchetype look;
        public GroundWeather weather;
        public GroundMission mission;
        public bool humansAttack = true;
        public bool playerDefends;
        public bool capital;
        public bool lastStand;
        public bool briefing;
        public int attackers = 6;
        public int defenders = 5;
        public float seconds;
        public GroundBuildingKind[] buildings = { GroundBuildingKind.Barracks, GroundBuildingKind.DefenseBattery, GroundBuildingKind.MunitionsPlant };
    }

    private static readonly Segment[] Segments =
    {
        new Segment { title = "SEIZE THE REGION", subtitle = "Titans land on an Avanti-held region  ·  Terran world, rain", look = PlanetArchetype.Terran, weather = GroundWeather.Rain, mission = GroundMission.Assault, briefing = true, seconds = 62f },
        new Segment { title = "FINAL ASSAULT", subtitle = "Avanti strike the Titan capital  ·  Volcanic world, ash fall and eruptions", look = PlanetArchetype.Volcanic, weather = GroundWeather.AshFall, mission = GroundMission.Assault, humansAttack = false, capital = true, attackers = 7, seconds = 28f },
        new Segment { title = "RAID", subtitle = "Wreck half the structures, then pull out  ·  Tundra, snow and blizzard", look = PlanetArchetype.Tundra, weather = GroundWeather.Snow, mission = GroundMission.Raid, seconds = 28f },
        new Segment { title = "PURGE THE RESISTANCE", subtitle = "Avanti cells hide in the ruins  ·  Night: fog of war and line of sight", look = PlanetArchetype.Jungle, weather = GroundWeather.Night, mission = GroundMission.Purge, seconds = 28f },
        new Segment { title = "FREE THE CAPTIVES", subtitle = "Hold the labour camp, escort the captives out  ·  Desert dust storm", look = PlanetArchetype.Desert, weather = GroundWeather.DustStorm, mission = GroundMission.Rescue, seconds = 28f },
        new Segment { title = "LAST STAND", subtitle = "Badly outnumbered: hold out against the Avanti  ·  Ocean world, storm and lightning", look = PlanetArchetype.Ocean, weather = GroundWeather.Storm, mission = GroundMission.Assault, humansAttack = false, playerDefends = true, lastStand = true, attackers = 10, defenders = 3, seconds = 28f },
    };

    private readonly List<(double start, double end, string text, bool title)> captions = new List<(double, double, string, bool)>();
    private readonly StringBuilder report = new StringBuilder();
    private string outputDir;
    private Faction humans;
    private Faction avanti;

    private static double Wall => System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
    private static double pausedTotal;
    private static double pausedSince = -1;
    private static double videoTime => Wall - pausedTotal - (pausedSince >= 0 ? Wall - pausedSince : 0);

    private void PauseRecording()
    {
        if (pausedSince >= 0) return;
        recording = false;
        pausedSince = Wall;
    }

    private void ResumeRecording()
    {
        if (pausedSince < 0) return;
        pausedTotal += Wall - pausedSince;
        pausedSince = -1;
        recording = true;
    }

    private const double FrameInterval = 1.0 / 30.0;
    private const int MaxEncoding = 6;
    private RenderTexture capture;
    private readonly Stack<byte[]> buffers = new Stack<byte[]>();
    private readonly List<System.Threading.Tasks.Task> encoding = new List<System.Threading.Tasks.Task>();
    private readonly StringBuilder frameLog = new StringBuilder();
    private bool recording;
    private double lastCapture;
    private int frameIndex;
    private int pendingReadbacks;
    private readonly HashSet<string> notesShown = new HashSet<string>();

    private Camera cam;
    private Vector3 focus;
    private Vector3 focusVelocity;
    private Squad focusSquad;
    private Vector3 focusPoint;
    private float orbit;
    private float orbitSpeed = 6f;
    private float distance = 34f;
    private float lift = 20f;
    private float shotEndsAt;
    private float holdUntil;
    private int shotStyle;
    private readonly Dictionary<Squad, float> lastShown = new Dictionary<Squad, float>();
    private float nextStrikeAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        if (Application.isEditor || !System.Environment.GetCommandLineArgs().Contains("-groundShowcase") && !System.Environment.GetCommandLineArgs().Contains("-campaign") && !System.Environment.GetCommandLineArgs().Contains("-groundWar")) return;
        GameObject go = new GameObject("GroundShowcase");
        DontDestroyOnLoad(go);
        go.AddComponent<GroundShowcase>();
    }

    private static string Argument(string name, string fallback)
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
        return fallback;
    }

    private IEnumerator Start()
    {
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;
        Cursor.visible = false;
        outputDir = Argument("-showcaseOut", Path.Combine(Application.dataPath, "..", "GroundShowcase"));
        Directory.CreateDirectory(outputDir);
        if (System.Environment.GetCommandLineArgs().Contains("-groundWar"))
        {
            yield return GroundWarCampaign();
            yield break;
        }
        if (System.Environment.GetCommandLineArgs().Contains("-campaign"))
        {
            yield return Campaign();
            yield break;
        }

        while (GroundBattleManager.Instance == null) yield return null;
        GroundBattleManager preview = GroundBattleManager.Instance;
        Faction first = preview.previewAttacker, second = preview.previewDefender;
        humans = first != null && !first.IsAvanti ? first : second;
        avanti = humans == first ? second : first;
        report.AppendLine($"humans {humans?.name} avanti {avanti?.name} screen {Screen.width}x{Screen.height}");

        Directory.CreateDirectory(Path.Combine(outputDir, "frames"));
        capture = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
        StartCoroutine(CaptureLoop());
        float settle = Time.unscaledTime + 3f;
        while (Time.unscaledTime < settle) yield return null;
        double startedAt = videoTime;
        recording = true;

        if (System.Environment.GetCommandLineArgs().Contains("-groundFx"))
        {
            recording = false;
            yield return FxReview(Segments[0]);
            yield return FxReview(Segments[4]);
            File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
            Application.Quit();
            yield break;
        }
        if (System.Environment.GetCommandLineArgs().Contains("-groundStills"))
        {
            recording = false;
            foreach (Segment segment in Segments) yield return Stills(segment);
            File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
            Application.Quit();
            yield break;
        }
        foreach (Segment segment in Segments) yield return Run(segment);

        double endedAt = videoTime;
        recording = false;
        while (pendingReadbacks > 0) yield return null;
        System.Threading.Tasks.Task.WaitAll(encoding.ToArray());
        File.WriteAllText(Path.Combine(outputDir, "frames.tsv"), frameLog.ToString());
        report.AppendLine($"frames {frameIndex}");
        WriteCaptions(startedAt, endedAt);
        File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
        Application.Quit();
    }

    private IEnumerator Run(Segment segment)
    {
        notesShown.Clear();
        GroundBattleContext context = Prepare(segment);
        SceneManager.LoadScene(GroundBattleContext.SceneName);
        yield return null;
        while (GroundBattleManager.Instance == null || GroundBattleManager.Instance.Context != context) yield return null;
        yield return null;

        GroundBattleManager battle = GroundBattleManager.Instance;
        int side = battle.PlayerSide;
        battle.AutoPilot(GroundBattleRules.Attacker);
        battle.AutoPilot(GroundBattleRules.Defender);
        RTSCameraController rig = FindFirstObjectByType<RTSCameraController>();
        if (rig != null) rig.enabled = false;
        cam = Camera.main;
        lastShown.Clear();
        focusSquad = null;
        nextStrikeAt = 0f;
        report.AppendLine($"{segment.title}: weather {battle.Weather} hazard {battle.Hazards.Kind} squads-to-come atk {context.attackerUnits.Count} def {context.defenderUnits.Count}");

        double segmentStart = videoTime;
        captions.Add((segmentStart, segmentStart + 5f, segment.title, true));
        captions.Add((segmentStart, segmentStart + 5f, segment.subtitle, false));

        Shot(Vector3.zero, 210f, 70f, 6f);
        orbitSpeed = 5f;
        float establishing = Time.unscaledTime + (battle.Briefing ? 0f : 5f);
        while (Time.unscaledTime < establishing)
        {
            orbit += orbitSpeed * Time.unscaledDeltaTime;
            yield return null;
        }

        if (battle.Briefing)
        {
            Shot(Vector3.zero, 140f, 110f, 2f);
            captions.Add((videoTime + 5f, videoTime + 9f, "Pre-battle briefing: pick a landing zone", false));
            float briefUntil = Time.unscaledTime + 9f;
            while (Time.unscaledTime < briefUntil) yield return null;
            battle.BeginBattle(Mathf.Min(1, Mathf.Max(0, battle.LandingZones.Count - 1)));
            battle.AutoPilot(GroundBattleRules.Attacker);
            battle.AutoPilot(GroundBattleRules.Defender);
            if (rig != null) rig.enabled = false;
        }

        Vector2 zone = battle.ZoneOf(GroundBattleRules.Attacker);
        Shot(new Vector3(zone.x, 0f, zone.y), 34f, 14f, 5f);
        holdUntil = Time.unscaledTime + 5f;
        captions.Add((videoTime + 0.5f, videoTime + 4f, segment.lastStand ? "Last stand: survive the clock and the assault fails" : "Troops land at the landing zone", false));
        float landed = Time.unscaledTime + 5f;
        while (Time.unscaledTime < landed)
        {
            Direct(battle, side);
            yield return null;
        }

        PauseRecording();
        Time.timeScale = 8f;
        float skipUntil = Time.unscaledTime + 12f;
        while (Time.unscaledTime < skipUntil && !battle.Over && !Squad.All.Any(s => s != null && s.Alive && s.Engaging != null && s.side == GroundBattleRules.Attacker)) yield return null;
        float settle = Time.unscaledTime + 0.6f;
        while (Time.unscaledTime < settle) yield return null;
        Time.timeScale = 1f;
        shotEndsAt = 0f;
        holdUntil = 0f;
        PickShot(battle, side);
        focus = focusSquad != null ? focusSquad.Position : focusPoint;
        yield return null;
        ResumeRecording();

        float until = Time.unscaledTime + segment.seconds;
        float overAt = -1f;
        while (Time.unscaledTime < until)
        {
            if (battle == null) break;
            if (battle.Over && overAt < 0f)
            {
                overAt = Time.unscaledTime;
                captions.Add((videoTime, videoTime + 3f, battle.AttackerWon ? "Attackers win" : "Defenders hold", false));
            }
            if (overAt > 0f && Time.unscaledTime > overAt + 3f) break;
            if (side >= 0 && !segment.playerDefends) TryStrike(battle, side);
            Direct(battle, side);
            yield return null;
        }
        report.AppendLine($"  elapsed {battle?.Elapsed:0}s over {battle?.Over}");
    }

    private IEnumerator Stills(Segment segment)
    {
        GroundBattleContext context = Prepare(segment);
        context.briefed = true;
        SceneManager.LoadScene(GroundBattleContext.SceneName);
        yield return null;
        while (GroundBattleManager.Instance == null || GroundBattleManager.Instance.Context != context) yield return null;
        GroundBattleManager battle = GroundBattleManager.Instance;
        battle.AutoPilot(GroundBattleRules.Attacker);
        battle.AutoPilot(GroundBattleRules.Defender);
        RTSCameraController rig = FindFirstObjectByType<RTSCameraController>();
        if (rig != null) rig.enabled = false;
        cam = Camera.main;
        Terrain terrain = battle.GroundTerrain;
        report.AppendLine($"{segment.look}: terrain {(terrain != null)} layers {terrain?.terrainData.terrainLayers.Length} trees {terrain?.terrainData.treeInstanceCount} protos {terrain?.terrainData.treePrototypes.Length} details {terrain?.terrainData.detailPrototypes.Length} mat {terrain?.materialTemplate?.shader?.name} liquid {battle.Region.liquid} level {battle.Region.liquidLevel:0.0} hs {battle.Region.heightScale:0.0} weather {battle.Weather}");
        report.AppendLine($"  cam far {cam.farClipPlane} fog {RenderSettings.fogStartDistance:0}-{RenderSettings.fogEndDistance:0} sun {battle.sun?.intensity:0.00}");
        float wait = Time.unscaledTime + 2f;
        while (Time.unscaledTime < wait) yield return null;
        Vector2 zone = battle.ZoneOf(GroundBattleRules.Attacker);
        Vector3 z3 = new Vector3(zone.x, 0f, zone.y);
        (Vector3 at, float range, float height, float yaw, string name)[] views =
        {
            (Vector3.zero, 230f, 80f, 0f, "wide"),
            (z3, 45f, 16f, 30f, "zone"),
            (z3 + Vector3.forward * 60f, 22f, 5f, 160f, "low"),
            (Vector3.zero, 120f, 12f, 90f, "horizon"),
        };
        foreach (var view in views)
        {
            Shot(view.at, view.range, view.height, 3f);
            orbit = view.yaw;
            orbitSpeed = 0f;
            focus = view.at;
            focus.y = GroundBattleManager.GroundHeight(view.at);
            focusSquad = null;
            float settle = Time.unscaledTime + 1.2f;
            while (Time.unscaledTime < settle) yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"{segment.look}_{view.name}.png"));
            yield return null;
        }
        Time.timeScale = 6f;
        float skip = Time.unscaledTime + 8f;
        while (Time.unscaledTime < skip && !Squad.All.Any(q => q != null && q.Alive && q.Engaging != null)) yield return null;
        Time.timeScale = 1f;
        Squad fighting = Squad.All.FirstOrDefault(q => q != null && q.Alive && q.Engaging != null) ?? Squad.All.FirstOrDefault(q => q != null && q.Alive);
        if (fighting != null)
        {
            for (int i = 0; i < 2; i++)
            {
                Shot(fighting.Position, i == 0 ? 18f : 34f, i == 0 ? 6f : 14f, 3f);
                orbitSpeed = 0f;
                focusSquad = fighting;
                float settle = Time.unscaledTime + 1.5f;
                while (Time.unscaledTime < settle) { Direct(battle, -1); yield return null; }
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"{segment.look}_fight{i}.png"));
                yield return null;
            }
        }
    }

    private IEnumerator FxReview(Segment segment)
    {
        GroundBattleContext context = Prepare(segment);
        context.briefed = true;
        SceneManager.LoadScene(GroundBattleContext.SceneName);
        yield return null;
        while (GroundBattleManager.Instance == null || GroundBattleManager.Instance.Context != context) yield return null;
        GroundBattleManager battle = GroundBattleManager.Instance;
        battle.AutoPilot(GroundBattleRules.Attacker);
        battle.AutoPilot(GroundBattleRules.Defender);
        RTSCameraController rig = FindFirstObjectByType<RTSCameraController>();
        GroundFlora.Biome biome = GroundFlora.Load()?.For(segment.look);
        if (biome != null) report.AppendLine($"{segment.look} tints {string.Join(" ", GroundTerrainBuilder.LayerTints(battle.Palette, biome).Select(c => ColorUtility.ToHtmlStringRGB(c)))} soilLow {ColorUtility.ToHtmlStringRGB(battle.Palette.soilLow)} leaves {ColorUtility.ToHtmlStringRGB(biome.leaves)} sun {battle.sun?.intensity:0.00} amb {ColorUtility.ToHtmlStringRGB(RenderSettings.ambientSkyColor)}");
        float wait = Time.unscaledTime + 2f;
        while (Time.unscaledTime < wait) yield return null;
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"{segment.look}_hud_start.png"));
        if (rig != null) rig.enabled = false;
        cam = Camera.main;

        Time.timeScale = 6f;
        float skip = Time.unscaledTime + 10f;
        while (Time.unscaledTime < skip && !Squad.All.Any(q => q != null && q.Alive && q.Engaging != null)) yield return null;
        Time.timeScale = 1f;

        Squad gunner = Squad.All.FirstOrDefault(q => q != null && q.Alive);
        if (gunner != null)
        {
            Vector3 gun = gunner.Position + Vector3.up * 2f;
            Vector3 aim = gunner.Position + gunner.transform.forward * 45f;
            aim.y = GroundBattleManager.GroundHeight(aim);
            StartCoroutine(Volley(gun, aim));
            yield return Burst($"{segment.look}_artillery", (gun + aim) * 0.5f, 50f, 16f, 6f, 0.2f, null);
        }

        foreach (int team in new[] { GroundBattleRules.Attacker, GroundBattleRules.Defender })
        {
            Squad vehicle = Squad.All.FirstOrDefault(q => q != null && q.Alive && q.side == team && q.type.Vehicle);
            if (vehicle != null) yield return Burst($"{segment.look}_vehicle{team}", vehicle.Position, 16f, 6f, 0.01f, 1f, null);
        }

        int side = battle.PlayerSide < 0 ? GroundBattleRules.Attacker : battle.PlayerSide;
        foreach (GroundStrike strike in new[] { GroundStrike.Lance, GroundStrike.BombingRun, GroundStrike.Bombardment })
        {
            Squad target = Cluster(GroundBattleRules.Enemy(side), out _);
            Vector3 at = target != null ? target.Position : Vector3.zero;
            Vector2 zone = battle.ZoneOf(side);
            Vector3 dir = at - new Vector3(zone.x, at.y, zone.y);
            dir.y = 0f;
            dir = dir.sqrMagnitude > 1f ? dir.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            Vector3 from = strike == GroundStrike.BombingRun ? at - right * GroundBattleRules.BombingRunLength * 0.5f : at;
            Vector3 to = strike == GroundStrike.BombingRun ? at + right * GroundBattleRules.BombingRunLength * 0.5f : at;
            System.Action call = () =>
            {
                typeof(GroundBattleManager).GetField("strikeReadyAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(battle, new float[2, 3]);
                battle.CallStrike(side, strike, from, to);
            };
            float range = strike == GroundStrike.Lance ? 55f : 80f;
            yield return Burst($"{segment.look}_{strike}", at, range, range * 0.4f, strike == GroundStrike.Bombardment ? 9f : 7f, 0.2f, call);
            yield return Burst($"{segment.look}_{strike}_low", at, 30f, 4f, 0.01f, 1f, null);
        }

        if (rig != null) rig.enabled = true;
        cam = null;
        Squad mine = Squad.All.FirstOrDefault(q => q != null && q.Alive && q.side == side);
        if (mine != null) Select(mine, side);
        float hud = Time.unscaledTime + 1f;
        while (Time.unscaledTime < hud) yield return null;
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"{segment.look}_hud_fight.png"));
        yield return null;
    }

    private IEnumerator Volley(Vector3 gun, Vector3 aim)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector3 impact = aim + new Vector3(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
            impact.y = GroundBattleManager.GroundHeight(impact);
            float flight = Mathf.Clamp(Vector3.Distance(gun, impact) / 45f, 0.7f, 2f);
            GroundFx.Instance.Muzzle(gun, impact - gun, 1.6f);
            GroundFx.Instance.Shell(gun, impact, flight);
            StartCoroutine(Land(impact, flight));
            yield return new WaitForSeconds(0.7f);
        }

        IEnumerator Land(Vector3 at, float delay)
        {
            yield return new WaitForSeconds(delay);
            GroundFx.Instance.ShellImpact(at, 4.2f);
        }
    }

    private IEnumerator Burst(string name, Vector3 at, float range, float height, float seconds, float every, System.Action begin)
    {
        Shot(at, range, height, seconds + 1f);
        orbit = 35f;
        orbitSpeed = 0f;
        focusSquad = null;
        focus = at;
        focus.y = GroundBattleManager.GroundHeight(at);
        focusPoint = focus;
        yield return null;
        begin?.Invoke();
        float end = Time.unscaledTime + seconds;
        int index = 0;
        while (Time.unscaledTime < end)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outputDir, $"{name}_{index++:D2}.png"));
            float next = Time.unscaledTime + every;
            while (Time.unscaledTime < next) yield return null;
        }
    }

    private GroundBattleContext Prepare(Segment segment)
    {
        Faction attacker = segment.humansAttack ? humans : avanti;
        Faction defender = segment.humansAttack ? avanti : humans;
        GroundBattleContext context = GroundBattleContext.Ensure();
        context.Clear();
        context.hasPendingBattle = true;
        context.mission = segment.mission;
        context.capitalRegion = segment.capital;
        context.region = segment.capital ? 0 : 2;
        context.regionName = segment.capital ? "Capital" : "Highlands";
        context.buildings = segment.buildings;
        context.attacker = attacker;
        context.defender = segment.mission == GroundMission.Purge ? null : defender;
        context.player = segment.playerDefends ? defender : attacker;
        context.autoBattle = false;
        context.briefed = !segment.briefing;
        context.landingZone = 0;
        context.returnScene = "";
        context.lastStand = segment.lastStand;
        context.attackerOrbitalSupport = true;
        context.defenderOrbitalSupport = false;
        context.spaceport[0] = true;
        context.supplied[0] = true;
        context.supplied[1] = !segment.lastStand;
        context.captives = segment.mission == GroundMission.Rescue ? 0.6f : 0f;
        context.attackerModifier = 1f;
        context.defenderModifier = segment.capital ? GroundWar.CapitalFortification : GroundWar.SectorFortification;

        GroundMap map = ScriptableObject.CreateInstance<GroundMap>();
        string mapName = $"Showcase {segment.look}";
        GroundMapGenerator.Fill(map, mapName, PlanetArchetypes.Create(segment.look, 7100 + (int)segment.look * 13));
        context.map = map;
        RegionMap region = map.Region(context.region);
        context.planetName = mapName;
        for (int i = 0; i < 4000; i++)
        {
            string candidate = $"{mapName} {i}";
            if (GroundEnvironment.PickWeather(segment.look, region.seed + candidate.GetHashCode()) != segment.weather) continue;
            context.planetName = candidate;
            break;
        }

        AddUnits(context.attackerUnits, attacker, segment.attackers, true);
        if (segment.mission == GroundMission.Purge)
        {
            RegimentType partisans = GroundRoster.Partisans ?? GroundRoster.Militia(null);
            for (int i = 0; i < 5 && partisans != null; i++) context.defenderUnits.Add(new GroundUnitToken { type = partisans, armyName = $"Resistance Cell {i + 1}", strength = 0.8f, result = 0.8f });
        }
        else AddUnits(context.defenderUnits, defender, segment.defenders, false);
        GroundBattleContext.MarkReserves(context.attackerUnits, GroundBattleRules.InitialWave + 1);
        GroundBattleContext.MarkReserves(context.defenderUnits, GroundBattleRules.InitialWave + 2);
        return context;
    }

    private static void AddUnits(List<GroundUnitToken> units, Faction faction, int count, bool hero)
    {
        List<RegimentType> types = GroundRoster.Trainable(faction).Where(t => !t.commander && !t.militia).ToList();
        if (types.Count == 0) types = GroundRoster.All.Where(r => !r.militia && !r.commander).ToList();
        for (int i = 0; i < count && types.Count > 0; i++)
        {
            GroundUnitToken token = GroundUnitToken.From(ArmyEntry.New(types[i % types.Count], 1f));
            if (i == 1) token.xp = 400;
            if (i == 2) token.xp = 150;
            units.Add(token);
        }
        GroundHeroDefinition leader = hero && faction != null ? GroundHeroes.All.FirstOrDefault(h => h.avanti == faction.IsAvanti) : null;
        if (leader != null && units.Count > 0) units[0].hero = leader.id;
    }

    private void TryStrike(GroundBattleManager battle, int side)
    {
        if (Time.unscaledTime < nextStrikeAt) return;
        foreach (GroundStrike strike in new[] { GroundStrike.Lance, GroundStrike.BombingRun, GroundStrike.Bombardment })
        {
            if (!battle.StrikeReady(side, strike)) continue;
            Squad target = Cluster(GroundBattleRules.Enemy(side), out int crowd);
            if (target == null || crowd < 1) return;
            Vector3 at = target.Position;
            Vector2 zone = battle.ZoneOf(side);
            Vector3 dir = at - new Vector3(zone.x, at.y, zone.y);
            dir.y = 0f;
            dir = dir.sqrMagnitude > 1f ? dir.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            Vector3 from = strike == GroundStrike.BombingRun ? at - right * GroundBattleRules.BombingRunLength * 0.5f : at;
            Vector3 to = strike == GroundStrike.BombingRun ? at + right * GroundBattleRules.BombingRunLength * 0.5f : at;
            battle.CallStrike(side, strike, from, to);
            string label = strike == GroundStrike.Lance ? "Orbital strike: laser barrage from the fleet" : strike == GroundStrike.BombingRun ? "Bombing run: a line strike, any direction" : "Orbital bombardment: a circle strike";
            captions.Add((videoTime, videoTime + 4f, label, false));
            Shot(at, strike == GroundStrike.Bombardment ? 75f : 60f, strike == GroundStrike.Bombardment ? 34f : 24f, strike == GroundStrike.Bombardment ? 10f : 8f);
            focusSquad = null;
            holdUntil = shotEndsAt;
            nextStrikeAt = Time.unscaledTime + 12f;
            return;
        }
    }

    private static Squad Cluster(int side, out int crowd)
    {
        Squad best = null;
        crowd = 0;
        List<Squad> squads = Squad.All.Where(s => s != null && s.Alive && s.side == side).ToList();
        foreach (Squad squad in squads)
        {
            int near = squads.Count(o => Vector3.Distance(o.Position, squad.Position) < 16f);
            if (near > crowd) { crowd = near; best = squad; }
        }
        return best;
    }

    private void Direct(GroundBattleManager battle, int playerSide)
    {
        if (Time.unscaledTime >= shotEndsAt && Time.unscaledTime >= holdUntil) PickShot(battle, playerSide);
        Vector3 target = focusSquad != null && focusSquad.Alive ? focusSquad.Position : focusPoint;
        if (focusSquad != null && focusSquad.Alive && focusSquad.Engaging != null && focusSquad.Engaging.Alive && GroundBattleRules.FlatDistance(focusSquad.Engaging.Position, target) < 70f)
            target = Vector3.Lerp(target, focusSquad.Engaging.Position, 0.4f);
        focus = Vector3.SmoothDamp(focus, target, ref focusVelocity, 1.1f, Mathf.Infinity, Time.unscaledDeltaTime);
        orbit += orbitSpeed * Time.unscaledDeltaTime;
    }

    private void LateUpdate()
    {
        if (cam == null || GroundBattleManager.Instance == null) return;
        Vector3 offset = Quaternion.Euler(0f, orbit, 0f) * new Vector3(0f, 0f, -distance);
        Vector3 position = focus + offset + Vector3.up * lift;
        float ground = Mathf.Max(GroundBattleManager.GroundHeight(position), GroundBattleManager.GroundHeight(Vector3.Lerp(position, focus, 0.5f)) + 1.5f);
        position.y = Mathf.Max(position.y, ground + 3.5f);
        Vector3 look = focus + Vector3.up * 2f;
        float clear = Vector3.Distance(look, position);
        foreach (RaycastHit hit in Physics.SphereCastAll(look, 0.6f, position - look, clear, ~LayerMask.GetMask("UI", "Ignore Raycast"), QueryTriggerInteraction.Ignore))
            if (!(hit.collider is TerrainCollider) && hit.distance > 0f && hit.distance < clear) clear = hit.distance;
        float canopy = TreeBlock(look, position, ref clear);
        if (clear < 8f && canopy > 0f) position.y = Mathf.Max(position.y, canopy + 2.5f);
        else if (clear < Vector3.Distance(look, position) - 0.01f)
            position = look + (position - look).normalized * Mathf.Max(4f, clear - 0.5f) + Vector3.up * 2f;
        int solid = ~LayerMask.GetMask("UI", "Ignore Raycast");
        for (int step = 0; step < 12; step++)
        {
            if (!Physics.OverlapSphere(position, 1.5f, solid, QueryTriggerInteraction.Ignore).Any(c => !(c is TerrainCollider))) break;
            position.y += 3f;
        }
        cam.transform.position = position;
        cam.transform.rotation = Quaternion.LookRotation(focus + Vector3.up * Mathf.Lerp(2f, 6f, Mathf.InverseLerp(20f, 120f, distance)) - position);
    }

    private Terrain treeSource;
    private Vector4[] treeSpots = new Vector4[0];
    private float[] treeHeights = new float[0];

    private float TreeBlock(Vector3 from, Vector3 to, ref float clear)
    {
        Terrain terrain = GroundBattleManager.Instance.GroundTerrain;
        if (terrain == null) return 0f;
        if (terrain != treeSource)
        {
            treeSource = terrain;
            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.GetPosition();
            TreeInstance[] trees = data.treeInstances;
            treeSpots = trees.Select(t =>
            {
                Vector3 at = origin + Vector3.Scale(t.position, data.size);
                return new Vector4(at.x, at.y, at.z, t.widthScale);
            }).ToArray();
            treeHeights = trees.Select(t => t.heightScale).ToArray();
        }
        Vector2 a = new Vector2(from.x, from.z), b = new Vector2(to.x, to.z);
        Vector2 ab = b - a;
        float length = ab.magnitude;
        if (length < 0.01f) return 0f;
        float full = Vector3.Distance(from, to);
        float canopy = 0f;
        for (int i = 0; i < treeSpots.Length; i++)
        {
            Vector4 tree = treeSpots[i];
            Vector2 p = new Vector2(tree.x, tree.z);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / (length * length));
            float radius = 3.2f * tree.w + 0.8f;
            if ((a + ab * t - p).sqrMagnitude > radius * radius) continue;
            float top = tree.y + 13f * treeHeights[i];
            float y = Mathf.Lerp(from.y, to.y, t);
            if (y > top) continue;
            clear = Mathf.Min(clear, Mathf.Max(0f, t * full - radius));
            canopy = Mathf.Max(canopy, top);
        }
        return canopy;
    }

    private void Shot(Vector3 at, float range, float height, float seconds)
    {
        focusPoint = at;
        focus = at;
        focusVelocity = Vector3.zero;
        distance = range;
        lift = height;
        orbit = Random.Range(0f, 360f);
        orbitSpeed = Random.Range(-7f, 7f);
        shotEndsAt = Time.unscaledTime + seconds;
    }

    private void PickShot(GroundBattleManager battle, int playerSide)
    {
        Squad pick = null;
        float bestScore = float.MinValue;
        foreach (Squad squad in Squad.All)
        {
            if (squad == null || !squad.Alive || squad.Garrisoned) continue;
            int enemies = Squad.All.Count(o => o != null && o.Alive && o.side != squad.side && Vector3.Distance(o.Position, squad.Position) < 45f);
            int friends = Squad.All.Count(o => o != null && o.Alive && o.side == squad.side && Vector3.Distance(o.Position, squad.Position) < 30f);
            float score = Mathf.Min(enemies, 8) * 2f + Mathf.Min(friends, 6) * 0.6f + (squad.Engaging != null ? 4f : -4f);
            if (squad.Role == GroundRole.Armor) score += 1.5f;
            if (squad.Garrisoned) score -= 6f;
            else if (squad.entrenched) score += 2f;
            if (squad.Pinned || squad.Broken) score += 1.5f;
            if (squad.IsHero) score += 2f;
            if (squad.cargo != null && squad.cargo.occupants.Count > 0) score += 2f;
            if (squad.side == playerSide) score += 0.5f;
            if (lastShown.TryGetValue(squad, out float when)) score -= Mathf.Max(0f, 8f - (Time.unscaledTime - when) * 0.4f);
            score += Random.Range(0f, 1.5f);
            if (score > bestScore) { bestScore = score; pick = squad; }
        }
        if (pick == null) return;
        lastShown[pick] = Time.unscaledTime;
        shotStyle = (shotStyle + 1) % 3;
        float range = shotStyle == 0 ? 32f : shotStyle == 1 ? 50f : 22f;
        float height = shotStyle == 0 ? 13f : shotStyle == 1 ? 22f : 9f;
        Shot(pick.Position, range, height, Random.Range(5f, 7f));
        focusSquad = pick;
        Select(pick, playerSide);
        string note = Note(pick);
        if (note != null && notesShown.Add(note.Split(':')[0])) captions.Add((videoTime + 0.3f, videoTime + 4f, note, false));
    }

    private static string Note(Squad squad)
    {
        if (squad.IsHero) return $"Ground hero: {squad.hero.title} {squad.hero.name}";
        if (squad.cargo != null && squad.cargo.occupants.Count > 0) return "Transport carrying a squad";
        if (squad.Garrisoned) return squad.garrison.IsVehicle ? null : "Squad garrisoned in a building: heavy cover";
        if (squad.entrenched) return "Entrenched";
        if (squad.Broken) return "Morale broken";
        if (squad.Pinned) return "Pinned by suppressing fire";
        if (squad.Rank >= GroundRank.Veteran) return $"{squad.Rank} squad: veterancy carries back to the regiment";
        return null;
    }

    private static void Select(Squad pick, int playerSide)
    {
        GroundSelection selection = GroundSelection.Instance;
        if (selection == null) return;
        foreach (Squad squad in selection.selected) if (squad != null) squad.SetSelected(false);
        selection.selected.Clear();
        if (pick.side != playerSide) return;
        selection.selected.Add(pick);
        pick.SetSelected(true);
    }

    private IEnumerator CaptureLoop()
    {
        WaitForEndOfFrame end = new WaitForEndOfFrame();
        while (true)
        {
            yield return end;
            if (!recording) continue;
            double now = videoTime;
            if (now - lastCapture < FrameInterval * 0.9) continue;
            encoding.RemoveAll(t => t.IsCompleted);
            if (encoding.Count + pendingReadbacks >= MaxEncoding) continue;
            if (Screen.width != capture.width || Screen.height != capture.height) continue;
            lastCapture = now;
            ScreenCapture.CaptureScreenshotIntoRenderTexture(capture);
            int index = frameIndex++;
            pendingReadbacks++;
            AsyncGPUReadback.Request(capture, 0, TextureFormat.RGBA32, request => Encode(request, index, now));
        }
    }

    private void Encode(AsyncGPUReadbackRequest request, int index, double stamp)
    {
        pendingReadbacks--;
        if (request.hasError) return;
        byte[] pixels;
        lock (buffers) pixels = buffers.Count > 0 ? buffers.Pop() : new byte[capture.width * capture.height * 4];
        request.GetData<byte>().CopyTo(pixels);
        int w = capture.width, h = capture.height;
        string path = Path.Combine(outputDir, "frames", $"f{index:D5}.jpg");
        frameLog.AppendLine($"{index}	{stamp:0.000}");
        encoding.Add(System.Threading.Tasks.Task.Run(() =>
        {
            byte[] jpg = ImageConversion.EncodeArrayToJPG(pixels, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, (uint)w, (uint)h, 0, 88);
            File.WriteAllBytes(path, jpg);
            lock (buffers) buffers.Push(pixels);
        }));
    }

    private void WriteCaptions(double from, double until)
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine($"{from:0.000}	{until:0.000}	R	range");
        foreach ((double start, double end, string line, bool title) in captions)
            text.AppendLine($"{start:0.00}\t{end:0.00}\t{(title ? "T" : "S")}\t{line}");
        File.WriteAllText(Path.Combine(outputDir, "captions.tsv"), text.ToString());
    }
}
