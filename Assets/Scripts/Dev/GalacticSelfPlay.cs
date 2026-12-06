using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GalacticSelfPlay : MonoBehaviour
{
    public bool teacher;
    public float galacticSeconds;
    public float speed = 20f;
    public int seed;
    public string devModel;

    [System.Serializable]
    private class GalacticStat
    {
        public int model;
        public bool teacher;
        public int seed;
        public float galactic_seconds;
        public float wall_seconds;
        public float ga_value_share;
        public float best_rival_share;
        public string result;
        public int moves;
        public int captures;
    }

    private int captures;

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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootFromCommandLine()
    {
        if (Application.isEditor || !HasFlag("-galacticSelfPlay")) return;
        Application.runInBackground = true;
        Application.targetFrameRate = -1;
        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
        Create();
    }

    public static GalacticSelfPlay Create()
    {
        GalacticSelfPlay sim = new GameObject("GalacticSelfPlay").AddComponent<GalacticSelfPlay>();
        DontDestroyOnLoad(sim.gameObject);
        sim.teacher = HasFlag("-teacher");
        sim.devModel = Argument("-gaDevModel", "");
        sim.seed = int.TryParse(Argument("-galSeed", ""), out int s) ? s : System.Environment.TickCount;
        System.Random roll = new System.Random(sim.seed);
        sim.galacticSeconds = float.TryParse(Argument("-galSeconds", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float g)
            ? g : 1800f + (float)roll.NextDouble() * 600f;
        if (float.TryParse(Argument("-galSpeed", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) sim.speed = v;
        return sim;
    }

    private IEnumerator Start()
    {
        Random.InitState(seed);
        float wallStarted = Time.realtimeSinceStartup;

        if (!teacher)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!string.IsNullOrEmpty(devModel)) GrandAdmiral.UseUnsignedDevModel(devModel);
            else yield return GrandAdmiralService.SelfPlayModel();
#else
            yield return GrandAdmiralService.SelfPlayModel();
#endif
            if (GrandAdmiral.Model?.Galactic == null)
            {
                Debug.Log("GALSELF no galactic network yet: playing as the Admiral teacher");
                teacher = true;
            }
        }

        Difficulty.Current = teacher ? DifficultyLevel.Admiral : DifficultyLevel.GrandAdmiral;
        FactionBrain.TeacherMode = teacher;
        FactionBrain.StrategistSelfPlay = !teacher;

        if (SceneManager.GetActiveScene().name != "GalacticMap")
        {
            SceneManager.LoadScene("GalacticMap");
            yield return null;
        }
        foreach (Faction faction in Resources.FindObjectsOfTypeAll<Faction>())
        {
            if (faction.isPlayerFaction) faction.isPlayerFaction = false;
        }

        AutoResolver.RetreatsEnabled = true;
        GroundWar.PromptPlayer = false;
        GroundWar.FightLive = null;
        GalacticEvents.PlanetCaptured += OnCapture;

        while (GalacticMapManager.Instance == null || AIDirector.Instance == null) yield return null;
        yield return null;
        GameSpeed.SetSpeed(speed);
        float started = AIDirector.Instance.GalacticTime;
        float nextLog = started + 300f;

        while (AIDirector.Instance != null && AIDirector.Instance.GalacticTime - started < galacticSeconds)
        {
            if (BattlePrompt.IsOpen && BattlePrompt.Instance != null) BattlePrompt.Instance.AutoResolve();
            if (BattleReportPanel.IsOpen && BattleReportPanel.Instance != null) BattleReportPanel.Instance.Continue();
            if (GameSpeed.Suspended) GameSpeed.SetSuspended(false);
            if (AIDirector.Instance.GalacticTime >= nextLog)
            {
                nextLog += 300f;
                Debug.Log($"GALSELF t={AIDirector.Instance.GalacticTime - started:F0}s {Shares()}");
            }
            if (Decided()) break;
            yield return null;
        }

        GameSpeed.Reset();
        List<FactionBrain> learners = AIDirector.Instance != null
            ? AIDirector.Instance.brains.Where(b => b.faction.CanBeGrandAdmiral && b.Mode != FactionBrain.StrategistMode.Off).ToList()
            : new List<FactionBrain>();
        foreach (FactionBrain brain in learners) brain.EndStrategistRecording();

        float gaShare = learners.Count > 0 ? learners.Sum(b => b.ValueShare) : 0f;
        float rivalShare = AIDirector.Instance != null
            ? AIDirector.Instance.brains.Where(b => !learners.Contains(b)).Select(b => b.ValueShare).DefaultIfEmpty(0f).Max()
            : 0f;
        string result = Mathf.Abs(gaShare - rivalShare) < 0.02f ? "draw" : gaShare > rivalShare ? "win" : "loss";
        int version = GrandAdmiral.Model != null ? GrandAdmiral.Model.Version : 0;
        Debug.Log("GALSTAT " + JsonUtility.ToJson(new GalacticStat
        {
            model = version,
            teacher = teacher,
            seed = seed,
            galactic_seconds = AIDirector.Instance != null ? AIDirector.Instance.GalacticTime - started : 0f,
            wall_seconds = Time.realtimeSinceStartup - wallStarted,
            ga_value_share = gaShare,
            best_rival_share = rivalShare,
            result = result,
            moves = learners.Sum(b => b.MovesOrdered),
            captures = captures
        }));

        if (!teacher && version > 0 && learners.Count > 0)
            yield return GrandAdmiralService.ReportArena(version, "galactic", 1, result == "win" ? 1 : 0, result == "draw" ? 1 : 0);
        yield return GrandAdmiralService.WaitForUploads(300f);
        Quit(0);
    }

    private string Shares()
    {
        if (AIDirector.Instance == null) return "";
        return string.Join("  ", AIDirector.Instance.brains.Select(b => $"{b.faction.name} {b.ValueShare:P0}{(b.Mode == FactionBrain.StrategistMode.Strategist ? "*" : "")}"));
    }

    private static bool Decided()
    {
        if (AIDirector.Instance == null) return false;
        return AIDirector.Instance.brains.Any(b => b.ValueShare >= 0.999f);
    }

    private void OnCapture(Planet planet, Faction from, Faction to) => captures++;

    private void OnDestroy()
    {
        GalacticEvents.PlanetCaptured -= OnCapture;
        FactionBrain.TeacherMode = false;
        FactionBrain.StrategistSelfPlay = false;
    }

    private static void Quit(int code)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(code);
#else
        Application.Quit(code);
#endif
    }
}
