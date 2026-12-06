using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class SettingsPanel : MonoBehaviour
{
    private enum Tab { Audio, Display, Controls }

    public MenuTabFeel audioTab;
    public MenuTabFeel displayTab;
    public MenuTabFeel controlsTab;
    public GameObject audioPage;
    public GameObject displayPage;
    public GameObject controlsPage;
    public MenuButtonFeel backButton;

    [Header("Audio")]
    public SliderRowView masterVolume;
    public SliderRowView musicVolume;
    public SliderRowView effectsVolume;
    public SliderRowView voiceVolume;

    [Header("Display")]
    public SelectorView windowMode;
    public SelectorView resolution;
    public SelectorView vSync;
    public SelectorView frameCap;
    public SelectorView quality;
    public SelectorView battleReplays;
    public SelectorView savedReplays;

    [Header("Controls")]
    public SelectorView edgeScrolling;
    public SliderRowView cameraSpeed;
    public SelectorView confineCursor;
    public SelectorView cursorSize;
    public SelectorView shareBattles;
    public PillButtonView resetKeys;
    public RectTransform keyList;
    public LabelledButtonRow keyRowPrefab;

    private System.Action onClose;
    private readonly Dictionary<Tab, MenuTabFeel> tabs = new Dictionary<Tab, MenuTabFeel>();
    private Tab current;

    public static bool IsOpen { get; private set; }

    public static SettingsPanel Open(Transform canvas, System.Action onClose)
    {
        SettingsPanel panel = UIPrefabs.Spawn<SettingsPanel>("SettingsPanel", canvas);
        if (panel == null) return null;
        panel.onClose = onClose;
        IsOpen = true;
        return panel;
    }

    private void Awake()
    {
        tabs[Tab.Audio] = audioTab;
        tabs[Tab.Display] = displayTab;
        tabs[Tab.Controls] = controlsTab;
        audioTab.button.onClick.AddListener(() => Show(Tab.Audio));
        displayTab.button.onClick.AddListener(() => Show(Tab.Display));
        controlsTab.button.onClick.AddListener(() => Show(Tab.Controls));
        backButton.button.onClick.AddListener(Close);
        resetKeys.button.onClick.AddListener(() =>
        {
            Keybinds.ResetAll();
            RefreshKeyLabels();
        });
        Show(Tab.Audio);
    }

    public void Close()
    {
        GameSettings.Save();
        IsOpen = false;
        onClose?.Invoke();
        Destroy(gameObject);
    }

    private void Update()
    {
        if (listening != null)
        {
            CaptureKey();
            return;
        }
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    private void OnDestroy()
    {
        IsOpen = false;
    }

    private void Show(Tab tab)
    {
        current = tab;
        foreach (KeyValuePair<Tab, MenuTabFeel> entry in tabs) entry.Value.SetActive(entry.Key == tab);

        audioPage.SetActive(tab == Tab.Audio);
        displayPage.SetActive(tab == Tab.Display);
        controlsPage.SetActive(tab == Tab.Controls);

        switch (tab)
        {
            case Tab.Audio: BuildAudio(); break;
            case Tab.Display: BuildDisplay(); break;
            case Tab.Controls: BuildControls(); break;
        }
    }

    private void BuildAudio()
    {
        VolumeRow(masterVolume, GameSettings.MasterVolume, v => GameSettings.MasterVolume = v);
        VolumeRow(musicVolume, GameSettings.MusicVolume, v => GameSettings.MusicVolume = v);
        VolumeRow(effectsVolume, GameSettings.EffectsVolume, v => GameSettings.EffectsVolume = v);
        if (voiceVolume != null) VolumeRow(voiceVolume, GameSettings.VoiceVolume, v => GameSettings.VoiceVolume = v);
    }

    private static void VolumeRow(SliderRowView row, float value, System.Action<float> set)
    {
        row.Bind(0f, 1f, value, v =>
        {
            set(v);
            GameSettings.Apply();
        }, v => $"{Mathf.RoundToInt(v * 100f)}%");
    }

    private void BuildDisplay()
    {
        string[] modes = { "Borderless Fullscreen", "Fullscreen", "Windowed" };
        windowMode.Bind(modes, (int)GameSettings.WindowMode, i =>
        {
            GameSettings.WindowMode = (WindowModeSetting)i;
            GameSettings.Apply();
        });

        List<Vector2Int> sizes = GameSettings.AvailableResolutions();
        List<string> sizeNames = sizes.ConvertAll(s => $"{s.x} x {s.y}");
        int currentSize = sizes.FindIndex(s => s.x == (GameSettings.ResolutionWidth > 0 ? GameSettings.ResolutionWidth : Screen.width)
                                                && s.y == (GameSettings.ResolutionHeight > 0 ? GameSettings.ResolutionHeight : Screen.height));
        resolution.Bind(sizeNames, Mathf.Max(0, currentSize), i =>
        {
            GameSettings.ResolutionWidth = sizes[i].x;
            GameSettings.ResolutionHeight = sizes[i].y;
            GameSettings.Apply();
        });

        vSync.Bind(new[] { "Off", "On" }, GameSettings.VSync ? 1 : 0, i =>
        {
            GameSettings.VSync = i == 1;
            GameSettings.Apply();
        });

        List<string> caps = new List<string>();
        foreach (int cap in GameSettings.FrameCapOptions) caps.Add(cap <= 0 ? "Unlimited" : $"{cap} FPS");
        int capIndex = System.Array.IndexOf(GameSettings.FrameCapOptions, GameSettings.FrameCap);
        frameCap.Bind(caps, Mathf.Max(0, capIndex), i =>
        {
            GameSettings.FrameCap = GameSettings.FrameCapOptions[i];
            GameSettings.Apply();
        });

        string[] qualities = QualitySettings.names;
        int currentQuality = GameSettings.QualityLevel >= 0 ? GameSettings.QualityLevel : QualitySettings.GetQualityLevel();
        quality.Bind(qualities, currentQuality, i =>
        {
            GameSettings.QualityLevel = i;
            GameSettings.Apply();
        });

        battleReplays.Bind(new[] { "Off", "On" }, GameSettings.RecordReplays ? 1 : 0, i =>
        {
            GameSettings.RecordReplays = i == 1;
            GameSettings.Apply();
        });

        string[] limits = new string[GameSettings.ReplayPruneSizes.Length + GameSettings.ReplayPruneAges.Length + 1];
        int choice = 0, n = 0;
        limits[n++] = "Keep all";
        foreach (float gb in GameSettings.ReplayPruneSizes)
        {
            if (GameSettings.ReplayPruneMode == 1 && Mathf.Approximately(gb, GameSettings.ReplayPruneGigabytes)) choice = n;
            limits[n++] = $"Up to {gb:0} GB";
        }
        foreach (int days in GameSettings.ReplayPruneAges)
        {
            if (GameSettings.ReplayPruneMode == 2 && days == GameSettings.ReplayPruneDays) choice = n;
            limits[n++] = $"Last {days} days";
        }
        savedReplays.Bind(limits, choice, i =>
        {
            if (i == 0) GameSettings.ReplayPruneMode = 0;
            else if (i <= GameSettings.ReplayPruneSizes.Length) { GameSettings.ReplayPruneMode = 1; GameSettings.ReplayPruneGigabytes = GameSettings.ReplayPruneSizes[i - 1]; }
            else { GameSettings.ReplayPruneMode = 2; GameSettings.ReplayPruneDays = GameSettings.ReplayPruneAges[i - 1 - GameSettings.ReplayPruneSizes.Length]; }
            GameSettings.Apply();
        });
    }

    private void BuildControls()
    {
        edgeScrolling.Bind(new[] { "Off", "On" }, GameSettings.EdgeScrolling ? 1 : 0, i =>
        {
            GameSettings.EdgeScrolling = i == 1;
            GameSettings.Apply();
        });

        cameraSpeed.Bind(0.25f, 2.5f, GameSettings.CameraSpeed, v =>
        {
            GameSettings.CameraSpeed = v;
            GameSettings.Apply();
        }, v => $"{v:0.0}x");

        confineCursor.Bind(new[] { "Off", "On" }, GameSettings.ConfineCursor ? 1 : 0, i =>
        {
            GameSettings.ConfineCursor = i == 1;
            GameSettings.Apply();
        });

        cursorSize.Bind(new[] { "Normal", "Large", "Extra Large" }, GameSettings.CursorSize, i =>
        {
            GameSettings.CursorSize = i;
            GameSettings.Apply();
            CursorManager.Instance?.ReapplyCursor();
        });

        shareBattles.Bind(new[] { "Off", "On" }, GameSettings.ShareBattleData ? 1 : 0, i =>
        {
            GameSettings.ShareBattleData = i == 1;
            GameSettings.Apply();
        });

        BuildKeyBindings();
    }

    private KeyAction? listening;
    private readonly Dictionary<KeyAction, TMP_Text> keyLabels = new Dictionary<KeyAction, TMP_Text>();

    private void BuildKeyBindings()
    {
        listening = null;
        if (keyLabels.Count == 0)
        {
            foreach (KeyAction action in System.Enum.GetValues(typeof(KeyAction)))
            {
                KeyAction captured = action;
                LabelledButtonRow row = Instantiate(keyRowPrefab, keyList, false);
                row.name = action.ToString();
                row.title.text = Keybinds.Label(action);
                row.button.button.onClick.AddListener(() => Listen(captured));
                keyLabels[action] = row.button.label;
            }
        }
        RefreshKeyLabels();
    }

    private void Listen(KeyAction action)
    {
        listening = action;
        RefreshKeyLabels();
    }

    private void RefreshKeyLabels()
    {
        foreach (KeyValuePair<KeyAction, TMP_Text> entry in keyLabels)
        {
            if (entry.Value == null) continue;
            entry.Value.text = listening == entry.Key ? "PRESS A KEY" : Keybinds.KeyName(Keybinds.Get(entry.Key));
        }
    }

    private void CaptureKey()
    {
        if (listening == null || !Input.anyKeyDown) return;
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            listening = null;
            RefreshKeyLabels();
            return;
        }

        foreach (KeyCode key in System.Enum.GetValues(typeof(KeyCode)))
        {
            if (key == KeyCode.None || (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6) || key >= KeyCode.JoystickButton0) continue;
            if (!Input.GetKeyDown(key) || Keybinds.Reserved.Contains(key)) continue;

            KeyAction action = listening.Value;
            KeyAction? swapped = Keybinds.Set(action, key);
            listening = null;
            RefreshKeyLabels();
            if (swapped.HasValue) Toast.Show($"{Keybinds.Label(swapped.Value)} moved to {Keybinds.KeyName(Keybinds.Get(swapped.Value))}");
            return;
        }
    }
}
