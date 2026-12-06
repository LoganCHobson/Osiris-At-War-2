using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-1000)]
public class PauseMenu : MonoBehaviour
{
    public Canvas canvas;
    public RectTransform main;
    public MenuButtonFeel resumeButton;
    public MenuButtonFeel saveButton;
    public MenuButtonFeel loadButton;
    public MenuButtonFeel settingsButton;
    public MenuButtonFeel mainMenuButton;
    public MenuButtonFeel quitButton;
    public ConfirmDialog confirm;
    private bool open;

    public static bool IsOpen { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "GalacticMap" && scene.name != "BattleScene") return;
        if (FindFirstObjectByType<PauseMenu>() != null) return;
        UIPrefabs.Spawn<PauseMenu>("PauseMenu");
    }

    private void Awake()
    {
        bool onGalacticMap = SceneManager.GetActiveScene().name == "GalacticMap";
        saveButton.gameObject.SetActive(onGalacticMap);
        main.sizeDelta = new Vector2(main.sizeDelta.x, onGalacticMap ? 660f : 590f);
        resumeButton.button.onClick.AddListener(Close);
        saveButton.button.onClick.AddListener(() => OpenSaves(SaveLoadPanel.Mode.Save));
        loadButton.button.onClick.AddListener(() => OpenSaves(SaveLoadPanel.Mode.Load));
        settingsButton.button.onClick.AddListener(OpenSettings);
        mainMenuButton.button.onClick.AddListener(() => Confirm("Leave to the main menu?\nUnsaved progress will be lost.", ToMainMenu));
        quitButton.button.onClick.AddListener(() => Confirm("Quit to desktop?\nUnsaved progress will be lost.", QuitGame));
        confirm.gameObject.SetActive(false);
        canvas.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (IsOpen) GameSpeed.SetMenuPaused(false);
        IsOpen = false;
    }

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape) || SettingsPanel.IsOpen || SaveLoadPanel.IsOpen || UIBits.EscapeTaken) return;

        if (open)
        {
            if (confirm.gameObject.activeSelf) CloseConfirm();
            else Close();
            return;
        }

        if (!EscapeIsBusy()) Open();
    }

    private static bool EscapeIsBusy()
    {
        if (CinematicCamera.Active || BattlePrompt.IsOpen || GameOutcome.IsShowing) return true;
        if (FleetPanel.Instance != null && FleetPanel.Instance.IsOpen) return true;
        if (PlanetBuildPanel.Instance != null && PlanetBuildPanel.Instance.IsOpen) return true;
        if (RTSCameraController.instance != null && RTSCameraController.instance.followTransform != null) return true;

        PlayerSpaceManager space = FindFirstObjectByType<PlayerSpaceManager>();
        return space != null && space.Mode != PlayerSpaceManager.CommandMode.None;
    }

    public void Open()
    {
        open = true;
        IsOpen = true;
        canvas.gameObject.SetActive(true);
        main.gameObject.SetActive(true);
        GameSpeed.SetMenuPaused(true);
    }

    public void Close()
    {
        open = false;
        IsOpen = false;
        CloseConfirm();
        canvas.gameObject.SetActive(false);
        GameSpeed.SetMenuPaused(false);
    }

    private void OpenSaves(SaveLoadPanel.Mode mode)
    {
        main.gameObject.SetActive(false);
        SaveLoadPanel.Open(canvas.transform, mode, true, () =>
        {
            if (main != null && open) main.gameObject.SetActive(true);
        });
    }

    private void OpenSettings()
    {
        main.gameObject.SetActive(false);
        SettingsPanel.Open(canvas.transform, () =>
        {
            if (main != null) main.gameObject.SetActive(true);
        });
    }

    private void Confirm(string question, UnityEngine.Events.UnityAction yes)
    {
        main.gameObject.SetActive(false);
        confirm.Ask(question, yes, CloseConfirm);
    }

    private void CloseConfirm()
    {
        if (!confirm.gameObject.activeSelf) return;
        confirm.gameObject.SetActive(false);
        if (open && main != null) main.gameObject.SetActive(true);
    }

    private void ToMainMenu()
    {
        Close();
        SaveSystem.ReturnToMainMenu();
    }

    private static void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
