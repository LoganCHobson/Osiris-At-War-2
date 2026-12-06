using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static partial class UIPrefabBuilder
{
    private static void BuildMap()
    {
        BuildPickBanner();
        BuildGameOutcome();
        BuildFleetPanel();
        TextRowView textRow = BuildTextRow("TextRow", 26f, true);
        BuildProductionWindow(textRow);
        BuildArmyWindow();
        BuildDefensePlanner(textRow);
        BuildStoryCard();
        BuildThinkingOverlay();
    }

    private static void BuildThinkingOverlay()
    {
        GameObject host = new GameObject("ThinkingOverlay");
        ThinkingOverlay overlay = host.AddComponent<ThinkingOverlay>();
        GameObject canvas = UIBuild.Canvas("ThinkingCanvas", 88);
        canvas.transform.SetParent(host.transform, false);

        RectTransform panel = UIBuild.Rect("Panel", canvas.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -130f), new Vector2(520f, 760f));
        UIBuild.Image(panel, new Color(0.03f, 0.05f, 0.09f, 0.86f));
        overlay.panel = panel.gameObject;

        RectTransform head = UIBuild.Rect("Header", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(-28f, 34f));
        overlay.header = UIBuild.Text(head, "GRAND ADMIRAL", 18f, UIKit.Accent, TextAlignmentOptions.MidlineLeft);
        overlay.header.richText = true;
        overlay.header.characterSpacing = 4f;

        RectTransform text = UIBuild.Rect("Body", panel, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(-28f, -64f));
        overlay.body = UIBuild.Text(text, "", 13f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        overlay.body.richText = true;
        overlay.body.textWrappingMode = TextWrappingModes.NoWrap;
        overlay.body.overflowMode = TextOverflowModes.Truncate;

        RectTransform hint = UIBuild.Rect("Hint", panel, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(-28f, 22f));
        UIBuild.Text(hint, "F6 cycles factions, then hides", 12f, UIKit.TextColor, TextAlignmentOptions.MidlineRight);

        GameObject arrows = new GameObject("Arrows");
        arrows.transform.SetParent(host.transform, false);
        GameObject arrowObject = new GameObject("Arrow");
        arrowObject.transform.SetParent(arrows.transform, false);
        LineRenderer arrow = arrowObject.AddComponent<LineRenderer>();
        arrow.sharedMaterial = MapSpriteMaterial();
        arrow.widthMultiplier = 0.18f;
        arrow.positionCount = 3;
        arrow.sortingOrder = 95;
        arrow.numCapVertices = 2;
        arrow.widthCurve = new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0.1f));
        arrow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        arrow.receiveShadows = false;
        overlay.arrowTemplate = arrow;

        overlay.panel.SetActive(false);
        UIBuild.Save(host, "ThinkingOverlay");
    }

    private static void BuildStoryCard()
    {
        GameObject host = new GameObject("StoryCard");
        StoryCard card = host.AddComponent<StoryCard>();
        card.voice = host.AddComponent<AudioSource>();
        card.voice.playOnAwake = false;
        card.voice.spatialBlend = 0f;
        card.voice.ignoreListenerVolume = true;

        GameObject canvas = UIBuild.Canvas("StoryCanvas", 990);
        canvas.transform.SetParent(host.transform, false);
        card.root = canvas;
        card.group = canvas.AddComponent<CanvasGroup>();

        RectTransform stage = UIBuild.Fill("Stage", canvas.transform);
        UIBuild.Image(stage, Color.black, true);
        stage.gameObject.AddComponent<RectMask2D>();

        string[] names = { "Background", "Midground", "Foreground" };
        card.layers = new RawImage[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            RectTransform layer = UIBuild.Rect(names[i], stage, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2112f, 1188f));
            card.layers[i] = layer.gameObject.AddComponent<RawImage>();
            card.layers[i].raycastTarget = false;
        }

        RectTransform moteLayer = UIBuild.Fill("Motes", stage);
        card.motes = new Image[32];
        for (int i = 0; i < card.motes.Length; i++)
        {
            float size = 3f + (i % 4) * 1.5f;
            RectTransform mote = UIBuild.Rect($"Mote{i}", moteLayer, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            card.motes[i] = UIBuild.Image(mote, new Color(1f, 0.86f, 0.6f, 0.4f));
        }

        RectTransform vignette = UIBuild.Rect("Band", stage, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 330f));
        UIBuild.Image(vignette, new Color(0f, 0f, 0f, 0.62f));

        RectTransform titleArea = UIBuild.Rect("Title", stage, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 210f), new Vector2(-240f, 90f));
        card.title = UIBuild.Text(titleArea, "", 58f, UIKit.Accent, TextAlignmentOptions.BottomLeft);
        card.title.characterSpacing = 18f;
        card.title.fontStyle = FontStyles.Bold;

        RectTransform captionArea = UIBuild.Rect("Caption", stage, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(-240f, 130f));
        card.caption = UIBuild.Text(captionArea, "", 26f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        card.caption.textWrappingMode = TextWrappingModes.Normal;

        RectTransform hint = UIBuild.Rect("SkipHint", stage, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 24f), new Vector2(420f, 30f));
        card.skipHint = UIBuild.Text(hint, "Click or Esc to continue", 16f, UIKit.TextColor, TextAlignmentOptions.BottomRight);

        canvas.SetActive(false);
        UIBuild.Save(host, "StoryCard");
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static TextRowView BuildTextRow(string name, float height, bool background)
    {
        RectTransform row = UIBuild.Root(name, new Vector2(400f, height));
        TextRowView view = row.gameObject.AddComponent<TextRowView>();
        view.background = UIBuild.Image(row, UIKit.RowColor);
        view.background.enabled = background;
        view.layout = row.gameObject.AddComponent<LayoutElement>();
        view.layout.preferredHeight = height;
        view.label = UIBuild.Text(row, "", 16f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        view.label.rectTransform.offsetMin = new Vector2(12f, 0f);
        view.label.rectTransform.offsetMax = new Vector2(-8f, 0f);
        view.label.textWrappingMode = TextWrappingModes.Normal;
        view.label.overflowMode = TextOverflowModes.Ellipsis;
        view.label.richText = true;
        return UIBuild.Save<TextRowView>(view, name);
    }

    private static PillButtonView BuildListButton(string name, float fontSize, float height)
    {
        PillButtonView button = UIBuild.Pill(null, name, fontSize, new Vector2(240f, height));
        button.name = name;
        button.label.alignment = TextAlignmentOptions.MidlineLeft;
        button.label.rectTransform.offsetMin = new Vector2(12f, 0f);
        button.label.color = UIKit.TextColor;
        button.label.richText = true;
        button.background.color = UIKit.RowColor;
        return UIBuild.Save<PillButtonView>(button, name);
    }

    private static void BuildPickBanner()
    {
        GameObject canvas = UIBuild.Canvas("PlanetPickBanner", 85);
        LabelView view = canvas.AddComponent<LabelView>();
        RectTransform bar = UIBuild.Rect("PickBanner", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(760f, 74f));
        UIBuild.Image(bar, new Color(0.05f, 0.07f, 0.11f, 0.9f));
        view.label = UIBuild.Text(bar, "", 24f, Color.white, TextAlignmentOptions.Center);
        view.label.richText = true;
        UIBuild.Save(canvas, "PlanetPickBanner");
    }

    private static void BuildGameOutcome()
    {
        GameObject host = new GameObject("GameOutcome");
        GameOutcome outcome = host.AddComponent<GameOutcome>();
        GameOutcomeView view = host.AddComponent<GameOutcomeView>();
        outcome.view = view;
        GameObject canvas = UIBuild.Canvas("OutcomeCanvas", 950);
        canvas.transform.SetParent(host.transform, false);
        view.canvas = canvas;

        RectTransform root = UIBuild.Fill("Outcome", canvas.transform);
        UIBuild.Image(root, UIKit.Dim, true);
        view.window = UIBuild.Rect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 440f));
        UIBuild.Image(view.window, UIKit.PanelColor, true);

        RectTransform header = UIBuild.Rect("Header", view.window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(0f, 110f));
        view.title = UIBuild.Text(header, "VICTORY", 64f, UIKit.Accent, TextAlignmentOptions.Center);
        view.title.characterSpacing = 22f;
        view.title.fontStyle = FontStyles.Bold;

        RectTransform rule = UIBuild.Rect("Rule", view.window, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -135f), new Vector2(340f, 2f));
        view.rule = UIBuild.Image(rule, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.6f));

        RectTransform textArea = UIBuild.Rect("Reason", view.window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -155f), new Vector2(-80f, 90f));
        view.reason = UIBuild.Text(textArea, "", 28f, UIKit.TextColor, TextAlignmentOptions.Center);
        view.reason.textWrappingMode = TextWrappingModes.Normal;

        RectTransform list = UIBuild.Rect("Buttons", view.window, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(380f, 140f));
        UIBuild.List(list, 10f);
        view.keepPlaying = UIBuild.MenuButton(list, "KEEP PLAYING", 32f, new Vector2(380f, 62f));
        view.loadGame = UIBuild.MenuButton(list, "LOAD GAME", 32f, new Vector2(380f, 62f));
        view.mainMenu = UIBuild.MenuButton(list, "MAIN MENU", 32f, new Vector2(380f, 62f));
        canvas.SetActive(false);
        UIBuild.Save(host, "GameOutcome");
    }

    private static void BuildFleetPanel()
    {
        GameObject canvas = UIBuild.Canvas("FleetPanel", 39);
        FleetPanelView view = canvas.AddComponent<FleetPanelView>();

        view.band = UIBuild.Rect("Fleets", canvas.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f + 336f + 10f), new Vector2(-40f, 250f));
        UIBuild.Image(view.band, UIKit.PanelColor, true);
        RectTransform rule = UIBuild.Rect("Rule", view.band, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f));
        UIBuild.Image(rule, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.55f));

        view.lanes = UIBuild.Fill("Lanes", view.band);
        HorizontalLayoutGroup layout = view.lanes.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        view.dividerPrefab = BuildFleetDivider();
        view.tilePrefab = BuildShipTile();
        view.lanePrefab = BuildFleetLane();
        view.band.gameObject.SetActive(false);
        UIBuild.Save(canvas, "FleetPanel");
    }

    private static GameObject BuildFleetDivider()
    {
        RectTransform holder = UIBuild.Root("FleetDivider", new Vector2(1f, 250f));
        holder.gameObject.AddComponent<LayoutElement>().preferredWidth = 1f;
        RectTransform line = UIBuild.Rect("Line", holder, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, -32f));
        UIBuild.Image(line, new Color(1f, 1f, 1f, 0.08f));
        return UIBuild.Save(holder.gameObject, "FleetDivider");
    }

    private static FleetRowUI BuildFleetLane()
    {
        RectTransform lane = UIBuild.Root("FleetLane", new Vector2(400f, 250f));
        lane.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        UIBuild.Image(lane, new Color(0f, 0f, 0f, 0.01f), true);
        FleetRowUI row = lane.gameObject.AddComponent<FleetRowUI>();

        row.heading = UIBuild.Text(lane, "FLEET 1", 15f, UIKit.MutedColor, TextAlignmentOptions.TopLeft);
        row.heading.characterSpacing = 8f;
        row.heading.rectTransform.offsetMin = new Vector2(20f, 0f);
        row.heading.rectTransform.offsetMax = new Vector2(-20f, -14f);

        row.empty = UIBuild.Text(lane, "Empty lane", 19f, UIKit.MutedColor, TextAlignmentOptions.Center);
        row.empty.rectTransform.offsetMax = new Vector2(0f, -20f);

        row.owner = UIBuild.Text(lane, "", 14f, UIKit.MutedColor, TextAlignmentOptions.TopRight);
        row.owner.characterSpacing = 4f;
        row.owner.rectTransform.offsetMin = new Vector2(20f, 0f);
        row.owner.rectTransform.offsetMax = new Vector2(-20f, -15f);

        row.summary = UIBuild.Text(lane, "", 18f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        row.summary.richText = true;
        row.summary.rectTransform.offsetMin = new Vector2(20f, 0f);
        row.summary.rectTransform.offsetMax = new Vector2(-20f, -38f);

        row.status = UIBuild.Text(lane, "", 15f, UIKit.MutedColor, TextAlignmentOptions.TopRight);
        row.status.rectTransform.offsetMin = new Vector2(20f, 0f);
        row.status.rectTransform.offsetMax = new Vector2(-20f, -40f);

        RectTransform viewport = UIBuild.Rect("Ships", lane, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        viewport.offsetMin = new Vector2(16f, 12f);
        viewport.offsetMax = new Vector2(-16f, -72f);
        viewport.gameObject.AddComponent<RectMask2D>();
        row.ships = viewport.gameObject;

        row.tiles = UIBuild.Rect("Tiles", viewport, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        GridLayoutGroup grid = row.tiles.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(ShipIconDragHandler.Width, ShipIconDragHandler.Height);
        grid.spacing = new Vector2(8f, 8f);
        row.tiles.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = row.tiles;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;
        return UIBuild.Save<FleetRowUI>(row, "FleetLane");
    }

    private static ShipIconDragHandler BuildShipTile()
    {
        RectTransform rect = UIBuild.Root("ShipTile", new Vector2(ShipIconDragHandler.Width, ShipIconDragHandler.Height));
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        ShipIconDragHandler tile = rect.gameObject.AddComponent<ShipIconDragHandler>();
        tile.background = UIBuild.Image(rect, new Color(1f, 1f, 1f, 0.06f), true);

        RectTransform iconRect = UIBuild.Rect("Icon", rect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(-16f, 56f));
        tile.icon = UIBuild.Image(iconRect, Color.white);
        tile.icon.preserveAspect = true;

        tile.nameLabel = UIBuild.Text(rect, "", 13f, UIKit.TextColor, TextAlignmentOptions.Bottom);
        tile.nameLabel.rectTransform.offsetMin = new Vector2(4f, 6f);
        tile.nameLabel.rectTransform.offsetMax = new Vector2(-4f, 0f);
        tile.nameLabel.overflowMode = TextOverflowModes.Ellipsis;

        RectTransform badge = UIBuild.Rect("Count", rect, Vector2.one, Vector2.one, Vector2.one, new Vector2(-4f, -4f), new Vector2(34f, 22f));
        UIBuild.Image(badge, new Color(0f, 0f, 0f, 0.65f));
        tile.countLabel = UIBuild.Text(badge, "", 15f, UIKit.TextColor, TextAlignmentOptions.Center);
        tile.countLabel.fontStyle = FontStyles.Bold;
        tile.countBadge = badge.gameObject;

        RectTransform lead = UIBuild.Fill("Lead", rect);
        Edge(lead, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f));
        Edge(lead, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 2f));
        Edge(lead, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(2f, 0f));
        Edge(lead, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(2f, 0f));
        TMP_Text tag = UIBuild.Text(lead, "LEAD", 12f, UIKit.Accent, TextAlignmentOptions.TopLeft);
        tag.fontStyle = FontStyles.Bold;
        tag.characterSpacing = 4f;
        tag.rectTransform.offsetMin = new Vector2(6f, 0f);
        tag.rectTransform.offsetMax = new Vector2(0f, -4f);
        tile.leadFrame = lead.gameObject;
        return UIBuild.Save<ShipIconDragHandler>(tile, "ShipTile");
    }

    private static void Edge(RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 size)
    {
        RectTransform edge = UIBuild.Rect("Frame", parent, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), Vector2.zero, size);
        UIBuild.Image(edge, UIKit.Accent);
    }

    private static TMP_Text Note(Transform parent, float size, Color color, float height)
    {
        TMP_Text text = UIBuild.Heading(parent, "");
        text.characterSpacing = 0f;
        text.fontSize = size;
        text.color = color;
        text.richText = true;
        ((RectTransform)text.transform.parent).GetComponent<LayoutElement>().preferredHeight = height;
        return text;
    }

    private static void BuildArmyWindow()
    {
        GameObject host = new GameObject("ArmyWindow");
        GameObject canvas = UIBuild.Canvas("ArmyCanvas", 80);
        canvas.transform.SetParent(host.transform, false);
        ArmyWindow window = host.AddComponent<ArmyWindow>();

        window.hudButton = UIBuild.Pill(canvas.transform, "ARMIES  [O]", 16f, new Vector2(220f, 44f));
        UIBuild.Anchor((RectTransform)window.hudButton.transform, Vector2.one, new Vector2(-16f, -68f));
        window.hudButton.background.color = UIKit.PanelColor;

        RectTransform shade = UIBuild.Fill("Shade", canvas.transform);
        UIBuild.Image(shade, new Color(0f, 0f, 0f, 0.45f), true);
        window.window = shade;

        RectTransform panel = UIBuild.Rect("Armies", shade, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1260f, 720f));
        UIBuild.Image(panel, UIKit.PanelColor, true);
        RectTransform rule = UIBuild.Rect("Rule", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f));
        UIBuild.Image(rule, UIKit.Accent);

        TMP_Text title = UIBuild.Text(panel, "ARMY PRODUCTION", 28f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        title.characterSpacing = 10f;
        title.rectTransform.offsetMin = new Vector2(28f, 0f);
        title.rectTransform.offsetMax = new Vector2(0f, -18f);

        window.closeButton = UIBuild.Pill(panel, "CLOSE  [ESC]", 15f, new Vector2(150f, 38f));
        UIBuild.Anchor((RectTransform)window.closeButton.transform, Vector2.one, new Vector2(-20f, -16f));

        RectTransform left = UIBuild.Column(panel, 28f, 270f, 76f, 24f, 8f);
        UIBuild.Heading(left, "ARMY DESIGNS");
        window.designList = UIBuild.ScrollList(UIBuild.Flexible(left, 200f), 6f);
        window.newDesignButton = UIBuild.Pill(left, "NEW DESIGN", 15f, new Vector2(0f, 40f));
        window.deleteDesignButton = UIBuild.Pill(left, "DELETE DESIGN", 15f, new Vector2(0f, 40f));

        RectTransform centre = UIBuild.Column(panel, 322f, 470f, 76f, 24f, 8f);
        UIBuild.Heading(centre, "DESIGNER");
        window.nameField = UIBuild.InputField(centre, "Army name", 42f);
        window.regimentList = UIBuild.ScrollList(UIBuild.Flexible(centre, 260f), 4f);
        window.totals = Note(centre, 15f, UIKit.MutedColor, 26f);
        window.saveDesignButton = UIBuild.Pill(centre, "SAVE DESIGN", 15f, new Vector2(0f, 40f));

        RectTransform right = UIBuild.Column(panel, 816f, 416f, 76f, 24f, 8f);
        UIBuild.Heading(right, "ORDER");
        window.destinationButton = UIBuild.Pill(right, "DELIVER TO", 15f, new Vector2(0f, 48f));
        window.worldCycler = UIBuild.CyclerRow(right, "TRAIN AT", 48f);
        window.orderButton = UIBuild.Pill(right, "ORDER ARMY", 17f, new Vector2(0f, 48f));
        window.orderResult = Note(right, 14f, UIKit.TextColor, 40f);
        window.orderResult.textWrappingMode = TextWrappingModes.Normal;

        UIBuild.Heading(right, "TRAINING WORLDS");
        window.worldList = UIBuild.ScrollList(UIBuild.Flexible(right, 220f), 4f);

        window.designRowPrefab = BuildListButton("ArmyDesignRow", 17f, 40f);
        window.regimentRowPrefab = BuildProductionShipRow();
        window.worldRowPrefab = BuildTextRow("TrainingWorldRow", 58f, true);
        shade.gameObject.SetActive(false);
        UIBuild.Save(host, "ArmyWindow");
    }

    private static void BuildProductionWindow(TextRowView textRow)
    {
        GameObject host = new GameObject("ProductionWindow");
        GameObject canvas = UIBuild.Canvas("ProductionCanvas", 80);
        canvas.transform.SetParent(host.transform, false);
        ProductionWindow window = host.AddComponent<ProductionWindow>();

        window.hudButton = UIBuild.Pill(canvas.transform, "PRODUCTION  [P]", 16f, new Vector2(220f, 44f));
        UIBuild.Anchor((RectTransform)window.hudButton.transform, Vector2.one, new Vector2(-16f, -16f));
        window.hudButton.background.color = UIKit.PanelColor;

        RectTransform shade = UIBuild.Fill("Shade", canvas.transform);
        UIBuild.Image(shade, new Color(0f, 0f, 0f, 0.45f), true);
        window.window = shade;

        RectTransform panel = UIBuild.Rect("Production", shade, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1260f, 720f));
        UIBuild.Image(panel, UIKit.PanelColor, true);
        RectTransform rule = UIBuild.Rect("Rule", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f));
        UIBuild.Image(rule, UIKit.Accent);

        TMP_Text title = UIBuild.Text(panel, "PRODUCTION", 28f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        title.characterSpacing = 10f;
        title.rectTransform.offsetMin = new Vector2(28f, 0f);
        title.rectTransform.offsetMax = new Vector2(0f, -18f);

        window.closeButton = UIBuild.Pill(panel, "CLOSE  [ESC]", 15f, new Vector2(150f, 38f));
        UIBuild.Anchor((RectTransform)window.closeButton.transform, Vector2.one, new Vector2(-20f, -16f));

        RectTransform left = UIBuild.Column(panel, 28f, 270f, 76f, 24f, 8f);
        UIBuild.Heading(left, "FLEET DESIGNS");
        window.designList = UIBuild.ScrollList(UIBuild.Flexible(left, 200f), 6f);
        window.newDesignButton = UIBuild.Pill(left, "NEW DESIGN", 15f, new Vector2(0f, 40f));
        window.deleteDesignButton = UIBuild.Pill(left, "DELETE DESIGN", 15f, new Vector2(0f, 40f));

        RectTransform centre = UIBuild.Column(panel, 322f, 470f, 76f, 24f, 8f);
        UIBuild.Heading(centre, "DESIGNER");
        window.nameField = UIBuild.InputField(centre, "Fleet name", 42f);
        window.shipList = UIBuild.ScrollList(UIBuild.Flexible(centre, 260f), 4f);
        window.totals = Note(centre, 15f, UIKit.MutedColor, 26f);
        window.saveDesignButton = UIBuild.Pill(centre, "SAVE DESIGN", 15f, new Vector2(0f, 40f));

        RectTransform right = UIBuild.Column(panel, 816f, 416f, 76f, 24f, 8f);
        UIBuild.Heading(right, "ORDER");
        window.destinationButton = UIBuild.Pill(right, "DELIVER TO", 15f, new Vector2(0f, 48f));
        window.yardCycler = UIBuild.CyclerRow(right, "BUILD AT", 48f);
        window.orderButton = UIBuild.Pill(right, "ORDER FLEET", 17f, new Vector2(0f, 48f));

        RectTransform standingRow = UIBuild.Rect("Standing", right, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 38f));
        standingRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
        HorizontalLayoutGroup standingLayout = standingRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        standingLayout.spacing = 6f;
        standingLayout.childControlWidth = true;
        standingLayout.childControlHeight = true;
        standingLayout.childForceExpandWidth = true;
        window.keepToppedButton = UIBuild.Pill(standingRow, "KEEP TOPPED UP", 14f, new Vector2(205f, 38f));
        window.clearStandingButton = UIBuild.Pill(standingRow, "CLEAR STANDING", 14f, new Vector2(205f, 38f));
        window.standingLabel = Note(right, 13f, UIKit.MutedColor, 26f);
        window.orderResult = Note(right, 14f, UIKit.TextColor, 40f);
        window.orderResult.textWrappingMode = TextWrappingModes.Normal;

        UIBuild.Heading(right, "SHIPYARDS");
        window.yardList = UIBuild.ScrollList(UIBuild.Flexible(right, 160f), 4f);

        window.designRowPrefab = BuildListButton("DesignRow", 17f, 40f);
        window.shipRowPrefab = BuildProductionShipRow();
        window.yardRowPrefab = BuildTextRow("YardRow", 58f, true);
        shade.gameObject.SetActive(false);
        UIBuild.Save(host, "ProductionWindow");
    }

    private static ProductionShipRow BuildProductionShipRow()
    {
        RectTransform row = UIBuild.Root("ProductionShipRow", new Vector2(470f, 52f));
        UIBuild.Image(row, UIKit.RowColor);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
        ProductionShipRow view = row.gameObject.AddComponent<ProductionShipRow>();

        RectTransform iconRect = UIBuild.Rect("Icon", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(44f, 44f));
        view.icon = UIBuild.Image(iconRect, Color.white);
        view.icon.preserveAspect = true;

        view.title = UIBuild.Text(row, "", 17f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        view.title.rectTransform.offsetMin = new Vector2(62f, 0f);
        view.title.rectTransform.offsetMax = new Vector2(-150f, 0f);

        RectTransform controls = UIBuild.Rect("Count", row, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(136f, 36f));
        HorizontalLayoutGroup layout = controls.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 4f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        view.minus = UIBuild.Pill(controls, "-", 20f, new Vector2(36f, 36f));
        RectTransform countRect = UIBuild.Rect("Value", controls, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56f, 36f));
        countRect.gameObject.AddComponent<LayoutElement>().preferredWidth = 56f;
        view.count = UIBuild.Text(countRect, "0", 20f, UIKit.TextColor, TextAlignmentOptions.Center);
        view.plus = UIBuild.Pill(controls, "+", 20f, new Vector2(36f, 36f));
        return UIBuild.Save<ProductionShipRow>(view, "ProductionShipRow");
    }

    private static void BuildDefensePlanner(TextRowView textRow)
    {
        GameObject host = new GameObject("DefensePlanner");
        GameObject canvas = UIBuild.Canvas("DefensePlannerCanvas", 81);
        canvas.transform.SetParent(host.transform, false);
        DefensePlanner planner = host.AddComponent<DefensePlanner>();
        float fieldHeight = DefensePlanner.FieldHeight;
        const float fieldWidth = DefensePlanner.FieldWidth;

        planner.shade = UIBuild.Fill("Shade", canvas.transform);
        UIBuild.Image(planner.shade, new Color(0f, 0f, 0f, 0.5f), true);

        RectTransform panel = UIBuild.Rect("DefensePlanner", planner.shade, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1260f, 720f));
        UIBuild.Image(panel, UIKit.PanelColor, true);
        RectTransform rule = UIBuild.Rect("Rule", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f));
        UIBuild.Image(rule, UIKit.Accent);

        planner.title = UIBuild.Text(panel, "DEFENSE LAYOUT", 26f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        planner.title.characterSpacing = 8f;
        planner.title.rectTransform.offsetMin = new Vector2(28f, 0f);
        planner.title.rectTransform.offsetMax = new Vector2(-200f, -18f);

        planner.closeButton = UIBuild.Pill(panel, "CLOSE  [ESC]", 15f, new Vector2(150f, 38f));
        UIBuild.Anchor((RectTransform)planner.closeButton.transform, Vector2.one, new Vector2(-20f, -16f));

        RectTransform left = UIBuild.Column(panel, 28f, 220f, 76f, 24f, 8f);
        UIBuild.Heading(left, "LAYOUTS");
        planner.layoutList = UIBuild.ScrollList(UIBuild.Flexible(left, 200f), 5f);
        planner.nameField = UIBuild.InputField(left, "Layout name", 40f);
        planner.saveButton = UIBuild.Pill(left, "SAVE LAYOUT", 15f, new Vector2(0f, 38f));
        planner.deleteButton = UIBuild.Pill(left, "DELETE LAYOUT", 15f, new Vector2(0f, 38f));

        RectTransform field = UIBuild.Rect("Field", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(272f, -96f), new Vector2(fieldWidth, fieldHeight));
        planner.field = field;
        UIBuild.Image(field, new Color(0.02f, 0.03f, 0.06f, 1f), true);
        field.gameObject.AddComponent<DefenseFieldClick>().planner = planner;

        Rect area = DefenseFormation.Area;
        Color line = new Color(1f, 1f, 1f, 0.05f);
        for (float x = Mathf.Ceil(area.xMin / 100f) * 100f; x <= area.xMax; x += 100f)
        {
            RectTransform v = UIBuild.Rect("V", field, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(DefensePlanner.ToField(x, 0f).x, 0f), new Vector2(x == 0f ? 2f : 1f, 0f));
            UIBuild.Image(v, x == 0f ? new Color(1f, 1f, 1f, 0.1f) : line);
        }
        for (float z = Mathf.Ceil(area.yMin / 100f) * 100f; z <= area.yMax; z += 100f)
        {
            RectTransform h = UIBuild.Rect("H", field, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, DefensePlanner.ToField(0f, z).y), new Vector2(0f, z == 0f ? 2f : 1f));
            UIBuild.Image(h, z == 0f ? new Color(1f, 1f, 1f, 0.1f) : line);
        }

        planner.markers = UIBuild.Fill("Markers", field);

        TMP_Text enemy = UIBuild.Text(field, "ENEMY ARRIVES", 13f, new Color(1f, 0.45f, 0.4f, 0.8f), TextAlignmentOptions.Top);
        enemy.characterSpacing = 8f;
        enemy.rectTransform.offsetMax = new Vector2(0f, -6f);

        RectTransform home = UIBuild.Rect("Home", field, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), DefensePlanner.ToField(0f, -60f), new Vector2(120f, 30f));
        UIBuild.Image(home, new Color(1f, 1f, 1f, 0.08f));
        UIBuild.Text(home, "STATION / YARD", 11f, UIKit.MutedColor, TextAlignmentOptions.Center).characterSpacing = 4f;

        TMP_Text help = UIBuild.Text(panel, "Click to place  ·  Drag to move  ·  Mouse wheel over a marker sets its height  ·  Right-click to remove", 14f, UIKit.MutedColor, TextAlignmentOptions.TopLeft);
        Place(help.rectTransform, new Vector2(0f, 1f), new Vector2(272f, -96f - fieldHeight - 10f), new Vector2(fieldWidth, 22f));

        planner.status = UIBuild.Text(panel, "", 15f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        Place(planner.status.rectTransform, new Vector2(0f, 1f), new Vector2(272f, -96f - fieldHeight - 36f), new Vector2(fieldWidth, 24f));

        RectTransform right = UIBuild.Column(panel, 1012f, 220f, 76f, 24f, 6f);
        UIBuild.Heading(right, "PLACE");
        planner.palette = UIBuild.ScrollList(UIBuild.Flexible(right, 200f), 5f);
        planner.clearButton = UIBuild.Pill(right, "CLEAR FIELD", 15f, new Vector2(0f, 36f));
        UIBuild.Heading(right, "USE THIS LAYOUT");
        planner.useHereButton = UIBuild.Pill(right, "AT THIS PLANET", 15f, new Vector2(0f, 40f));
        planner.useEverywhereButton = UIBuild.Pill(right, "AT ALL PLANETS", 15f, new Vector2(0f, 40f));

        planner.layoutRowPrefab = BuildListButton("LayoutRow", 16f, 38f);
        PillButtonView tool = UIBuild.Pill(null, "Tool", 15f, new Vector2(220f, 36f));
        tool.name = "DefenseTool";
        planner.toolPrefab = UIBuild.Save<PillButtonView>(tool, "DefenseTool");
        planner.headingPrefab = BuildHeadingRow();
        planner.markerPrefab = BuildDefenseMarker();
        planner.shade.gameObject.SetActive(false);
        UIBuild.Save(host, "DefensePlanner");
    }

    private static TextRowView BuildHeadingRow()
    {
        RectTransform rect = UIBuild.Root("HeadingRow", new Vector2(220f, 26f));
        TextRowView view = rect.gameObject.AddComponent<TextRowView>();
        view.layout = rect.gameObject.AddComponent<LayoutElement>();
        view.layout.preferredHeight = 26f;
        view.label = UIBuild.Text(rect, "", 15f, UIKit.MutedColor, TextAlignmentOptions.BottomLeft);
        view.label.characterSpacing = 8f;
        return UIBuild.Save<TextRowView>(view, "HeadingRow");
    }

    private static DefenseMarker BuildDefenseMarker()
    {
        RectTransform marker = UIBuild.Root("DefenseMarker", new Vector2(28f, 28f));
        marker.anchorMin = marker.anchorMax = marker.pivot = new Vector2(0.5f, 0.5f);
        DefenseMarker view = marker.gameObject.AddComponent<DefenseMarker>();
        view.background = UIBuild.Image(marker, UIKit.Accent, true);

        RectTransform iconRect = UIBuild.Fill("Icon", marker);
        iconRect.offsetMin = new Vector2(2f, 2f);
        iconRect.offsetMax = new Vector2(-2f, -2f);
        view.icon = UIBuild.Image(iconRect, Color.white);
        view.icon.preserveAspect = true;

        view.letter = UIBuild.Text(marker, "C", 15f, new Color(0.05f, 0.07f, 0.1f), TextAlignmentOptions.Center);
        view.letter.fontStyle = FontStyles.Bold;

        RectTransform tagRect = UIBuild.Rect("Height", marker, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -1f), new Vector2(44f, 16f));
        view.heightTag = UIBuild.Text(tagRect, "", 11f, new Color(0.45f, 0.9f, 1f), TextAlignmentOptions.Center);
        return UIBuild.Save<DefenseMarker>(view, "DefenseMarker");
    }
}
