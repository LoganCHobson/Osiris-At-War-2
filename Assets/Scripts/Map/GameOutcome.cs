using UnityEngine;
using UnityEngine.SceneManagement;

public class GameOutcome : MonoBehaviour
{
    private const float CheckInterval = 0.5f;

    private static GalacticState victoryShownFor;

    public GameOutcomeView view;

    private Faction player;
    private float nextCheckAt;
    private int startFrame;

    public static bool IsShowing { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "GalacticMap") return;
        if (FindFirstObjectByType<GameOutcome>() != null) return;
        UIPrefabs.Spawn<GameOutcome>("GameOutcome");
    }

    private void Start()
    {
        startFrame = Time.frameCount;
        view.canvas.SetActive(false);
        view.keepPlaying.button.onClick.AddListener(Hide);
        view.loadGame.button.onClick.AddListener(OpenLoad);
        view.mainMenu.button.onClick.AddListener(SaveSystem.ReturnToMainMenu);
    }

    private void OnDestroy()
    {
        if (IsShowing) GameSpeed.SetMenuPaused(false);
        IsShowing = false;
    }

    private void Update()
    {
        if (IsShowing || Time.frameCount < startFrame + 2) return;
        if (Time.unscaledTime < nextCheckAt) return;
        nextCheckAt = Time.unscaledTime + CheckInterval;

        player ??= FindPlayerFaction();
        if (player == null) return;

        int planets = 0, ownedPlanets = 0, shipyards = 0, ships = 0;
        foreach (Planet planet in Planet.All)
        {
            if (planet == null) continue;
            planets++;
            if (planet.owner != player) continue;
            ownedPlanets++;
            if (planet.hasCapitalShipyard) shipyards++;
        }
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet != null && fleet.faction == player) ships += fleet.ships.Count;
        }

        if (ownedPlanets == 0)
        {
            Show(false, "Every system under your banner has fallen.");
        }
        else if (ships == 0 && shipyards == 0)
        {
            Show(false, "Your fleets are destroyed and no shipyard remains to build more.");
        }
        else if (ownedPlanets == planets && victoryShownFor != GalacticState.Instance)
        {
            victoryShownFor = GalacticState.Instance;
            Show(true, "Every system in the galaxy answers to " + player.factionName + ".");
        }
    }

    private static Faction FindPlayerFaction()
    {
        foreach (Planet planet in Planet.All)
        {
            if (planet != null && Strength.IsPlayer(planet.owner)) return planet.owner;
        }
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (fleet != null && Strength.IsPlayer(fleet.faction)) return fleet.faction;
        }
        if (GalacticState.Instance != null)
        {
            foreach (GalacticState.TreasurySnapshot treasury in GalacticState.Instance.treasuries)
            {
                if (Strength.IsPlayer(treasury.faction)) return treasury.faction;
            }
        }
        return null;
    }

    private void Show(bool victory, string reason)
    {
        IsShowing = true;
        GameSpeed.SetMenuPaused(true);
        if (PauseMenu.IsOpen) FindFirstObjectByType<PauseMenu>()?.Close();
        FleetPanel.Instance?.Hide();
        PlanetBuildPanel.Instance?.Hide();

        Color accent = victory ? UIKit.Accent : new Color(0.9f, 0.32f, 0.28f);
        view.title.text = victory ? "VICTORY" : "DEFEAT";
        view.title.color = accent;
        view.rule.color = new Color(accent.r, accent.g, accent.b, 0.6f);
        view.reason.text = reason;
        view.keepPlaying.gameObject.SetActive(victory);
        view.loadGame.gameObject.SetActive(!victory);
        view.window.gameObject.SetActive(true);
        view.canvas.SetActive(true);
    }

    private void Hide()
    {
        IsShowing = false;
        GameSpeed.SetMenuPaused(false);
        view.canvas.SetActive(false);
    }

    private void OpenLoad()
    {
        view.window.gameObject.SetActive(false);
        SaveLoadPanel.Open(view.canvas.transform, SaveLoadPanel.Mode.Load, false, () =>
        {
            if (view != null) view.window.gameObject.SetActive(true);
        });
    }
}
