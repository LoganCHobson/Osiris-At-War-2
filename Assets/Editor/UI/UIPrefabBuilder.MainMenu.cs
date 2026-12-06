using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static partial class UIPrefabBuilder
{
    private const string GeneratedArt = "Assets/Art/UI/Generated";

    private static void BuildMainMenuScreens()
    {
        BuildCreditsPanel();
        BuildSaveLoadPanel();
        BuildHelpOverlay();
        BuildSkirmishSetup();
        BuildReplayGallery();
        BuildMainMenu();
    }

    private static RectTransform Window(RectTransform root, string title, Vector2 size, out TMP_Text heading)
    {
        UIBuild.Image(root, UIKit.Dim, true);
        RectTransform window = UIBuild.Rect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
        UIBuild.Image(window, UIKit.PanelColor, true);

        RectTransform header = UIBuild.Rect("Header", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 90f));
        heading = UIBuild.Text(header, title, 44f, UIKit.TextColor);
        heading.rectTransform.offsetMin = new Vector2(40f, 0f);
        heading.characterSpacing = 14f;
        heading.fontStyle = FontStyles.Bold;

        RectTransform rule = UIBuild.Rect("Rule", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(-80f, 2f));
        UIBuild.Image(rule, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.5f));
        return window;
    }

    private static RectTransform FillRoot(string name)
    {
        RectTransform root = UIBuild.Root(name, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        return root;
    }

    private static MenuButtonFeel BackButton(RectTransform window, float width, Vector2 offset)
    {
        RectTransform footer = UIBuild.Rect("Footer", window, Vector2.zero, Vector2.zero, Vector2.zero, offset, new Vector2(width, 60f));
        MenuButtonFeel back = UIBuild.MenuButton(footer, "BACK", 32f, new Vector2(width, 60f));
        RectTransform rect = (RectTransform)back.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        return back;
    }

    private static RectTransform ScrollArea(RectTransform window, Vector2 offsetMin, Vector2 offsetMax, out RectTransform viewport, float sensitivity)
    {
        viewport = UIBuild.Rect("Viewport", window, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        viewport.offsetMin = offsetMin;
        viewport.offsetMax = offsetMax;
        UIBuild.Image(viewport, new Color(0f, 0f, 0f, 0.01f), true);
        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = UIBuild.Rect("Content", viewport, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = sensitivity;
        return content;
    }

    private static void BuildCreditsPanel()
    {
        RectTransform root = FillRoot("CreditsPanel");
        CreditsPanel panel = root.gameObject.AddComponent<CreditsPanel>();
        RectTransform window = Window(root, "CREDITS", new Vector2(1100f, 820f), out _);
        RectTransform content = ScrollArea(window, new Vector2(40f, 100f), new Vector2(-40f, -110f), out _, 40f);

        TextMeshProUGUI text = content.gameObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = 24f;
        text.color = UIKit.TextColor;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.lineSpacing = 8f;
        text.raycastTarget = false;
        panel.text = text;
        panel.backButton = BackButton(window, 260f, new Vector2(24f, 24f));
        UIBuild.Save(root.gameObject, "CreditsPanel");
    }

    private static void BuildSaveLoadPanel()
    {
        RectTransform root = FillRoot("SaveLoadPanel");
        SaveLoadPanel panel = root.gameObject.AddComponent<SaveLoadPanel>();
        RectTransform window = Window(root, "LOAD GAME", new Vector2(1000f, 760f), out TMP_Text title);
        panel.title = title;

        RectTransform list = ScrollArea(window, new Vector2(40f, 100f), new Vector2(-40f, -110f), out _, 40f);
        UIBuild.List(list, 8f);
        panel.list = list;

        panel.newSave = UIBuild.MenuButton(list, "+  NEW SAVE", 30f, new Vector2(900f, 64f));
        panel.newSave.name = "NewSave";

        RectTransform empty = UIBuild.Rect("Empty", list, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(900f, 60f));
        empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 60f;
        UIBuild.Text(empty, "No saved campaigns yet.", 26f, UIKit.MutedColor, TextAlignmentOptions.Center);
        panel.empty = empty.gameObject;

        panel.backButton = BackButton(window, 260f, new Vector2(24f, 24f));

        RectTransform confirmRoot = UIBuild.Fill("Confirm", root);
        UIBuild.Image(confirmRoot, UIKit.Dim, true);
        ConfirmDialog dialog = BuildConfirm(confirmRoot);
        dialog.gameObject.SetActive(true);
        ConfirmDialog outer = confirmRoot.gameObject.AddComponent<ConfirmDialog>();
        outer.question = dialog.question;
        outer.yes = dialog.yes;
        outer.no = dialog.no;
        Object.DestroyImmediate(dialog);
        confirmRoot.gameObject.SetActive(false);
        panel.confirm = outer;

        panel.rowPrefab = BuildSaveRow();
        UIBuild.Save(root.gameObject, "SaveLoadPanel");
    }

    private static SaveRowView BuildSaveRow()
    {
        RectTransform row = UIBuild.Root("SaveRow", new Vector2(900f, 84f));
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 84f;
        Image background = UIBuild.Image(row, UIKit.RowColor, true);
        SaveRowView view = row.gameObject.AddComponent<SaveRowView>();

        view.title = UIBuild.Text(row, "", 30f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        view.title.rectTransform.offsetMin = new Vector2(24f, 0f);
        view.title.rectTransform.offsetMax = new Vector2(-80f, -10f);

        view.details = UIBuild.Text(row, "", 20f, UIKit.MutedColor, TextAlignmentOptions.BottomLeft);
        view.details.rectTransform.offsetMin = new Vector2(24f, 10f);
        view.details.rectTransform.offsetMax = new Vector2(-80f, 0f);

        view.pick = UIBuild.PlainButton(row, background);
        ColorBlock colors = view.pick.colors;
        colors.highlightedColor = new Color(1.6f, 1.5f, 1.2f, 1f);
        view.pick.colors = colors;

        RectTransform delete = UIBuild.Rect("Delete", row, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(52f, 52f));
        Image deleteBackground = UIBuild.Image(delete, new Color(1f, 0.3f, 0.25f, 0.12f), true);
        UIBuild.Text(delete, "X", 26f, new Color(1f, 0.45f, 0.4f), TextAlignmentOptions.Center);
        view.delete = UIBuild.PlainButton(delete, deleteBackground);
        return UIBuild.Save<SaveRowView>(view, "SaveRow");
    }

    private static void BuildHelpOverlay()
    {
        GameObject canvas = UIBuild.Canvas("HelpOverlay", 960);
        HelpOverlay overlay = canvas.AddComponent<HelpOverlay>();

        overlay.hint = UIBuild.Text(canvas.transform, "F1  CONTROLS", 12f, UIKit.MutedColor, TextAlignmentOptions.BottomRight);
        overlay.hint.characterSpacing = 6f;
        overlay.hint.rectTransform.offsetMin = new Vector2(0f, 8f);
        overlay.hint.rectTransform.offsetMax = new Vector2(-20f, 0f);

        overlay.shade = UIBuild.Fill("Shade", canvas.transform);
        UIBuild.Image(overlay.shade, new Color(0f, 0f, 0f, 0.7f), true);

        RectTransform panel = UIBuild.Rect("Help", overlay.shade, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180f, 760f));
        UIBuild.Image(panel, UIKit.PanelColor, true);
        RectTransform rule = UIBuild.Rect("Rule", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f));
        UIBuild.Image(rule, UIKit.Accent);

        overlay.title = UIBuild.Text(panel, "CONTROLS", 26f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        overlay.title.characterSpacing = 10f;
        overlay.title.rectTransform.offsetMin = new Vector2(32f, 0f);
        overlay.title.rectTransform.offsetMax = new Vector2(0f, -20f);

        TMP_Text close = UIBuild.Text(panel, "F1 / ESC TO CLOSE", 13f, UIKit.MutedColor, TextAlignmentOptions.TopRight);
        close.characterSpacing = 6f;
        close.rectTransform.offsetMax = new Vector2(-28f, -26f);

        overlay.left = HelpColumn(panel, 32f);
        overlay.right = HelpColumn(panel, 610f);
        overlay.shade.gameObject.SetActive(false);
        UIBuild.Save(canvas, "HelpOverlay");
    }

    private static TMP_Text HelpColumn(RectTransform panel, float x)
    {
        TMP_Text text = UIBuild.Text(panel, "", 16f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -76f);
        rect.sizeDelta = new Vector2(540f, -100f);
        text.textWrappingMode = TextWrappingModes.Normal;
        text.richText = true;
        text.lineSpacing = 4f;
        return text;
    }

    private static void BuildSkirmishSetup()
    {
        RectTransform root = FillRoot("SkirmishSetup");
        SkirmishSetup setup = root.gameObject.AddComponent<SkirmishSetup>();
        UIBuild.Image(root, UIKit.Dim, true);
        RectTransform window = UIBuild.Rect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1720f, 1040f));
        UIBuild.Image(window, UIKit.PanelColor, true);

        RectTransform header = UIBuild.Rect("Header", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 80f));
        TMP_Text heading = UIBuild.Text(header, "SKIRMISH", 40f, UIKit.TextColor, TextAlignmentOptions.Center);
        heading.characterSpacing = 12f;
        heading.fontStyle = FontStyles.Bold;

        RectTransform left = UIBuild.Rect("Sides", window, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(50f, -80f), new Vector2(-70f, 300f));
        UIBuild.List(left, 8f);
        RectTransform right = UIBuild.Rect("Battlefield", window, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(20f, -80f), new Vector2(-70f, 300f));
        UIBuild.List(right, 8f);

        setup.playerNavy = SkirmishRow(left, "YOUR NAVY");
        setup.enemyNavy = SkirmishRow(left, "ENEMY");
        setup.commanderChoice = SkirmishRow(left, "ENEMY COMMANDER");
        setup.roleChoice = SkirmishRow(left, "YOU ARE");
        setup.sizeChoice = SkirmishRow(left, "ROLLED FLEET SIZE");
        setup.structuresChoice = SkirmishRow(right, "DEFENDER HAS");
        setup.asteroidsChoice = SkirmishRow(right, "ASTEROIDS");
        setup.nebulaeChoice = SkirmishRow(right, "NEBULAE");
        setup.stormChoice = SkirmishRow(right, "ION STORM");

        RectTransform noteArea = UIBuild.Rect("CommanderNote", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -385f), new Vector2(-100f, 44f));
        setup.commanderNote = UIBuild.Text(noteArea, "", 20f, UIKit.MutedColor);
        setup.commanderNote.textWrappingMode = TextWrappingModes.Normal;

        RectTransform fleets = UIBuild.Rect("Fleets", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -435f), new Vector2(-100f, 500f));
        setup.playerColumn = FleetColumn(fleets, "YourFleet", new Vector2(0f, 0f), new Vector2(0.49f, 1f));
        setup.enemyColumn = FleetColumn(fleets, "EnemyFleet", new Vector2(0.51f, 0f), new Vector2(1f, 1f));

        RectTransform footer = UIBuild.Rect("Footer", window, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(-60f, 60f));
        setup.backButton = FooterButton(footer, "BACK", 0f, 240f);
        setup.rerollButton = FooterButton(footer, "REROLL FLEETS", 0.5f, 360f);
        setup.startButton = FooterButton(footer, "START BATTLE", 1f, 360f);

        setup.shipRowPrefab = BuildSkirmishShipRow();
        UIBuild.Save(root.gameObject, "SkirmishSetup");
    }

    private static SelectorView SkirmishRow(Transform parent, string label)
    {
        SelectorView view = UIBuild.SelectorRow(parent, label);
        view.GetComponent<LayoutElement>().preferredHeight = 52f;
        ((RectTransform)view.transform).sizeDelta = new Vector2(0f, 52f);
        return view;
    }

    private static SkirmishFleetColumn FleetColumn(RectTransform fleets, string name, Vector2 anchorMin, Vector2 anchorMax)
    {
        RectTransform column = UIBuild.Rect(name, fleets, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIBuild.Image(column, UIKit.RowColor);
        SkirmishFleetColumn view = column.gameObject.AddComponent<SkirmishFleetColumn>();

        RectTransform modeRow = UIBuild.Rect("Mode", column, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(-24f, 44f));
        view.mode = UIBuild.InlineSelector(modeRow);

        RectTransform titleArea = UIBuild.Rect("Title", column, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(-40f, 56f));
        view.title = UIBuild.Text(titleArea, "", 22f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        view.title.textWrappingMode = TextWrappingModes.Normal;

        RectTransform body = UIBuild.Rect("Ships", column, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        body.offsetMin = new Vector2(20f, 12f);
        body.offsetMax = new Vector2(-20f, -118f);
        view.rolled = UIBuild.Text(body, "", 22f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        view.rolled.textWrappingMode = TextWrappingModes.Normal;

        view.handList = UIBuild.Fill("HandBuilt", body);
        UIBuild.List(view.handList, 4f);
        return view;
    }

    private static MenuButtonFeel FooterButton(RectTransform footer, string label, float anchorX, float width)
    {
        MenuButtonFeel button = UIBuild.MenuButton(footer, label, 32f, new Vector2(width, 60f));
        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(anchorX, 0f);
        rect.anchoredPosition = Vector2.zero;
        return button;
    }

    private static SkirmishShipRow BuildSkirmishShipRow()
    {
        RectTransform row = UIBuild.Root("SkirmishShipRow", new Vector2(780f, 40f));
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
        SkirmishShipRow view = row.gameObject.AddComponent<SkirmishShipRow>();
        view.label = UIBuild.Text(row, "", 20f, UIKit.TextColor, TextAlignmentOptions.Left);
        view.label.rectTransform.anchorMax = new Vector2(0.62f, 1f);
        RectTransform control = UIBuild.Rect("Count", row, new Vector2(0.62f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        view.count = UIBuild.InlineSelector(control);
        return UIBuild.Save<SkirmishShipRow>(view, "SkirmishShipRow");
    }

    private static void BuildReplayGallery()
    {
        RectTransform root = FillRoot("ReplayGallery");
        ReplayGallery gallery = root.gameObject.AddComponent<ReplayGallery>();
        UIBuild.Image(root, UIKit.Dim, true);
        RectTransform window = UIBuild.Rect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400f, 880f));
        UIBuild.Image(window, UIKit.PanelColor, true);

        TMP_Text title = UIBuild.Text(window, "<b>BATTLE REPLAYS</b>", 40f, UIKit.Accent);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -24f), new Vector2(800f, 56f));
        gallery.summary = UIBuild.Text(window, "", 20f, UIKit.MutedColor, TextAlignmentOptions.MidlineRight);
        Place(gallery.summary.rectTransform, new Vector2(0f, 1f), new Vector2(700f, -30f), new Vector2(660f, 44f));

        RectTransform view = UIBuild.Rect("View", window, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        view.offsetMin = new Vector2(30f, 100f);
        view.offsetMax = new Vector2(-30f, -96f);
        UIBuild.Image(view, new Color(0f, 0f, 0f, 0.2f), true);
        view.gameObject.AddComponent<RectMask2D>();
        RectTransform content = UIBuild.Rect("Content", view, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        VerticalLayoutGroup layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.padding = new RectOffset(12, 12, 12, 12);
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 40f;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        gallery.content = content;

        RectTransform footer = UIBuild.Rect("Footer", window, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(30f, 24f), new Vector2(240f, 60f));
        gallery.backButton = UIBuild.MenuButton(footer, "BACK", 32f, new Vector2(240f, 60f));
        gallery.where = UIBuild.Text(window, "", 16f, UIKit.MutedColor, TextAlignmentOptions.MidlineRight);
        Place(gallery.where.rectTransform, new Vector2(0f, 1f), new Vector2(300f, -830f), new Vector2(1070f, 30f));

        RectTransform textRow = UIBuild.Root("ReplayTextRow", new Vector2(1300f, 60f));
        TextRowView rowView = textRow.gameObject.AddComponent<TextRowView>();
        rowView.layout = textRow.gameObject.AddComponent<LayoutElement>();
        rowView.layout.preferredHeight = 60f;
        rowView.background = UIBuild.Image(textRow, UIKit.RowColor);
        rowView.label = UIBuild.Text(textRow, "", 24f, UIKit.TextColor);
        rowView.label.rectTransform.offsetMin = new Vector2(8f, 0f);
        gallery.textRowPrefab = UIBuild.Save<TextRowView>(rowView, "ReplayTextRow");
        gallery.entryPrefab = BuildReplayEntry();
        UIBuild.Save(root.gameObject, "ReplayGallery");
    }

    private static ReplayEntryRow BuildReplayEntry()
    {
        RectTransform row = UIBuild.Root("ReplayEntry", new Vector2(1300f, 64f));
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 64f;
        UIBuild.Image(row, UIKit.RowColor);
        ReplayEntryRow view = row.gameObject.AddComponent<ReplayEntryRow>();
        view.text = UIBuild.Text(row, "", 22f, UIKit.TextColor);
        view.text.rectTransform.offsetMin = new Vector2(20f, 0f);
        view.text.rectTransform.offsetMax = new Vector2(-420f, 0f);
        view.text.textWrappingMode = TextWrappingModes.Normal;

        float x = -24f;
        view.delete = ReplayButton(row, ref x, 120f, "DELETE", new Color(1f, 0.4f, 0.4f), out _);
        view.keep = ReplayButton(row, ref x, 130f, "☆ KEEP", UIKit.TextColor, out view.keepLabel);
        view.watch = ReplayButton(row, ref x, 130f, "WATCH", UIKit.Accent, out _);
        return UIBuild.Save<ReplayEntryRow>(view, "ReplayEntry");
    }

    private static Button ReplayButton(RectTransform row, ref float right, float width, string text, Color color, out TMP_Text label)
    {
        RectTransform rect = UIBuild.Rect(text, row, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(right, 0f), new Vector2(width, 44f));
        Image image = UIBuild.Image(rect, new Color(1f, 1f, 1f, 0.06f), true);
        Button button = UIBuild.PlainButton(rect, image);
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1f, 0.85f, 0.6f, 1f);
        button.colors = colors;
        label = UIBuild.Text(rect, text, 20f, color, TextAlignmentOptions.Center);
        right -= width + 10f;
        return button;
    }

    private static void BuildMainMenu()
    {
        Color accent = UIKit.Accent;
        Color textColor = UIKit.TextColor;
        Color disabled = new Color(0.86f, 0.9f, 0.96f, 0.3f);

        GameObject canvasObject = UIBuild.Canvas("MainMenu", 0);
        MainMenuView view = canvasObject.AddComponent<MainMenuView>();
        view.canvas = canvasObject.GetComponent<Canvas>();

        RectTransform backdrop = UIBuild.Fill("Backdrop", canvasObject.transform);
        view.backdrop = backdrop.gameObject.AddComponent<RawImage>();
        view.backdrop.color = Color.black;
        view.backdrop.raycastTarget = false;
        AspectRatioFitter fitter = backdrop.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = 16f / 9f;

        Shade(canvasObject.transform, "SideShade", true, 0.82f, 0.5f);
        Shade(canvasObject.transform, "BottomShade", false, 0.6f, 0.35f);

        RectTransform menu = UIBuild.Fill("Menu", canvasObject.transform);
        view.menuGroup = menu.gameObject.AddComponent<CanvasGroup>();

        view.title = MenuLabel(menu, "Title", "OSIRIS AT WAR", 112f, textColor, new Vector2(140f, -170f));
        view.title.fontStyle = FontStyles.Bold;
        view.title.characterSpacing = 18f;
        view.subtitle = MenuLabel(menu, "Subtitle", "", 64f, accent, new Vector2(146f, -300f));
        view.subtitle.characterSpacing = 30f;
        view.subtitle.gameObject.SetActive(false);

        view.buttons = UIBuild.Fill("Buttons", menu);
        RectTransform rule = UIBuild.Rect("Rule", view.buttons, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(150f, -300f), new Vector2(420f, 2f));
        UIBuild.Image(rule, new Color(accent.r, accent.g, accent.b, 0.6f));

        float y = -380f;
        view.newCampaign = MainButton(view.buttons, "NEW CAMPAIGN", ref y);
        view.continueGame = MainButton(view.buttons, "CONTINUE", ref y);
        view.loadGame = MainButton(view.buttons, "LOAD GAME", ref y);
        view.skirmish = MainButton(view.buttons, "SKIRMISH", ref y);
        view.replays = MainButton(view.buttons, "REPLAYS", ref y);
        view.options = MainButton(view.buttons, "OPTIONS", ref y);
        view.credits = MainButton(view.buttons, "CREDITS", ref y);
        y -= 24f;
        view.quit = MainButton(view.buttons, "QUIT", ref y);

        view.version = MenuLabel(menu, "Version", "v", 22f, disabled, new Vector2(150f, 0f));
        RectTransform versionRect = view.version.rectTransform;
        versionRect.anchorMin = versionRect.anchorMax = versionRect.pivot = Vector2.zero;
        versionRect.anchoredPosition = new Vector2(150f, 40f);

        BuildDifficultyPicker(view, canvasObject.transform);

        RectTransform fade = UIBuild.Fill("Fade", canvasObject.transform);
        view.fade = UIBuild.Image(fade, Color.black);
        UIBuild.Save(canvasObject, "MainMenu");
    }

    private static void BuildDifficultyPicker(MainMenuView view, Transform canvas)
    {
        view.picker = UIBuild.Fill("Difficulty", canvas);
        UIBuild.Image(view.picker, UIKit.Dim, true);

        RectTransform window = UIBuild.Rect("Window", view.picker, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 770f));
        UIBuild.Image(window, UIKit.PanelColor, true);

        RectTransform header = UIBuild.Rect("Header", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 100f));
        TMP_Text heading = UIBuild.Text(header, "CHOOSE DIFFICULTY", 42f, UIKit.TextColor, TextAlignmentOptions.Center);
        heading.characterSpacing = 12f;
        heading.fontStyle = FontStyles.Bold;

        RectTransform list = UIBuild.Rect("Levels", window, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        list.offsetMin = new Vector2(60f, 110f);
        list.offsetMax = new Vector2(-60f, -120f);
        UIBuild.List(list, 18f);

        DifficultyLevel[] levels = { DifficultyLevel.Cadet, DifficultyLevel.Captain, DifficultyLevel.Admiral, DifficultyLevel.GrandAdmiral };
        view.difficultyButtons = new MenuButtonFeel[levels.Length];
        view.difficultyNotes = new TMP_Text[levels.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            view.difficultyButtons[i] = UIBuild.MenuButton(list, Difficulty.DisplayName(levels[i]).ToUpperInvariant(), 38f, new Vector2(780f, 58f));
            RectTransform note = UIBuild.Rect("Note", list, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(780f, 30f));
            note.gameObject.AddComponent<LayoutElement>().preferredHeight = 30f;
            view.difficultyNotes[i] = UIBuild.Text(note, Difficulty.Describe(levels[i]), 22f, UIKit.MutedColor);
            view.difficultyNotes[i].rectTransform.offsetMin = new Vector2(24f, 0f);
        }

        view.pickerBack = BackButton(window, 240f, new Vector2(30f, 24f));
        view.picker.gameObject.SetActive(false);
    }

    private static MenuButtonFeel MainButton(RectTransform parent, string text, ref float y)
    {
        MenuButtonFeel button = UIBuild.MenuButton(parent, text, 40f, new Vector2(520f, 64f));
        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(150f, y);
        button.label.characterSpacing = 8f;
        TMP_Text soon = UIBuild.Text(rect, "SOON", 18f, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.55f));
        soon.name = "Soon";
        RectTransform soonRect = soon.rectTransform;
        soonRect.anchorMin = soonRect.anchorMax = soonRect.pivot = new Vector2(0f, 0.5f);
        soonRect.sizeDelta = new Vector2(120f, 30f);
        soon.gameObject.SetActive(false);
        y -= 74f;
        return button;
    }

    private static TMP_Text MenuLabel(Transform parent, string name, string text, float size, Color color, Vector2 position)
    {
        TMP_Text label = UIBuild.Text(parent, text, size, color);
        label.name = name;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(1200f, size * 1.4f);
        label.alignment = TextAlignmentOptions.TopLeft;
        return label;
    }

    private static void Shade(Transform parent, string name, bool horizontal, float strength, float coverage)
    {
        RectTransform rect = UIBuild.Fill(name, parent);
        rect.anchorMax = horizontal ? new Vector2(coverage, 1f) : new Vector2(1f, coverage);
        RawImage shade = rect.gameObject.AddComponent<RawImage>();
        shade.texture = GradientTexture(name, horizontal, strength);
        shade.raycastTarget = false;
    }

    private static Texture2D GradientTexture(string name, bool horizontal, float strength)
    {
        Directory.CreateDirectory(GeneratedArt);
        string path = $"{GeneratedArt}/Menu{name}.asset";
        const int size = 64;
        Texture2D texture = new Texture2D(horizontal ? size : 1, horizontal ? 1 : size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            name = name
        };
        for (int i = 0; i < size; i++)
        {
            float t = i / (size - 1f);
            Color color = new Color(0f, 0f, 0f, strength * Mathf.Pow(1f - t, 1.6f));
            if (horizontal) texture.SetPixel(i, 0, color);
            else texture.SetPixel(0, i, color);
        }
        texture.Apply();
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(texture, path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
