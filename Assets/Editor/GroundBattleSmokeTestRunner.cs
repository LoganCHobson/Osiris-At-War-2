using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class GroundBattleSmokeTestRunner
{
    [MenuItem("Osiris/Ground War/Run Ground Battle Smoke Test")]
    public static void Run()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/Scenes/GroundBattle.unity", OpenSceneMode.Single);
        GroundBattleManager manager = Object.FindFirstObjectByType<GroundBattleManager>();

        GroundBattleSmokeTest test = new GameObject("GroundBattleSmokeTest").AddComponent<GroundBattleSmokeTest>();
        test.attacker = manager != null ? manager.previewAttacker : null;
        test.defender = manager != null ? manager.previewDefender : null;
        string logs = Path.Combine(Application.dataPath, "..", "Logs");
        test.reportPath = Path.Combine(logs, "GroundBattleSmoke.txt");
        test.shotFolder = System.Environment.GetCommandLineArgs().Contains("-groundShots") ? Path.Combine(logs, "GroundShots") : null;

        Application.runInBackground = true;
        EditorApplication.EnterPlaymode();
    }
}
