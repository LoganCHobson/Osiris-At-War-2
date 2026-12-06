using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ShowcaseRunner
{
    public static void RunMissiles() => Run<MissileShowcase>();

    public static void RunBattle() => Run<BattleCinematic>();

    public static void RunSiege() => Run<SiegeRecording>();

    public static void RunBuildMenuTour()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        new GameObject("BuildMenuTour").AddComponent<BuildMenuTour>();
        Application.runInBackground = true;
        EditorApplication.EnterPlaymode();
    }

    public static void RunProbeTour()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        new GameObject("ProbeTour").AddComponent<ProbeTour>();
        Application.runInBackground = true;
        EditorApplication.EnterPlaymode();
    }

    private static void Run<T>() where T : MonoBehaviour
    {
        EditorSceneManager.OpenScene("Assets/Scenes/BattleScene.unity", OpenSceneMode.Single);
        new GameObject(typeof(T).Name).AddComponent<T>();
        Application.runInBackground = true;
        EditorApplication.EnterPlaymode();
    }

    public static void BuildCampaignRecording()
    {
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/GalacticMap.unity", "Assets/Scenes/BattleScene.unity", "Assets/Scenes/GroundBattle.unity", "Assets/Scenes/MainMenu.unity" },
            locationPathName = "Builds/CampaignRecording/OsirisCampaign.exe",
            target = BuildTarget.StandaloneWindows64,
            subtarget = (int)StandaloneBuildSubtarget.Player,
            options = BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log($"CampaignRecording build: {report.summary.result} ({report.summary.totalErrors} errors)");
        if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    public static void BuildGroundShowcase()
    {
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/GroundBattle.unity" },
            locationPathName = "Builds/GroundShowcase/OsirisGround.exe",
            target = BuildTarget.StandaloneWindows64,
            subtarget = (int)StandaloneBuildSubtarget.Player,
            options = BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log($"GroundShowcase build: {report.summary.result} ({report.summary.totalErrors} errors)");
        if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
