using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

public class MainMenuController : MonoBehaviour
{
    [Header("Media")]
    public VideoClip backdrop;

    [Header("Look")]
    public string title = "OSIRIS AT WAR";
    [Tooltip("Optional line under the title (leave empty for none).")]
    public string subtitle = "";
    public Color accent = new Color(1f, 0.74f, 0.32f);
    public Color textColor = new Color(0.86f, 0.9f, 0.96f);
    public Color disabledColor = new Color(0.86f, 0.9f, 0.96f, 0.3f);

    [Header("Timing")]
    public float fadeInTime = 1.6f;
    public float loopFadeTime = 0.6f;
    public float exitFadeTime = 1.2f;
    public string campaignScene = "GalacticMap";

    private MainMenuView view;
    private Canvas menuCanvas;
    private RectTransform picker;
    private bool pickerOpen;
    private VideoPlayer player;
    private RenderTexture videoTexture;
    private Image fade;
    private CanvasGroup menuGroup;

    private static readonly DifficultyLevel[] Levels = { DifficultyLevel.Cadet, DifficultyLevel.Captain, DifficultyLevel.Admiral, DifficultyLevel.GrandAdmiral };
    private bool leaving;
    private float screenFade = 1f;

    private void Start()
    {
        if (backdrop == null) backdrop = Resources.Load<VideoClip>("Menu/MenuBackdrop");

        view = UIPrefabs.Spawn<MainMenuView>("MainMenu", transform);
        if (view == null) return;
        BindInterface();
        StartVideo();
    }

    private void BindInterface()
    {
        menuCanvas = view.canvas;
        menuGroup = view.menuGroup;
        fade = view.fade;
        picker = view.picker;

        videoTexture = new RenderTexture(1920, 1080, 0) { name = "MenuBackdrop" };
        view.backdrop.texture = videoTexture;

        view.title.text = title;
        bool hasSubtitle = !string.IsNullOrEmpty(subtitle);
        view.subtitle.gameObject.SetActive(hasSubtitle);
        view.subtitle.text = subtitle;
        if (hasSubtitle) view.buttons.anchoredPosition += new Vector2(0f, -90f);

        SaveSummary latest = SaveSystem.Latest();
        Bind(view.newCampaign, true, ChooseDifficulty);
        Bind(view.continueGame, latest != null, () => ContinueFrom(latest));
        Bind(view.loadGame, SaveSystem.List().Count > 0, OpenLoad);
        Bind(view.skirmish, true, OpenSkirmish);
        Bind(view.replays, true, OpenReplays);
        Bind(view.options, true, OpenOptions);
        Bind(view.credits, true, OpenCredits);
        Bind(view.quit, true, Quit);
        view.version.text = $"v{Application.version}";

        for (int i = 0; i < Levels.Length && i < view.difficultyButtons.Length; i++)
        {
            DifficultyLevel chosen = Levels[i];
            view.difficultyButtons[i].button.onClick.AddListener(() =>
            {
                Difficulty.Current = chosen;
                StartCampaign();
            });
            view.difficultyNotes[i].text = Difficulty.Describe(chosen);
        }
        view.pickerBack.button.onClick.AddListener(CloseDifficulty);
        picker.gameObject.SetActive(false);
    }

    private static void Bind(MenuButtonFeel button, bool enabled, UnityEngine.Events.UnityAction onClick)
    {
        button.SetEnabled(enabled);
        Transform soon = button.transform.Find("Soon");
        if (soon != null)
        {
            soon.gameObject.SetActive(!enabled);
            ((RectTransform)soon).anchoredPosition = new Vector2(24f + button.label.GetPreferredValues(button.label.text).x + 16f, 0f);
        }
        button.button.onClick.AddListener(onClick);
    }

    private void StartVideo()
    {
        if (backdrop == null) return;

        player = gameObject.AddComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.isLooping = true;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = videoTexture;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.clip = backdrop;
        player.prepareCompleted += prepared =>
        {
            prepared.Play();
            if (view != null) view.backdrop.color = Color.white;
        };
        player.Prepare();
    }

