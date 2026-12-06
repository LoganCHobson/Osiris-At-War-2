using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class GroundShowcase
{
    private const float MapSpeed = 8f;
    private const float FastMapSpeed = 14f;
    private float mapRecordUntil;
    private float mapEnteredAt;
    private Faction titans;
    private readonly HashSet<string> foughtOnGround = new HashSet<string>();
    private string fallen;
    private float fallenAt = -1f;
    private float mapScale = 40f;
    private Vector3 mapFocus;
    private Vector3 mapFocusVelocity;
    private float nextMapPick;
    private GalacticFleet mapFleet;
    private Planet mapPlanet;
    private string mapNote;
    private readonly HashSet<string> mapNotes = new HashSet<string>();
    private int spaceBattles, groundBattles;

    private void OnCampaignScene(Scene scene, LoadSceneMode mode)
    {
        foreach (Faction faction in Resources.FindObjectsOfTypeAll<Faction>())
        {
            if (!faction.isPlayerFaction) continue;
            titans = faction;
            faction.isPlayerFaction = false;
            report.AppendLine($"{Clock()} spectating: {faction.factionName} handed to the AI");
        }
        if (titans == null) titans = Resources.FindObjectsOfTypeAll<Faction>().FirstOrDefault(f => f.name.Contains("Titans"));
    }

    private string Clock() => $"[{Time.realtimeSinceStartup:0}s]";

    private bool Involved(Faction faction) => faction != null && faction == titans;

    private bool Major(Faction faction) => faction != null && faction != titans && !faction.isNeutral;

    private IEnumerator Campaign()
    {
        SceneManager.sceneLoaded += OnCampaignScene;
        OnCampaignScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        GroundWar.FightLive = (planet, sector, attacker) => (Involved(attacker) && Major(sector.owner)) || (Involved(sector.owner) && Major(attacker));
        GroundWar.PromptPlayer = false;
        GalacticEvents.PlanetCaptured += OnCampaignCapture;
        GalacticEvents.BattleResolved += OnCampaignBattle;
        GroundWar.AssaultResolved += OnCampaignAssault;

        float limit = float.Parse(Argument("-campaignMinutes", "150"), System.Globalization.CultureInfo.InvariantCulture) * 60f;
        Directory.CreateDirectory(Path.Combine(outputDir, "frames"));
        while (GalacticMapManager.Instance == null) yield return null;
        GroundWar.FightLiveViewer = titans;
        capture = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
        StartCoroutine(CaptureLoop());
        float settle = Time.unscaledTime + 2f;
        while (Time.unscaledTime < settle) yield return null;
        double startedAt = videoTime;
        recording = true;
        captions.Add((videoTime, videoTime + 6f, "THE CAMPAIGN", true));
        captions.Add((videoTime, videoTime + 6f, $"{Name(titans)} invade: every ground battle of the first world they take", false));

        string lastScene = "";
        while (Time.realtimeSinceStartup < limit)
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene != lastScene)
            {
                lastScene = scene;
                report.AppendLine($"{Clock()} scene {scene}");
                File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
                if (scene == "GalacticMap") yield return EnterMap();
                else if (scene == "BattleScene") yield return SpaceBattle();
                else if (scene == GroundBattleContext.SceneName) yield return GroundBattle();
                continue;
            }
            if (scene == "GalacticMap")
            {
                MapTick();
                if (fallenAt > 0f && Time.unscaledTime > fallenAt + 10f) break;
            }
            yield return null;
        }

        double endedAt = videoTime;
        recording = false;
        GameSpeed.Reset();
        while (pendingReadbacks > 0) yield return null;
        System.Threading.Tasks.Task.WaitAll(encoding.ToArray());
        File.WriteAllText(Path.Combine(outputDir, "frames.tsv"), frameLog.ToString());
        report.AppendLine($"{Clock()} done: fallen {fallen ?? "none"} space {spaceBattles} ground {groundBattles} frames {frameIndex}");
        WriteCaptions(startedAt, endedAt);
        File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
        Application.Quit();
    }

    private IEnumerator GroundWarCampaign()
    {
        Directory.CreateDirectory(Path.Combine(outputDir, "frames"));
        while (GalacticMapManager.Instance == null) yield return null;
        yield return null;
        GameSpeed.SetSpeed(0f);
        GroundBattleRules.InitialWave = 36;
        GroundEnvironment.AllowNight = false;
        titans = Resources.FindObjectsOfTypeAll<Faction>().FirstOrDefault(f => f.isPlayerFaction);
        Faction avantiEmpire = Planet.All.Select(p => p.owner).FirstOrDefault(f => f != null && f.name.Contains("AvantiEmpire"));
        PlanetArchetype[] looks = { PlanetArchetype.Terran, PlanetArchetype.Jungle, PlanetArchetype.Desert, PlanetArchetype.Tundra };
        Planet planet = Planet.All.Where(p => p != null && p.owner == avantiEmpire && p.GroundBattlesEnabled && p.Sectors.Count >= 4 && System.Array.IndexOf(looks, p.Appearance.archetype) >= 0)
            .OrderBy(p => System.Array.IndexOf(looks, p.Appearance.archetype)).ThenByDescending(p => p.Sectors.Count).FirstOrDefault();
        if (titans == null || avantiEmpire == null || planet == null)
        {
            report.AppendLine($"no target: titans {titans} avanti {avantiEmpire} planet {planet}");
            File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
            Application.Quit();
            yield break;
        }

        List<RegimentType> titanTypes = GroundRoster.Trainable(titans).Where(t => !t.commander && !t.militia).ToList();
        List<RegimentType> avantiTypes = GroundRoster.Trainable(avantiEmpire).Where(t => !t.commander && !t.militia).ToList();
        Sector beachhead = planet.Sectors.Where(s => !s.capital).OrderBy(s => s.StructureCount).First();
        beachhead.owner = titans;
        beachhead.troops.Clear();
        for (int i = 0; i < 81; i++) beachhead.troops.Add(ArmyEntry.New(titanTypes[i % titanTypes.Count], 1f));
        foreach (Sector sector in planet.Sectors)
        {
            if (sector.owner == titans) continue;
            int wanted = sector.capital ? 45 : 27;
            for (int i = sector.troops.Count; i < wanted; i++) sector.troops.Add(ArmyEntry.New(avantiTypes[(i + sector.index) % avantiTypes.Count], 1f));
        }
        report.AppendLine($"{Clock()} target {planet.planetName} ({planet.Appearance.archetype}) regions {planet.Sectors.Count}: {string.Join(", ", planet.Sectors.Select(s => $"{s.name}{(s.capital ? "*" : "")} {Name(s.owner)} x{s.troops.Count}"))}");
        Faction loser = planet.owner;
        string planetName = planet.planetName;

        capture = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
        StartCoroutine(CaptureLoop());
        PauseRecording();
        double startedAt = videoTime;
        string intro = $"{Name(titans)} invade {planet.planetName}";
        string sub = $"{planet.Sectors.Count} regions held by the {Name(avantiEmpire)}  ·  take them one by one, the capital last";
        bool first = true;

        for (int battleIndex = 0; battleIndex < 12 && planet.owner != titans; battleIndex++)
        {
            Sector target = planet.Sectors.Where(s => s.owner != titans && !s.capital).OrderByDescending(s => s.troops.Count == 0 ? 0 : 1).FirstOrDefault()
                ?? planet.Sectors.FirstOrDefault(s => s.owner != titans);
            if (target == null) break;
            if (!target.Defended)
            {
                GroundWar.Assault(planet, target, titans);
                report.AppendLine($"{Clock()} walked into undefended {target.name}");
                continue;
            }
            if (GroundWar.Gather(planet, target, titans).Count < 27)
            {
                Sector held = planet.Sectors.First(s => s.owner == titans);
                for (int i = 0; i < 45; i++) held.troops.Add(ArmyEntry.New(titanTypes[(i + battleIndex) % titanTypes.Count], 1f));
                captions.Add((videoTime + 6f, videoTime + 11f, "Fresh regiments land from orbit", false));
                report.AppendLine($"{Clock()} reinforced {held.name}");
            }
            report.AppendLine($"{Clock()} launching {target.name}{(target.capital ? " (capital)" : "")}: committed {GroundWar.Gather(planet, target, titans).Count} vs {target.troops.Count}");
            File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
            if (!GroundBattleLauncher.Launch(planet, target, titans, titans))
            {
                report.AppendLine($"{Clock()} launch refused for {target.name}");
                break;
            }
            while (SceneManager.GetActiveScene().name != GroundBattleContext.SceneName) yield return null;
            if (first)
            {
                first = false;
                captions.Add((videoTime + 0.1f, videoTime + 6f, intro.ToUpperInvariant(), true));
                captions.Add((videoTime + 0.1f, videoTime + 6f, sub, false));
            }
            yield return GroundBattle(target.capital ? "FINAL ASSAULT" : $"BATTLE {battleIndex + 1}");
            PauseRecording();
            while (GalacticMapManager.Instance == null) yield return null;
            yield return null;
            yield return null;
            yield return null;
            planet = Planet.All.FirstOrDefault(p => p != null && p.planetName == planetName) ?? planet;
            GameSpeed.SetSpeed(0f);
            if (BattleReportPanel.IsOpen && BattleReportPanel.Instance != null) BattleReportPanel.Instance.Continue();
            report.AppendLine($"{Clock()} after: {string.Join(", ", planet.Sectors.Select(s => $"{s.name} {Name(s.owner)} x{s.troops.Count}"))} owner {Name(planet.owner)}");
        }

        bool won = planet.owner == titans;
        report.AppendLine($"{Clock()} {planet.planetName} {(won ? "falls to the Titans" : "holds")}");
        double endedAt = videoTime;
        recording = false;
        while (pendingReadbacks > 0) yield return null;
        System.Threading.Tasks.Task.WaitAll(encoding.ToArray());
        File.WriteAllText(Path.Combine(outputDir, "frames.tsv"), frameLog.ToString());
        report.AppendLine($"frames {frameIndex}  outcome {(won ? "captured" : "held")}  loser {Name(loser)}");
        WriteCaptions(startedAt, endedAt);
        File.WriteAllText(Path.Combine(outputDir, "report.txt"), report.ToString());
        Application.Quit();
    }

    private static string Name(Faction faction) => faction == null ? "Unknown" : !string.IsNullOrEmpty(faction.factionName) ? faction.factionName : faction.name.Replace("Faction_", "");

    private void OnCampaignCapture(Planet planet, Faction from, Faction to)
    {
        if (planet == null || (!Involved(from) && !Involved(to)) || groundBattles == 0 && Time.unscaledTime - mapEnteredAt < 3f) return;
        report.AppendLine($"{Clock()} captured {planet.planetName}: {Name(from)} -> {Name(to)} groundFought {foughtOnGround.Contains(planet.planetName)}");
        bool fought = foughtOnGround.Contains(planet.planetName) && Major(Involved(from) ? to : from);
        captions.Add((videoTime + 0.5f, videoTime + 6f, fought ? $"{planet.planetName.ToUpperInvariant()} FALLS" : $"{planet.planetName} taken", fought));
        if (fought)
        {
            captions.Add((videoTime + 0.5f, videoTime + 6f, $"{Name(to)} take the world from {Name(from)}", false));
            if (fallen == null)
            {
                fallen = planet.planetName;
                fallenAt = Time.unscaledTime;
                mapPlanet = planet;
                mapFleet = null;
                nextMapPick = float.MaxValue;
            }
        }
    }

    private void OnCampaignBattle(BattleReport battle)
    {
        if (battle == null || (!Involved(battle.attacker) && !Involved(battle.defender))) return;
        report.AppendLine($"{Clock()} space result {battle.planet?.planetName}: {Name(battle.attacker)} vs {Name(battle.defender)} attackerWon {battle.attackerWon} auto {battle.autoResolved}");
    }

    private void OnCampaignAssault(GroundBattleReport battle)
    {
        if (battle == null) return;
        report.AppendLine($"{Clock()} ground result {battle.planet?.planetName} {battle.region}: {Name(battle.attacker)} vs {Name(battle.defender)} attackerWon {battle.attackerWon} captured {battle.planetCaptured}");
    }

    private IEnumerator EnterMap()
    {
        while (GalacticMapManager.Instance == null) yield return null;
        yield return null;
        RTSCameraController rig = RTSCameraController.instance != null ? RTSCameraController.instance : FindFirstObjectByType<RTSCameraController>();
        if (rig != null) rig.enabled = false;
        cam = Camera.main;
        List<Vector3> spots = Planet.All.Where(p => p != null).Select(p => p.transform.position).ToList();
        List<float> nearest = spots.Select(a => spots.Where(b => b != a).Select(b => Vector3.Distance(a, b)).DefaultIfEmpty(40f).Min()).OrderBy(d => d).ToList();
        if (nearest.Count > 0) mapScale = nearest[nearest.Count / 2];
        GameSpeed.SetSpeed(MapSpeed);
        mapEnteredAt = Time.unscaledTime;
        mapRecordUntil = Time.unscaledTime + (groundBattles == 0 ? 8f : 4f);
        nextMapPick = fallenAt > 0f ? float.MaxValue : 0f;
        if (mapPlanet == null) mapPlanet = Planet.All.FirstOrDefault(p => p.owner == titans);
        mapFocus = mapFleet != null ? mapFleet.transform.position : mapPlanet != null ? mapPlanet.transform.position : Vector3.zero;
        report.AppendLine($"{Clock()} map: planets {Planet.All.Count} titans {Planet.All.Count(p => p.owner == titans)} scale {mapScale:0.0} speed {MapSpeed}");

    }

    private void MapTick()
    {
        if (BattleReportPanel.IsOpen && BattleReportPanel.Instance != null) BattleReportPanel.Instance.Continue();
        if (BattlePrompt.IsOpen && BattlePrompt.Instance != null) BattlePrompt.Instance.AutoResolve();
        if (GameSpeed.Suspended) GameSpeed.SetSuspended(false);
        bool showing = Time.unscaledTime < mapRecordUntil || fallenAt > 0f;
        if (showing) ResumeRecording();
        else PauseRecording();
        float speed = showing ? MapSpeed : FastMapSpeed;
        if (GameSpeed.Speed != speed) GameSpeed.SetSpeed(speed);
        if (Time.unscaledTime >= nextMapPick) PickMapShot();
        Vector3 target = mapFleet != null ? mapFleet.transform.position : mapPlanet != null ? mapPlanet.transform.position : mapFocus;
        target.y = 0f;
        mapFocus = Vector3.SmoothDamp(mapFocus, target, ref mapFocusVelocity, 1.2f, Mathf.Infinity, Time.unscaledDeltaTime);
        if (cam == null) return;
        float range = mapScale * 6.5f;
        cam.transform.position = mapFocus + Vector3.up * range * Mathf.Sin(52f * Mathf.Deg2Rad) - Vector3.forward * range * Mathf.Cos(52f * Mathf.Deg2Rad);
        cam.transform.rotation = Quaternion.LookRotation(mapFocus - cam.transform.position);
    }

    private void PickMapShot()
    {
        nextMapPick = Time.unscaledTime + 4f;
        GalacticFleet attack = GalacticFleet.All.Where(f => f != null && f.faction == titans && f.IsTraveling && f.Destination != null && f.Destination.owner != titans)
            .OrderByDescending(f => f.ships.Count).FirstOrDefault();
        GalacticFleet threat = GalacticFleet.All.Where(f => f != null && f.faction != titans && f.IsTraveling && f.Destination != null && f.Destination.owner == titans)
            .OrderByDescending(f => f.ships.Count).FirstOrDefault();
        Planet contested = Planet.All.FirstOrDefault(p => p != null && p.owner != titans && GroundWar.TransportsAt(p, titans) > 0)
            ?? Planet.All.FirstOrDefault(p => p != null && (p.owner == titans || GroundWar.HoldsAnySector(p, titans)) && GroundWar.IsContested(p));
        GalacticFleet biggest = GalacticFleet.All.Where(f => f != null && f.faction == titans).OrderByDescending(f => f.ships.Count).FirstOrDefault();
        mapFleet = contested != null ? null : attack ?? threat ?? biggest;
        mapPlanet = contested ?? (mapFleet == null ? Planet.All.FirstOrDefault(p => p.owner == titans) : null);
        if (contested != null) MapNote($"Siege of {contested.planetName}");
        else if (attack != null) MapNote($"Titan fleet moves on {attack.Destination.planetName}");
        else if (threat != null) MapNote($"{Name(threat.faction)} fleet heading for {threat.Destination.planetName}");
    }

    private void MapNote(string note)
    {
        if (note == mapNote) return;
        mapNote = note;
        if (!mapNotes.Add(note)) return;
        if (!note.StartsWith("Siege")) return;
        mapRecordUntil = Mathf.Max(mapRecordUntil, Time.unscaledTime + 5f);
        ResumeRecording();
        captions.Add((videoTime + 0.2f, videoTime + 4f, note, false));
        report.AppendLine($"{Clock()} map note: {note}");
    }

    private IEnumerator SpaceBattle()
    {
        spaceBattles++;
        GameSpeed.Reset();
        BattleContext context = BattleContext.Instance;
        string planet = context != null ? context.destinationPlanetName : "?";
        string attacker = Name(context?.attackerFaction), defender = Name(context?.defenderFaction);
        report.AppendLine($"{Clock()} space battle {planet}: {attacker} ({context?.attackerRoster?.Count} ships) vs {defender} ({context?.defenderRoster?.Count} ships)");
        CinematicCamera cinematic = null;
        float wait = Time.unscaledTime + 5f;
        while (cinematic == null && Time.unscaledTime < wait)
        {
            cinematic = FindFirstObjectByType<CinematicCamera>();
            yield return null;
        }
        yield return null;
        yield return null;
        if (cinematic != null) cinematic.Enter();
        captions.Add((videoTime, videoTime + 5f, "SPACE BATTLE", true));
        captions.Add((videoTime, videoTime + 5f, $"{planet}  ·  {attacker} attack {defender}", false));
        while (SceneManager.GetActiveScene().name == "BattleScene")
        {
            if (cinematic != null && !CinematicCamera.Active && !GameManager.CombatOver) cinematic.Enter();
            yield return null;
        }
    }

    private IEnumerator GroundBattle(string heading = "GROUND BATTLE")
    {
        groundBattles++;
        GameSpeed.Reset();
        Time.timeScale = 1f;
        while (GroundBattleManager.Instance == null) yield return null;
        yield return null;
        GroundBattleManager battle = GroundBattleManager.Instance;
        GroundBattleContext context = battle.Context;
        if (context != null) foughtOnGround.Add(context.planetName);
        int side = context != null && context.player != null ? (context.player == context.attacker ? GroundBattleRules.Attacker : GroundBattleRules.Defender) : -1;
        report.AppendLine($"{Clock()} ground battle {context?.planetName} {context?.regionName} {context?.mission}: {Name(context?.attacker)} ({context?.attackerUnits.Count}) vs {Name(context?.defender)} ({context?.defenderUnits.Count}) weather {battle.Weather}");
        battle.AutoPilot(GroundBattleRules.Attacker);
        battle.AutoPilot(GroundBattleRules.Defender);
        RTSCameraController rig = FindFirstObjectByType<RTSCameraController>();
        if (rig != null) rig.enabled = false;
        cam = Camera.main;
        lastShown.Clear();
        notesShown.Clear();
        focusSquad = null;
        nextStrikeAt = 0f;
        ResumeRecording();
        captions.Add((videoTime, videoTime + 5f, heading, true));
        captions.Add((videoTime, videoTime + 5f, $"{context?.regionName}{(context != null && context.capitalRegion ? " (capital)" : "")}  ·  {context?.attackerUnits.Count} Titan regiments vs {context?.defenderUnits.Count} Avanti", false));

        if (battle.Briefing) battle.BeginBattle(0);
        battle.AutoPilot(GroundBattleRules.Attacker);
        battle.AutoPilot(GroundBattleRules.Defender);
        if (rig != null) rig.enabled = false;
        Vector2 zone = battle.ZoneOf(GroundBattleRules.Attacker);
        Shot(new Vector3(zone.x, 0f, zone.y), 70f, 32f, 5f);
        orbitSpeed = 6f;
        holdUntil = Time.unscaledTime + 5f;

        float overAt = -1f;
        float lastFighting = Time.unscaledTime;
        while (battle != null && SceneManager.GetActiveScene().name == GroundBattleContext.SceneName)
        {
            if (Squad.All.Any(s => s != null && s.Alive && s.Engaging != null)) lastFighting = Time.unscaledTime;
            else if (!battle.Over && overAt < 0f && Time.unscaledTime - lastFighting > 25f)
            {
                report.AppendLine($"{Clock()} stalled, attackers pull back");
                battle.Retreat();
            }
            if (battle.Over && overAt < 0f)
            {
                overAt = Time.unscaledTime;
                bool titansWon = battle.AttackerWon == (context?.attacker == titans);
                captions.Add((videoTime, videoTime + 4f, battle.AttackerWon ? $"{Name(context?.attacker)} take {context?.regionName}" : $"{Name(context?.defender)} hold {context?.regionName}", false));
                report.AppendLine($"{Clock()} ground over: attackerWon {battle.AttackerWon} titansWon {titansWon} elapsed {battle.Elapsed:0}s");
            }
            if (overAt > 0f && Time.unscaledTime > overAt + 5f)
            {
                battle.ReturnToGalaxy();
                break;
            }
            if (side >= 0 && !battle.Over) TryStrike(battle, side);
            Direct(battle, side);
            yield return null;
        }
        cam = null;
        while (SceneManager.GetActiveScene().name == GroundBattleContext.SceneName) yield return null;
    }
}
