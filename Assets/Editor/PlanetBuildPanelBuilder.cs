using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class PlanetBuildPanelBuilder
{
    private const string Folder = "Assets/Prefabs/UI/Map";
    private const string CardPath = Folder + "/BuildCard.prefab";
    private const string QueueRowPath = Folder + "/BuildQueueRow.prefab";
    private const string PanelPath = Folder + "/PlanetBuildCanvas.prefab";
    private const string MapScene = "Assets/Scenes/GalacticMap.unity";

    private const float DockHeight = 336f;
    private const float LeftWidth = 340f;
    private const float RightWidth = 380f;
    private static readonly Color Warning = new Color(1f, 0.45f, 0.4f);

    [MenuItem("Osiris/UI/Build Planet Build Panel")]
    public static void Build()
    {
        Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();

        BuildCard card = Save(BuildCardPrefab(), CardPath).GetComponent<BuildCard>();
        BuildQueueRow row = Save(BuildQueueRowPrefab(), QueueRowPath).GetComponent<BuildQueueRow>();
        GameObject panel = Save(BuildPanel(card, row), PanelPath);

        EditorSceneManager.OpenScene(MapScene, OpenSceneMode.Single);
        bool hasNew = false;
        foreach (PlanetBuildPanel existing in Object.FindObjectsByType<PlanetBuildPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (PrefabUtility.GetCorrespondingObjectFromSource(existing.gameObject) != null) { hasNew = true; continue; }
            foreach (string old in new[] { "BuildingPanel", "PlanetName", "Money" })
            {
                Transform stale = existing.transform.Find(old);
                if (stale != null) Object.DestroyImmediate(stale.gameObject);
            }
            Object.DestroyImmediate(existing);
        }
        RemoveRetiredObjects();
        if (!hasNew) PrefabUtility.InstantiatePrefab(panel);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
    }

    private static readonly ulong[] RetiredObjects = { 1122129736UL, 1351180239UL, 68737837UL };

    private static void RemoveRetiredObjects()
    {
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (go == null) continue;
            if (PrefabUtility.IsPrefabAssetMissing(go) && PrefabUtility.IsOutermostPrefabInstanceRoot(go)) { Object.DestroyImmediate(go); continue; }
            if (PrefabUtility.IsPartOfPrefabInstance(go)) continue;
            ulong id = GlobalObjectId.GetGlobalObjectIdSlow(go).targetObjectId;
            if (System.Array.IndexOf(RetiredObjects, id) >= 0) Object.DestroyImmediate(go);
        }
    }

    public static void RunBatch()
    {
        Build();
        GroundWarSetup.BuildGlobeView();
    }

    private static GameObject Save(GameObject root, string path)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildCardPrefab()
    {
        RectTransform rect = UIBuild.Rect("BuildCard", null, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(184f, 300f));
        LayoutElement layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = 184f;
        layout.flexibleHeight = 1f;

        BuildCard card = rect.gameObject.AddComponent<BuildCard>();
        card.background = UIBuild.Image(rect, new Color(1f, 1f, 1f, 0.05f), true);

        RectTransform content = UIBuild.Fill("Body", rect);
        card.body = content.gameObject.AddComponent<CanvasGroup>();
        card.body.blocksRaycasts = false;

        RectTransform iconArea = UIBuild.Rect("Icon", content, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(-24f, 112f));
        card.icon = UIBuild.Image(iconArea, Color.white);
        card.icon.preserveAspect = true;
        card.glyph = UIBuild.Text(iconArea, "", 44f, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.7f), TextAlignmentOptions.Center);
        card.glyph.fontStyle = FontStyles.Bold;
        card.glyph.characterSpacing = 10f;

        card.title = UIBuild.Text(content, "", 22f, UIKit.TextColor);
        card.title.fontStyle = FontStyles.Bold;
        Place(card.title, 136f, 30f);
        card.title.enableAutoSizing = true;
        card.title.fontSizeMin = 15f;
        card.title.fontSizeMax = 22f;

        card.role = UIBuild.Text(content, "", 15f, UIKit.MutedColor);
        Place(card.role, 166f, 40f);
        card.role.textWrappingMode = TextWrappingModes.Normal;
        card.role.alignment = TextAlignmentOptions.TopLeft;

        RectTransform strip = UIBuild.Rect("Price", content, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 40f));
        UIBuild.Image(strip, new Color(0f, 0f, 0f, 0.25f));
        card.price = UIBuild.Text(strip, "", 17f, UIKit.TextColor);
        card.price.rectTransform.offsetMin = new Vector2(12f, 0f);
        card.price.rectTransform.offsetMax = new Vector2(-12f, 0f);
        card.price.richText = true;

        card.hoverBar = UIBuild.Rect("Hover", rect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 3f));
        UIBuild.Image(card.hoverBar, UIKit.Accent);
        card.hoverBar.gameObject.SetActive(false);
        return rect.gameObject;
    }

    private static void Place(TMP_Text text, float top, float height)
    {
        RectTransform rect = text.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -top);
        rect.sizeDelta = new Vector2(-24f, height);
    }

    private static GameObject BuildQueueRowPrefab()
    {
        RectTransform root = UIBuild.Rect("BuildQueueRow", null, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 50f));
        UIBuild.Image(root, UIKit.RowColor);
        root.gameObject.AddComponent<LayoutElement>().preferredHeight = 50f;
        BuildQueueRow row = root.gameObject.AddComponent<BuildQueueRow>();

        RectTransform iconRect = UIBuild.Rect("Icon", root, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(44f, 40f));
        row.icon = UIBuild.Image(iconRect, Color.white);
        row.icon.preserveAspect = true;
        row.glyph = UIBuild.Text(iconRect, "", 14f, UIKit.Accent, TextAlignmentOptions.Center);
        row.glyph.fontStyle = FontStyles.Bold;

        row.title = UIBuild.Text(root, "", 19f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        row.title.rectTransform.offsetMin = new Vector2(62f, 0f);
        row.title.rectTransform.offsetMax = new Vector2(-52f, -6f);
        row.title.richText = true;

        row.time = UIBuild.Text(root, "", 16f, UIKit.MutedColor, TextAlignmentOptions.BottomRight);
        row.time.rectTransform.offsetMin = new Vector2(62f, 6f);
        row.time.rectTransform.offsetMax = new Vector2(-52f, 0f);

        row.progressTrack = UIBuild.Rect("Progress", root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(62f, 11f), new Vector2(-62f - 52f - 70f, 6f));
        UIBuild.Image(row.progressTrack, new Color(1f, 1f, 1f, 0.12f));
        row.progressFill = UIBuild.Rect("Fill", row.progressTrack, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        UIBuild.Image(row.progressFill, UIKit.Accent);

        RectTransform cancel = UIBuild.Rect("Cancel", root, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(36f, 36f));
        Image cancelBackground = UIBuild.Image(cancel, new Color(1f, 1f, 1f, 0.06f), true);
        UIBuild.Text(cancel, "×", 26f, Warning, TextAlignmentOptions.Center);
        Button button = cancel.gameObject.AddComponent<Button>();
        button.targetGraphic = cancelBackground;
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1f, 1f, 1f, 3f);
        button.colors = colors;
        row.cancelButton = button;
        return root.gameObject;
    }

    private static GameObject BuildPanel(BuildCard cardPrefab, BuildQueueRow rowPrefab)
    {
        GameObject root = new GameObject("PlanetBuildCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        PlanetBuildPanel panel = root.AddComponent<PlanetBuildPanel>();
        panel.canvas = canvas;
        panel.cardPrefab = cardPrefab;
        panel.queueRowPrefab = rowPrefab;

        RectTransform dock = UIBuild.Rect("BuildMenu", root.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(-40f, DockHeight));
        UIBuild.Image(dock, UIKit.PanelColor, true);
        RectTransform rule = UIBuild.Rect("Rule", dock, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f));
        UIBuild.Image(rule, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.55f));
        panel.dock = dock;

        BuildPlanetColumn(panel, dock);
        BuildCentre(panel, dock);
        BuildQueueColumn(panel, dock);
        BuildTooltip(panel, root.transform);
        BuildActions(panel, dock);
        return root;
    }

    private static RectTransform SideColumn(RectTransform dock, string name, bool right, float width)
    {
        float x = right ? 1f : 0f;
        return UIBuild.Rect(name, dock, new Vector2(x, 0f), new Vector2(x, 1f), new Vector2(x, 0.5f), Vector2.zero, new Vector2(width, 0f));
    }

    private static TMP_Text TopLabel(Transform parent, float size, Color color, float top, float height)
    {
        TMP_Text label = UIBuild.Text(parent, "", size, color, TextAlignmentOptions.TopLeft);
        RectTransform rect = label.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(4f, -top);
        rect.sizeDelta = new Vector2(-40f, height);
        return label;
    }

    private static TMP_Text Heading(Transform parent, string text, Vector2 position)
    {
        TMP_Text heading = UIBuild.Text(parent, text, 16f, UIKit.MutedColor, TextAlignmentOptions.TopLeft);
        heading.characterSpacing = 8f;
        RectTransform rect = heading.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(300f, 24f);
        return heading;
    }

    private static void Divider(RectTransform parent, bool rightEdge)
    {
        float x = rightEdge ? 1f : 0f;
        RectTransform line = UIBuild.Rect("Divider", parent, new Vector2(x, 0f), new Vector2(x, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1f, -32f));
        UIBuild.Image(line, new Color(1f, 1f, 1f, 0.08f));
    }

    private static void BuildPlanetColumn(PlanetBuildPanel panel, RectTransform dock)
    {
        RectTransform column = SideColumn(dock, "Planet", false, LeftWidth);
        Divider(column, true);

        panel.planetName = TopLabel(column, 32f, UIKit.TextColor, 14f, 44f);
        panel.planetName.fontStyle = FontStyles.Bold;
        panel.planetName.enableAutoSizing = true;
        panel.planetName.fontSizeMin = 20f;
        panel.planetName.fontSizeMax = 32f;

        panel.ownerName = TopLabel(column, 16f, UIKit.MutedColor, 60f, 24f);
        panel.ownerName.characterSpacing = 6f;

        panel.structuresHeading = Heading(column, "STRUCTURES", new Vector2(24f, -100f));

        RectTransform list = RowList(column, "Structures", 4);
        panel.structureList = list.gameObject;
        panel.taxOfficeRow = StructureRow(list, "Tax Office");
        panel.shipyardRow = StructureRow(list, "Capital Shipyard");
        panel.battleStationRow = StructureRow(list, "Battle Station");
        panel.minefieldRow = StructureRow(list, "Minefield");

        RectTransform ground = RowList(column, "Ground");
        panel.groundList = ground.gameObject;
        panel.regionsRow = StructureRow(ground, "Regions");
        panel.garrisonRow = StructureRow(ground, "Garrison");
        panel.orbitRow = StructureRow(ground, "In Orbit");
        ground.gameObject.SetActive(false);
    }

    private static RectTransform RowList(RectTransform column, string name, int rows = 3)
    {
        RectTransform list = UIBuild.Rect(name, column, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -128f), new Vector2(-40f, rows * 58f + (rows - 1) * 6f));
        UIBuild.List(list, 6f);
        return list;
    }

    private static BuildStructureRow StructureRow(RectTransform list, string title)
    {
        RectTransform row = UIBuild.Rect(title, list, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 58f));
        UIBuild.Image(row, UIKit.RowColor);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 58f;
        BuildStructureRow view = row.gameObject.AddComponent<BuildStructureRow>();

        view.title = UIBuild.Text(row, title, 20f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        view.title.rectTransform.offsetMin = new Vector2(14f, 0f);
        view.title.rectTransform.offsetMax = new Vector2(-128f, -7f);

        view.status = UIBuild.Text(row, "", 14f, UIKit.MutedColor, TextAlignmentOptions.BottomLeft);
        view.status.rectTransform.offsetMin = new Vector2(14f, 8f);
        view.status.rectTransform.offsetMax = new Vector2(-128f, 0f);
        view.status.textWrappingMode = TextWrappingModes.NoWrap;
        view.status.overflowMode = TextOverflowModes.Ellipsis;

        RectTransform buttonRect = UIBuild.Rect("Action", row, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(112f, 40f));
        view.buttonBackground = UIBuild.Image(buttonRect, Color.clear, true);
        view.buttonLabel = UIBuild.Text(buttonRect, "", 15f, UIKit.Accent, TextAlignmentOptions.Center);
        view.buttonLabel.fontStyle = FontStyles.Bold;
        view.buttonLabel.enableAutoSizing = true;
        view.buttonLabel.fontSizeMin = 11f;
        view.buttonLabel.fontSizeMax = 15f;
        view.buttonLabel.rectTransform.offsetMin = new Vector2(6f, 0f);
        view.buttonLabel.rectTransform.offsetMax = new Vector2(-6f, 0f);
        Button button = buttonRect.gameObject.AddComponent<Button>();
        button.targetGraphic = view.buttonBackground;
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1f, 1f, 1f, 2.2f);
        colors.disabledColor = Color.white;
        button.colors = colors;
        view.button = button;
        return view;
    }

    private static void BuildCentre(PlanetBuildPanel panel, RectTransform dock)
    {
        RectTransform column = UIBuild.Fill("Shipyard", dock);
        column.offsetMin = new Vector2(LeftWidth, 0f);
        column.offsetMax = new Vector2(-RightWidth, 0f);

        panel.centreHeading = Heading(column, "SHIPYARD", new Vector2(24f, -16f));
        panel.centreHint = UIBuild.Text(column, "Click to build  ·  Shift-click for five", 14f, UIKit.MutedColor, TextAlignmentOptions.TopRight);
        panel.centreHint.rectTransform.offsetMax = new Vector2(-24f, -18f);

        RectTransform tabBar = UIBuild.Rect("Tabs", column, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(190f, -8f), new Vector2(760f, 36f));
        HorizontalLayoutGroup tabLayout = tabBar.gameObject.AddComponent<HorizontalLayoutGroup>();
        tabLayout.spacing = 4f;
        tabLayout.childControlWidth = true;
        tabLayout.childControlHeight = true;
        tabLayout.childForceExpandWidth = false;
        panel.tabBar = tabBar;
        List<BuildTab> tabs = new List<BuildTab> { Tab(tabBar, BuildTab.All, "ALL") };
        foreach (ShipInfo.Category category in ShipInfo.Categories) tabs.Add(Tab(tabBar, (int)category, ShipInfo.CategoryName(category).ToUpperInvariant()));
        tabs.Add(Tab(tabBar, BuildTab.Ground, "GROUND"));
        panel.tabs = tabs.ToArray();

        RectTransform viewport = UIBuild.Rect("Cards", column, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        viewport.offsetMin = new Vector2(20f, 14f);
        viewport.offsetMax = new Vector2(-20f, -56f);
        UIBuild.Image(viewport, new Color(0f, 0f, 0f, 0.01f), true);
        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = UIBuild.Rect("Content", viewport, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        HorizontalLayoutGroup cardLayout = content.gameObject.AddComponent<HorizontalLayoutGroup>();
        cardLayout.spacing = 12f;
        cardLayout.childControlWidth = true;
        cardLayout.childControlHeight = true;
        cardLayout.childForceExpandWidth = false;
        cardLayout.childForceExpandHeight = true;
        content.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        panel.cardContent = content;

        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.horizontal = true;
        scroll.vertical = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 60f;
        panel.cardScroll = scroll;

        RectTransform track = UIBuild.Rect("Scrollbar", column, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 5f), new Vector2(-40f, 4f));
        UIBuild.Image(track, new Color(1f, 1f, 1f, 0.06f), true);
        RectTransform slidingArea = UIBuild.Fill("Sliding Area", track);
        RectTransform handle = UIBuild.Fill("Handle", slidingArea);
        Image handleImage = UIBuild.Image(handle, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.6f), true);
        Scrollbar scrollbar = track.gameObject.AddComponent<Scrollbar>();
        scrollbar.handleRect = handle;
        scrollbar.targetGraphic = handleImage;
        scrollbar.direction = Scrollbar.Direction.LeftToRight;
        scroll.horizontalScrollbar = scrollbar;
        scroll.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        panel.centreNotice = UIBuild.Text(column, "", 24f, UIKit.MutedColor, TextAlignmentOptions.Center);
        panel.centreNotice.rectTransform.offsetMax = new Vector2(0f, -40f);
        panel.centreNotice.characterSpacing = 6f;
    }

    private static BuildTab Tab(RectTransform tabBar, int category, string title)
    {
        RectTransform rect = UIBuild.Rect(title, tabBar, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        LayoutElement layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = 24f + title.Length * 11.5f;
        Image hit = UIBuild.Image(rect, new Color(0f, 0f, 0f, 0.01f), true);

        BuildTab tab = rect.gameObject.AddComponent<BuildTab>();
        tab.category = category;
        tab.label = UIBuild.Text(rect, title, 15f, UIKit.MutedColor, TextAlignmentOptions.Center);
        tab.label.characterSpacing = 4f;
        tab.label.fontStyle = FontStyles.Bold;

        RectTransform underline = UIBuild.Rect("Underline", rect, new Vector2(0.15f, 0f), new Vector2(0.85f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 2f), new Vector2(0f, 2f));
        UIBuild.Image(underline, UIKit.Accent);
        underline.gameObject.SetActive(false);
        tab.underline = underline.gameObject;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = hit;
        button.transition = Selectable.Transition.None;
        tab.button = button;
        return tab;
    }

    private static void BuildQueueColumn(PlanetBuildPanel panel, RectTransform dock)
    {
        RectTransform column = SideColumn(dock, "Queue", true, RightWidth);
        Divider(column, false);

        panel.queueHeading = Heading(column, "BUILD QUEUE", new Vector2(24f, -16f));
        panel.queueSummary = UIBuild.Text(column, "", 16f, UIKit.TextColor, TextAlignmentOptions.TopRight);
        panel.queueSummary.rectTransform.offsetMax = new Vector2(-24f, -16f);

        RectTransform viewport = UIBuild.Rect("Orders", column, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        viewport.offsetMin = new Vector2(20f, 14f);
        viewport.offsetMax = new Vector2(-20f, -50f);
        UIBuild.Image(viewport, new Color(0f, 0f, 0f, 0.01f), true);
        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = UIBuild.Rect("Content", viewport, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        UIBuild.List(content, 6f);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        panel.queueContent = content;

        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;

        panel.queueNotice = UIBuild.Text(column, "", 18f, UIKit.MutedColor, TextAlignmentOptions.Center);
        panel.queueNotice.rectTransform.offsetMax = new Vector2(0f, -40f);
    }

    private static void BuildTooltip(PlanetBuildPanel panel, Transform canvas)
    {
        RectTransform tooltip = UIBuild.Rect("Tooltip", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(400f, 0f));
        UIBuild.Image(tooltip, new Color(0.03f, 0.05f, 0.08f, 0.97f));
        RectTransform edge = UIBuild.Rect("Edge", tooltip, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, 0f));
        UIBuild.Image(edge, UIKit.Accent);
        edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        VerticalLayoutGroup layout = tooltip.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(22, 20, 16, 18);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        tooltip.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        RectTransform textRect = UIBuild.Rect("Text", tooltip, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        TextMeshProUGUI text = textRect.gameObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = 18f;
        text.color = UIKit.TextColor;
        text.lineSpacing = 6f;
        text.raycastTarget = false;
        text.richText = true;
        panel.tooltip = tooltip;
        panel.tooltipText = text;
        tooltip.gameObject.SetActive(false);
    }

    private static void BuildActions(PlanetBuildPanel panel, RectTransform dock)
    {
        RectTransform actions = UIBuild.Rect("Actions", dock, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(0f, 8f), new Vector2(1000f, 42f));
        HorizontalLayoutGroup row = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8f;
        row.childControlWidth = true;
        row.childControlHeight = true;
        row.childForceExpandWidth = false;
        panel.actions = actions;

        panel.defenseButton = Pill(actions, "DEFENSE LAYOUT", 200f);
        panel.sendButton = Pill(actions, "BUILD & SEND HERE", 230f);
        panel.yardOrderButton = Pill(actions, "BUILD FLEET AT THIS YARD", 280f);
        panel.probeButton = Pill(actions, "SPY PROBE", 220f);
        panel.groundButton = Pill(actions, "VIEW GROUND", 180f);
    }

    private static PillButtonView Pill(RectTransform parent, string text, float width)
    {
        PillButtonView view = UIBuild.Pill(parent, text, 15f, new Vector2(width, 42f));
        view.background.color = UIKit.PanelColor;
        return view;
    }
}