    private void Update()
    {
        float target = leaving ? 1f : LoopFade();
        float speed = leaving ? 1f / exitFadeTime : 1f / (screenFade > target ? fadeInTime : loopFadeTime);
        screenFade = Mathf.MoveTowards(screenFade, target, Time.unscaledDeltaTime * speed);
        if (fade != null) fade.color = new Color(0f, 0f, 0f, screenFade);

        if (menuGroup != null && !leaving && !SettingsPanel.IsOpen && !SaveLoadPanel.IsOpen && !CreditsPanel.IsOpen && !SkirmishSetup.IsOpen && !pickerOpen)
        {
            menuGroup.alpha = Mathf.MoveTowards(menuGroup.alpha, 1f, Time.unscaledDeltaTime / fadeInTime);
        }

    }

    private float LoopFade()
    {
        if (player == null || !player.isPlaying || backdrop == null) return backdrop == null ? 0f : 1f;

        double length = backdrop.length;
        double time = player.time;
        if (length - time < loopFadeTime) return 0.85f;
        return 0f;
    }

    private void ContinueFrom(SaveSummary save)
    {
        if (leaving || save == null) return;
        leaving = true;
        menuGroup.interactable = false;
        if (!SaveSystem.Load(save.slot, out string error))
        {
            leaving = false;
            menuGroup.interactable = true;
            Toast.Show(error);
        }
    }

    private void OpenLoad()
    {
        if (leaving || SaveLoadPanel.IsOpen) return;
        menuGroup.alpha = 0f;
        menuGroup.interactable = false;
        SaveLoadPanel.Open(menuCanvas.transform, SaveLoadPanel.Mode.Load, false, () =>
        {
            menuGroup.interactable = true;
        });
    }

    private void OpenSkirmish()
    {
        if (leaving || SkirmishSetup.IsOpen) return;
        menuGroup.alpha = 0f;
        menuGroup.interactable = false;
        SkirmishSetup.Open(menuCanvas.transform, () =>
        {
            menuGroup.interactable = true;
        }, scene =>
        {
            if (!leaving) StartCoroutine(LeaveTo(scene));
        });
    }

    private void OpenReplays()
    {
        if (leaving || ReplayGallery.IsOpen) return;
        menuGroup.alpha = 0f;
        menuGroup.interactable = false;
        ReplayGallery.Open(menuCanvas.transform, () =>
        {
            menuGroup.alpha = 1f;
            menuGroup.interactable = true;
        });
    }

    private void OpenCredits()
    {
        if (leaving || CreditsPanel.IsOpen) return;
        menuGroup.alpha = 0f;
        menuGroup.interactable = false;
        CreditsPanel.Open(menuCanvas.transform, () =>
        {
            menuGroup.interactable = true;
        });
    }

    private void OpenOptions()
    {
        if (leaving || SettingsPanel.IsOpen) return;
        menuGroup.alpha = 0f;
        menuGroup.interactable = false;
        SettingsPanel.Open(menuCanvas.transform, () =>
        {
            menuGroup.interactable = true;
        });
    }

    private void ChooseDifficulty()
    {
        if (leaving || pickerOpen) return;
        menuGroup.alpha = 0f;
        menuGroup.interactable = false;
        pickerOpen = true;
        for (int i = 0; i < Levels.Length && i < view.difficultyButtons.Length; i++)
        {
            view.difficultyButtons[i].SetText(Difficulty.DisplayName(Levels[i]).ToUpperInvariant() + (Levels[i] == Difficulty.Current ? "   <size=60%><color=#FFBC52>LAST USED</color></size>" : ""));
        }
        picker.gameObject.SetActive(true);
        picker.SetAsLastSibling();
        fade.transform.SetAsLastSibling();
    }

    private void CloseDifficulty()
    {
        picker.gameObject.SetActive(false);
        pickerOpen = false;
        menuGroup.interactable = true;
    }

    private void StartCampaign()
    {
        SaveSystem.ClearCampaign();
        picker.gameObject.SetActive(false);
        if (leaving) return;
        StartCoroutine(LeaveTo(campaignScene));
    }

    private void Quit()
    {
        if (leaving) return;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private IEnumerator LeaveTo(string scene)
    {
        leaving = true;
        menuGroup.interactable = false;
        AsyncOperation load = SceneManager.LoadSceneAsync(scene);
        load.allowSceneActivation = false;

        for (float t = 0f; t < exitFadeTime; t += Time.unscaledDeltaTime)
        {
            menuGroup.alpha = 1f - t / exitFadeTime;
            yield return null;
        }

        load.allowSceneActivation = true;
    }

    private void OnDestroy()
    {
        if (videoTexture != null) videoTexture.Release();
    }
}
