using UnityEngine;
using UnityEngine.SceneManagement;

public static class GroundBattleLauncher
{
    public static bool CanLaunch(Planet planet, Sector sector, Faction attacker, out string reason) =>
        CanLaunch(planet, sector, attacker, GroundMission.Assault, out reason);

    public static bool CanLaunch(Planet planet, Sector sector, Faction attacker, GroundMission mission, out string reason)
    {
        if (!GroundMissions.Available(planet, sector, attacker, mission, out reason)) return false;
        if (!Application.CanStreamedLevelBeLoaded(GroundBattleContext.SceneName))
        {
            reason = "The ground battle scene is not in the build.";
            return false;
        }
        if (mission == GroundMission.Assault && !sector.Defended)
        {
            reason = "Undefended - auto-resolve to walk in.";
            return false;
        }
        return true;
    }

    public static bool Launch(Planet planet, Sector sector, Faction attacker, Faction player, GroundMission mission = GroundMission.Assault, int targetSlot = -1)
    {
        if (!GroundMissions.Available(planet, sector, attacker, mission, out _) || !Application.CanStreamedLevelBeLoaded(GroundBattleContext.SceneName)) return false;
        GalacticState.Instance?.CaptureFromScene();
        GroundBattleContext.Ensure().Begin(planet, sector, attacker, player, mission, targetSlot);
        SceneManager.LoadScene(GroundBattleContext.SceneName);
        return true;
    }
}
