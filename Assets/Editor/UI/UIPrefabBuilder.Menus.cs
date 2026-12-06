using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static partial class UIPrefabBuilder
{
    private static void BuildMenus()
    {
        BuildPauseMenu();
        LabelledButtonRow keyRow = BuildKeyRow();
        BuildSettingsPanel(keyRow);
    }

    private static void BuildPauseMenu()
    {
        GameObject host = new GameObject("PauseMenu");
        PauseMenu menu = host.AddComponent<PauseMenu>();
        GameObject canvasObject = UIBuild.Canvas("PauseCanvas", 900);
        canvasObject.transform.SetParent(host.transform, false);
        menu.canvas = canvasObject.GetComponent<Canvas>();

        RectTransform root = UIBuild.Fill("Pause", canvasObject.transform);
        UIBuild.Image(root, UIKit.Dim, true);

        RectTransform main = UIBuild.Rect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 660f));
        UIBuild.Image(main, UIKit.PanelColor, true);
        menu.main = main;

        RectTransform header = UIBuild.Rect("Header", main, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 100f));
        TMP_Text title = UIBuild.Text(header, "PAUSED", 46f, UIKit.TextColor, TextAlignmentOptions.Center);
        title.characterSpacing = 18f;
        title.fontStyle = FontStyles.Bold;

        RectTransform rule = UIBuild.Rect("Rule", main, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(300f, 2f));
        UIBuild.Image(rule, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.6f));

        RectTransform list = UIBuild.Rect("Buttons", main, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        list.offsetMin = new Vector2(70f, 40f);
        list.offsetMax = new Vector2(-70f, -130f);
        UIBuild.List(list, 8f);

        Vector2 size = new Vector2(380f, 62f);
        menu.resumeButton = UIBuild.MenuButton(list, "RESUME", 34f, size);
        menu.saveButton = UIBuild.MenuButton(list, "SAVE GAME", 34f, size);
        menu.loadButton = UIBuild.MenuButton(list, "LOAD GAME", 34f, size);
        menu.settingsButton = UIBuild.MenuButton(list, "SETTINGS", 34f, size);
        menu.mainMenuButton = UIBuild.MenuButton(list, "MAIN MENU", 34f, size);
        menu.quitButton = UIBuild.MenuButton(list, "QUIT GAME", 34f, size);

        menu.confirm = BuildConfirm(canvasObject.transform);
        UIBuild.Save(host, "PauseMenu");
    }

    public static ConfirmDialog BuildConfirm(Transform parent)
    {
        RectTransform confirm = UIBuild.Rect("Confirm", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 300f));
        UIBuild.Image(confirm, UIKit.PanelColor, true);
        ConfirmDialog dialog = confirm.gameObject.AddComponent<ConfirmDialog>();

        RectTransform textArea = UIBuild.Rect("Question", confirm, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(-60f, 140f));
        dialog.question = UIBuild.Text(textArea, "", 30f, UIKit.TextColor, TextAlignmentOptions.Center);
        dialog.question.textWrappingMode = TextWrappingModes.Normal;

        RectTransform buttons = UIBuild.Rect("Buttons", confirm, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(-120f, 64f));
        HorizontalLayoutGroup row = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 40f;
        row.childControlWidth = true;
        row.childForceExpandWidth = true;
        dialog.yes = UIBuild.MenuButton(buttons, "YES", 32f, new Vector2(200f, 60f));
        dialog.no = UIBuild.MenuButton(buttons, "NO", 32f, new Vector2(200f, 60f));
        confirm.gameObject.SetActive(false);
        return dialog;
    }

    private static LabelledButtonRow BuildKeyRow()
    {
        RectTransform row = UIBuild.Root("KeyBindRow", new Vector2(600f, 36f));
        UIBuild.Image(row, UIKit.RowColor);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
        LabelledButtonRow view = row.gameObject.AddComponent<LabelledButtonRow>();
        view.title = UIBuild.Text(row, "", 18f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        view.title.rectTransform.offsetMin = new Vector2(16f, 0f);
        view.button = UIBuild.Pill(row, "", 16f, new Vector2(170f, 30f));
        UIBuild.Anchor((RectTransform)view.button.transform, new Vector2(1f, 0.5f), new Vector2(-8f, 0f));
        return UIBuild.Save<LabelledButtonRow>(view, "KeyBindRow");
    }

    private static RectTransform Page(RectTransform window, string name)
    {
        RectTransform content = UIBuild.Rect(name, window, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        content.offsetMin = new Vector2(40f, 100f);
        content.offsetMax = new Vector2(-40f, -170f);
        UIBuild.List(content, 10f).childAlignment = TextAnchor.UpperCenter;
        return content;
    }

    private static void BuildSettingsPanel(LabelledButtonRow keyRow)
    {
        RectTransform root = UIBuild.Root("SettingsPanel", Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        UIBuild.Image(root, UIKit.Dim, true);
        SettingsPanel panel = root.gameObject.AddComponent<SettingsPanel>();
        panel.keyRowPrefab = keyRow;

        RectTransform window = UIBuild.Rect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 700f));
        UIBuild.Image(window, UIKit.PanelColor, true);

        RectTransform header = UIBuild.Rect("Header", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 90f));
        TMP_Text title = UIBuild.Text(header, "SETTINGS", 44f, UIKit.TextColor);
        title.rectTransform.offsetMin = new Vector2(40f, 0f);
        title.characterSpacing = 14f;
        title.fontStyle = FontStyles.Bold;

        RectTransform accent = UIBuild.Rect("Rule", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(-80f, 2f));
        UIBuild.Image(accent, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.5f));

        RectTransform tabRow = UIBuild.Rect("Tabs", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -104f), new Vector2(-80f, 50f));
        HorizontalLayoutGroup tabLayout = tabRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        tabLayout.spacing = 12f;
        tabLayout.childControlWidth = true;
        tabLayout.childForceExpandWidth = false;
        panel.audioTab = UIBuild.Tab(tabRow, "AUDIO");
        panel.displayTab = UIBuild.Tab(tabRow, "DISPLAY");
        panel.controlsTab = UIBuild.Tab(tabRow, "CONTROLS");

        RectTransform audio = Page(window, "Audio");
        panel.audioPage = audio.gameObject;
        panel.masterVolume = UIBuild.SliderRow(audio, "Master Volume");
        panel.musicVolume = UIBuild.SliderRow(audio, "Music");
        panel.effectsVolume = UIBuild.SliderRow(audio, "Effects");
        panel.voiceVolume = UIBuild.SliderRow(audio, "Voice");

        RectTransform display = Page(window, "Display");
        panel.displayPage = display.gameObject;
        panel.windowMode = UIBuild.SelectorRow(display, "Window Mode");
        panel.resolution = UIBuild.SelectorRow(display, "Resolution");
        panel.vSync = UIBuild.SelectorRow(display, "VSync");
        panel.frameCap = UIBuild.SelectorRow(display, "Frame Cap (VSync off)");
        panel.quality = UIBuild.SelectorRow(display, "Graphics Quality");
        panel.battleReplays = UIBuild.SelectorRow(display, "Battle Replays");
        panel.savedReplays = UIBuild.SelectorRow(display, "Saved Replays");
        display.gameObject.SetActive(false);

        RectTransform controls = Page(window, "Controls");
        panel.controlsPage = controls.gameObject;
        panel.edgeScrolling = UIBuild.SelectorRow(controls, "Edge Scrolling");
        panel.cameraSpeed = UIBuild.SliderRow(controls, "Camera Speed");
        panel.confineCursor = UIBuild.SelectorRow(controls, "Keep Cursor In Window");
        panel.cursorSize = UIBuild.SelectorRow(controls, "Battle Cursor Size");
        panel.shareBattles = UIBuild.SelectorRow(controls, "Share Grand Admiral Battles");

        RectTransform keys = UIBuild.Rect("Hotkeys", controls, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 150f));
        keys.gameObject.AddComponent<LayoutElement>().preferredHeight = 150f;
        TMP_Text text = UIBuild.Text(keys, "<b>HOTKEYS</b>\n" +
            "Space  pause / play      1 / 2 / 3  game speed      Esc  menu\n" +
            "WASD / arrows  pan (Shift = faster)      Middle mouse  drag camera\n" +
            "F  priority move      G  guard      C  cinematic camera      V  overhead battle view", 22f, UIKit.MutedColor, TextAlignmentOptions.TopLeft);
        text.textWrappingMode = TextWrappingModes.Normal;
        text.lineSpacing = 18f;
        text.rectTransform.offsetMin = new Vector2(24f, 0f);

        RectTransform keyHeader = UIBuild.Rect("KeyHeader", controls, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 34f));
        keyHeader.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
        TMP_Text keyTitle = UIBuild.Text(keyHeader, "KEY BINDINGS  -  click one, then press the new key", 16f, UIKit.MutedColor, TextAlignmentOptions.BottomLeft);
        keyTitle.characterSpacing = 4f;
        panel.resetKeys = UIBuild.Pill(keyHeader, "RESET", 14f, new Vector2(120f, 30f));
        UIBuild.Anchor((RectTransform)panel.resetKeys.transform, new Vector2(1f, 0f), Vector2.zero);

        RectTransform area = UIBuild.Rect("KeyList", controls, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 200f));
        area.gameObject.AddComponent<LayoutElement>().preferredHeight = 200f;
        panel.keyList = UIBuild.ScrollList(area, 4f);
        controls.gameObject.SetActive(false);

        RectTransform footer = UIBuild.Rect("Footer", window, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(24f, 24f), new Vector2(260f, 60f));
        panel.backButton = UIBuild.MenuButton(footer, "BACK", 32f, new Vector2(260f, 60f));
        RectTransform back = (RectTransform)panel.backButton.transform;
        back.anchorMin = back.anchorMax = back.pivot = Vector2.zero;

        UIBuild.Save(root.gameObject, "SettingsPanel");
    }
}
