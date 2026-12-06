using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GroundBattleSmokeTest : MonoBehaviour
{
    public float speed = 8f;
    public float realSecondsPerBattle = 180f;
    public string reportPath;
    public string shotFolder;
    public Faction attacker;
    public Faction defender;

    private static readonly (int kind, PlanetArchetype look)[] Cases =
    {
        (1, PlanetArchetype.Terran),
        (2, PlanetArchetype.Desert),
        (3, PlanetArchetype.Tundra),
        (4, PlanetArchetype.Volcanic),
        (1, PlanetArchetype.Ocean),
        (0, PlanetArchetype.Jungle),
    };

    private readonly StringBuilder report = new StringBuilder();
    private int failures;

    private void Awake() => DontDestroyOnLoad(gameObject);

    private IEnumerator Start()
    {
        Application.runInBackground = true;
        report.AppendLine("Ground battle smoke test");
        for (int i = 0; i < Cases.Length; i++)
        {
            yield return Run(i, Cases[i].kind, Cases[i].look);
        }
        yield return ApplyBackTest();
        report.AppendLine(failures == 0 ? "PASS" : $"FAIL ({failures})");
        Write();
        Debug.Log(report.ToString());
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#endif
    }

    private GroundBattleContext Prepare(int kind, PlanetArchetype look, int seed)
    {
        GroundBattleContext context = GroundBattleContext.Ensure();
        context.Clear();
        context.hasPendingBattle = true;
        context.planetName = $"Smoke {look}";
        context.region = kind;
        context.regionName = $"Region {kind + 1}";
        context.capitalRegion = kind == 0;
        context.buildings = new[] { GroundBuildingKind.Barracks, GroundBuildingKind.DefenseBattery, GroundBuildingKind.MunitionsPlant };
        context.attacker = attacker;
        context.defender = defender;
        context.autoBattle = true;
        context.returnScene = "";
        GroundMap map = ScriptableObject.CreateInstance<GroundMap>();
        GroundMapGenerator.Fill(map, context.planetName, PlanetArchetypes.Create(look, seed));
        context.map = map;
        context.attackerOrbitalSupport = true;
        context.defenderModifier = kind == 0 ? GroundWar.CapitalFortification : GroundWar.SectorFortification;
        AddUnits(context.attackerUnits, attacker, 5);
        AddUnits(context.defenderUnits, defender, 4);
        GroundBattleContext.MarkReserves(context.attackerUnits, GroundBattleRules.InitialWave);
        GroundBattleContext.MarkReserves(context.defenderUnits, GroundBattleRules.InitialWave + 1);
        return context;
    }

    private static void AddUnits(List<GroundUnitToken> units, Faction faction, int count)
    {
        List<RegimentType> types = GroundRoster.Trainable(faction);
        if (types.Count == 0) types = GroundRoster.All.Where(r => !r.militia).ToList();
        for (int i = 0; i < count && types.Count > 0; i++) units.Add(GroundUnitToken.From(ArmyEntry.New(types[i % types.Count], 1f)));
    }

    private IEnumerator Run(int index, int kind, PlanetArchetype look)
    {
        GroundBattleContext context = Prepare(kind, look, 1000 + index * 37);
        SceneManager.LoadScene(GroundBattleContext.SceneName);
        yield return null;
        yield return null;

        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle == null)
        {
            Fail($"{kind}/{look}: no GroundBattleManager after load");
            yield break;
        }

        int squads = Squad.All.Count;
        int points = StrategicPoint.All.Count;
        int objectives = ObjectiveStructure.All.Count;
        int props = CoverProp.All.Count;
        bool onMesh = Squad.All.All(s => s.GetComponent<UnityEngine.AI.NavMeshAgent>().isOnNavMesh);
        yield return new WaitForSecondsRealtime(1f);
        Shoot($"{index}_{kind}_{look}_start");

        GameSpeed.SetSpeed(speed);
        float until = Time.realtimeSinceStartup + realSecondsPerBattle;
        bool shotMid = false;
        while (!battle.Over && Time.realtimeSinceStartup < until)
        {
            if (!shotMid && battle.Elapsed > 60f)
            {
                shotMid = true;
                Shoot($"{index}_{kind}_{look}_fight");
            }
            yield return null;
        }

        string line = $"{kind,-15} {look,-9} squads {squads,2} points {points} objectives {objectives} props {props,3} navmesh {(onMesh ? "ok" : "OFF")} " +
                      $"elapsed {battle.Elapsed,6:0}s over {battle.Over} winner {(battle.Over ? (battle.AttackerWon ? "attacker" : "defender") : "-")} " +
                      $"atk {string.Join(",", context.attackerUnits.Select(u => u.result.ToString("0.00")))} def {string.Join(",", context.defenderUnits.Select(u => u.result.ToString("0.00")))}";
        report.AppendLine(line);
        if (squads == 0 || points == 0 || (objectives == 0) || !onMesh) Fail($"{kind}/{look}: setup incomplete");
        if (!battle.Over) Fail($"{kind}/{look}: no result within {realSecondsPerBattle}s real time (sim {battle.Elapsed:0}s)");
        else if (!context.finished) Fail($"{kind}/{look}: context not finished");
        GameSpeed.Reset();
    }

    private IEnumerator ApplyBackTest()
    {
        GameObject host = new GameObject("SmokePlanet");
        host.SetActive(false);
        Planet planet = host.AddComponent<Planet>();
        planet.planetName = "Smoke Apply";
        planet.owner = defender;
        host.SetActive(true);
        yield return null;

        planet.Sectors = new List<Sector>
        {
            new Sector { index = 0, name = "Capital", capital = true, owner = defender, troops = new List<ArmyEntry> { ArmyEntry.New(GroundRoster.Militia(defender), 1f) } },
            new Sector { index = 1, name = "West", owner = attacker, troops = new List<ArmyEntry>() },
            new Sector { index = 2, name = "East", owner = defender, troops = new List<ArmyEntry> { ArmyEntry.New(GroundRoster.Militia(defender), 1f) } },
        };
        RegimentType line = GroundRoster.Trainable(attacker).FirstOrDefault();
        planet.Sectors[1].troops.Add(ArmyEntry.New(line, 1f));
        planet.Sectors[1].troops.Add(ArmyEntry.New(line, 1f));
        planet.Sectors[1].troops.Add(ArmyEntry.New(line, 1f));

        Sector target = planet.Sectors[2];
        GroundBattleContext context = GroundBattleContext.Ensure();
        context.Begin(planet, target, attacker, null);
        int committed = context.attackerUnits.Count;
        foreach (GroundUnitToken token in context.attackerUnits) token.result = 0.6f;
        foreach (GroundUnitToken token in context.defenderUnits) token.result = 0f;
        context.Finish(true, false);
        GroundBattleReport result = GroundWar.ApplyGroundBattle(context);

        bool ok = result != null && target.owner == attacker && target.troops.Count == committed && target.troops.All(a => Mathf.Approximately(a.strength, 0.6f)) && planet.Sectors[1].troops.Count == 1;
        report.AppendLine($"apply-back: committed {committed}, spaceport owner {(target.owner == attacker ? "attacker" : "defender")}, troops {target.troops.Count}, garrison left {planet.Sectors[1].troops.Count} -> {(ok ? "ok" : "WRONG")}");
        if (!ok) Fail("apply-back did not move survivors into the taken region");
        Destroy(host);
        context.Clear();
    }

    private void Shoot(string name)
    {
        if (string.IsNullOrEmpty(shotFolder)) return;
        Directory.CreateDirectory(shotFolder);
        ScreenCapture.CaptureScreenshot(Path.Combine(shotFolder, name + ".png"));
    }

    private void Fail(string message)
    {
        failures++;
        report.AppendLine("  FAIL: " + message);
    }

    private void Write()
    {
        if (string.IsNullOrEmpty(reportPath)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
        File.WriteAllText(reportPath, report.ToString());
    }
}
