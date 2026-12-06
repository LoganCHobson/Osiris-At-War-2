using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static partial class GroundWarSetup
{
    private const string GlobeMaterialPath = "Assets/Art/Materials/Ground/GroundGlobe.mat";
    private const string MarkerPath = PrefabFolder + "/GroundRegionMarker.prefab";
    private const string SlotRowPath = PrefabFolder + "/GroundSlotRow.prefab";
    private const string SegmentPath = PrefabFolder + "/GroundControlSegment.prefab";
    private const string MissionOptionPath = PrefabFolder + "/GroundMissionOption.prefab";
    private const string GlobePath = PrefabFolder + "/GroundGlobeCanvas.prefab";

    [MenuItem("Osiris/Ground War/Build Ground Globe View")]
    public static void BuildGlobeView()
    {
        Directory.CreateDirectory(PrefabFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(GlobeMaterialPath));
        AssetDatabase.Refresh();

        Material material = AssetDatabase.LoadAssetAtPath<Material>(GlobeMaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Osiris/GroundGlobe")) { name = "GroundGlobe" };
            AssetDatabase.CreateAsset(material, GlobeMaterialPath);
        }

        GroundRegionMarker marker = SavePrefab(BuildRegionMarker(), MarkerPath).GetComponent<GroundRegionMarker>();
        GroundSlotRow slotRow = SavePrefab(BuildSlotRow(), SlotRowPath).GetComponent<GroundSlotRow>();
        Image segment = SavePrefab(BuildSegment(), SegmentPath).GetComponent<Image>();
        GroundMissionOptionView option = SavePrefab(BuildMissionOption(), MissionOptionPath).GetComponent<GroundMissionOptionView>();
        GameObject canvas = SavePrefab(BuildGlobeCanvas(material, marker, slotRow, segment, option), GlobePath);

        EditorSceneManager.OpenScene(MapScene, OpenSceneMode.Single);
        foreach (GameObject stale in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (stale != null && stale.name == "GroundForcesCanvas" && stale.transform.parent == null) Object.DestroyImmediate(stale);
        }
        if (Object.FindFirstObjectByType<GroundGlobeView>(FindObjectsInactive.Include) == null) PrefabUtility.InstantiatePrefab(canvas);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
    }

    private static PillButtonView PillView(Transform parent, string name, string text, float fontSize, float height, float width = -1f)
    {
        Button button = PillButton(parent, name, text, fontSize, out TMP_Text label);
        label.color = UIKit.Accent;
        label.characterSpacing = 3f;
        PillButtonView view = button.gameObject.AddComponent<PillButtonView>();
        view.button = button;
        view.background = (Image)button.targetGraphic;
        view.label = label;
        Size(button, height, width);
        return view;
    }

    private static GameObject BuildRegionMarker()
    {
        RectTransform root = Node("GroundRegionMarker", null);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0f);
        root.sizeDelta = new Vector2(240f, 86f);
        GroundRegionMarker marker = root.gameObject.AddComponent<GroundRegionMarker>();
        marker.group = root.gameObject.AddComponent<CanvasGroup>();
        marker.background = Fill(root.gameObject, new Color(0.03f, 0.05f, 0.08f, 0.82f), true);
        marker.button = root.gameObject.AddComponent<Button>();
        marker.button.targetGraphic = marker.background;
        marker.button.transition = Selectable.Transition.None;

        RectTransform edge = Anchored("Edge", root, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
        marker.edge = Fill(edge.gameObject, Color.white, false);

        RectTransform titleRect = Anchored("Title", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -26f), new Vector2(-8f, -3f));
        marker.title = Label(titleRect, "Text", "", 17f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        marker.title.fontStyle = FontStyles.Bold;
        RectTransform infoRect = Anchored("Info", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -44f), new Vector2(-8f, -26f));
        marker.info = Label(infoRect, "Text", "", 12f, UIKit.MutedColor, TextAlignmentOptions.MidlineLeft);
        RectTransform missionsRect = Anchored("Missions", root, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 4f), new Vector2(-8f, -45f));
        marker.missions = Label(missionsRect, "Text", "", 12f, UIKit.Accent, TextAlignmentOptions.TopLeft, true);

        RectTransform pin = Node("Pin", root);
        pin.anchorMin = pin.anchorMax = new Vector2(0.5f, 0f);
        pin.pivot = new Vector2(0.5f, 1f);
        pin.sizeDelta = new Vector2(2f, 10f);
        Fill(pin.gameObject, new Color(1f, 1f, 1f, 0.6f), false);
        return root.gameObject;
    }

    private static GameObject BuildMissionOption()
    {
        RectTransform root = Node("GroundMissionOption", null);
        Size(root, 32f);
        GroundMissionOptionView view = root.gameObject.AddComponent<GroundMissionOptionView>();
        view.background = Fill(root.gameObject, new Color(1f, 1f, 1f, 0.05f), true);
        view.button = root.gameObject.AddComponent<Button>();
        view.button.targetGraphic = view.background;
        view.button.transition = Selectable.Transition.None;
        RectTransform labelRect = Anchored("Label", root, Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-110f, 0f));
        view.label = Label(labelRect, "Text", "", 16f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        view.label.fontStyle = FontStyles.Bold;
        RectTransform oddsRect = Anchored("Odds", root, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-104f, 0f), new Vector2(-12f, 0f));
        view.odds = Label(oddsRect, "Text", "", 14f, UIKit.MutedColor, TextAlignmentOptions.MidlineRight);
        return root.gameObject;
    }

    private static GameObject BuildSegment()
    {
        RectTransform root = Node("GroundControlSegment", null);
        Image image = Fill(root.gameObject, Color.white, true);
        Size(root, 14f, -1f, 1f);
        Button button = root.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;
        return root.gameObject;
    }

    private static GameObject BuildSlotRow()
    {
        RectTransform root = Node("GroundSlotRow", null);
        Fill(root.gameObject, UIKit.RowColor, false);
        Size(root, 74f);
        GroundSlotRow row = root.gameObject.AddComponent<GroundSlotRow>();

        RectTransform titleRect = Anchored("Title", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -30f), new Vector2(-220f, -6f));
        row.title = Label(titleRect, "Text", "", 18f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        row.title.fontStyle = FontStyles.Bold;
        RectTransform statusRect = Anchored("Status", root, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 8f), new Vector2(-220f, -30f));
        row.status = Label(statusRect, "Text", "", 13f, UIKit.MutedColor, TextAlignmentOptions.TopLeft, true);

        row.previous = PillButton(root, "Previous", "<", 18f, out TMP_Text previousLabel);
        previousLabel.color = UIKit.Accent;
        SetRect(row.previous, new Vector2(1f, 0.5f), new Vector2(-170f, 0f), new Vector2(34f, 34f), new Vector2(1f, 0.5f));
        row.next = PillButton(root, "Next", ">", 18f, out TMP_Text nextLabel);
        nextLabel.color = UIKit.Accent;
        SetRect(row.next, new Vector2(1f, 0.5f), new Vector2(-132f, 0f), new Vector2(34f, 34f), new Vector2(1f, 0.5f));

        row.action = PillButton(root, "Action", "BUILD", 14f, out row.actionLabel);
        row.actionBackground = (Image)row.action.targetGraphic;
        SetRect(row.action, new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(116f, 34f), new Vector2(1f, 0.5f));

        row.progressTrack = Anchored("Progress", root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 4f), new Vector2(-220f, 8f));
        Fill(row.progressTrack.gameObject, new Color(1f, 1f, 1f, 0.12f), false);
        row.progressFill = Anchored("Fill", row.progressTrack, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
        Fill(row.progressFill.gameObject, UIKit.Accent, false);
        row.progressTrack.gameObject.SetActive(false);
        return root.gameObject;
    }

    private static void SetRect(Component target, Vector2 anchor, Vector2 position, Vector2 size, Vector2? pivot = null)
    {
        RectTransform rect = (RectTransform)target.transform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot ?? new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static GameObject BuildGlobeCanvas(Material material, GroundRegionMarker markerPrefab, GroundSlotRow slotRowPrefab, Image segmentPrefab, GroundMissionOptionView missionOptionPrefab)
    {
        GameObject canvasObject = new GameObject("GroundGlobeCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        GroundGlobeView view = canvasObject.AddComponent<GroundGlobeView>();
        view.globeMaterial = material;
        view.markerPrefab = markerPrefab;
        view.slotRowPrefab = slotRowPrefab;
        view.segmentPrefab = segmentPrefab;

        RectTransform root = Anchored("Root", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Fill(root.gameObject, new Color(0.01f, 0.015f, 0.03f, 1f), true);
        view.root = root.gameObject;

        RectTransform rule = Anchored("Rule", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -96f), new Vector2(0f, -94f));
        Fill(rule.gameObject, new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.55f), false);
        RectTransform titleRect = Anchored("Title", root, new Vector2(0f, 1f), new Vector2(0.7f, 1f), new Vector2(40f, -60f), new Vector2(0f, -14f));
        view.title = Label(titleRect, "Text", "PLANET", 38f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        view.title.fontStyle = FontStyles.Bold;
        view.title.characterSpacing = 8f;
        RectTransform subtitleRect = Anchored("Subtitle", root, new Vector2(0f, 1f), new Vector2(0.8f, 1f), new Vector2(42f, -90f), new Vector2(0f, -60f));
        view.subtitle = Label(subtitleRect, "Text", "", 16f, UIKit.MutedColor, TextAlignmentOptions.MidlineLeft);
        view.closeButton = PillButton(root, "Close", "CLOSE", 16f, out TMP_Text closeLabel);
        closeLabel.color = UIKit.Accent;
        SetRect(view.closeButton, new Vector2(1f, 1f), new Vector2(-30f, -26f), new Vector2(150f, 44f), new Vector2(1f, 1f));

        RectTransform globeArea = Anchored("GlobeArea", root, new Vector2(0f, 0f), new Vector2(0.6f, 1f), new Vector2(30f, 70f), new Vector2(-10f, -110f));
        RectTransform globeRect = Node("Globe", globeArea);
        globeRect.anchorMin = Vector2.zero;
        globeRect.anchorMax = Vector2.one;
        globeRect.offsetMin = globeRect.offsetMax = Vector2.zero;
        view.globeImage = globeRect.gameObject.AddComponent<RawImage>();
        view.globeImage.raycastTarget = true;
        AspectRatioFitter fitter = globeRect.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = 1f;
        view.surface = globeRect.gameObject.AddComponent<GroundGlobeSurface>();
        view.surface.view = view;
        view.markerLayer = Anchored("Markers", globeRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        view.markerLayer.pivot = new Vector2(0.5f, 0.5f);

        RectTransform hint = Anchored("Hint", globeArea, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -24f), Vector2.zero);
        Label(hint, "Text", "Drag to turn the planet  ·  Scroll to zoom  ·  Click a region", 13f, UIKit.MutedColor, TextAlignmentOptions.MidlineLeft);

        RectTransform barArea = Anchored("Control", root, new Vector2(0f, 0f), new Vector2(0.6f, 0f), new Vector2(40f, 24f), new Vector2(-20f, 58f));
        RectTransform labelRect = Anchored("Label", barArea, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(230f, 0f));
        view.controlLabel = Label(labelRect, "Text", "LIBERATION", 15f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        view.controlLabel.characterSpacing = 6f;
        view.controlBar = Anchored("Bar", barArea, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(240f, -7f), new Vector2(0f, 7f));
        HorizontalLayoutGroup bar = Strip(view.controlBar, 3f);
        bar.childForceExpandHeight = true;

        RectTransform detail = Anchored("Region", root, new Vector2(0.6f, 0f), new Vector2(1f, 1f), new Vector2(10f, 24f), new Vector2(-30f, -112f));
        Fill(detail.gameObject, UIKit.PanelColor, true);
        VerticalLayoutGroup column = Column(detail, 8f);
        column.padding = new RectOffset(22, 22, 18, 18);
        view.detailRoot = detail.gameObject;

        RectTransform regionTitle = Node("RegionTitle", detail);
        Size(regionTitle, 40f);
        view.regionTitle = Label(regionTitle, "Text", "", 30f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        view.regionTitle.fontStyle = FontStyles.Bold;
        RectTransform owner = Node("Owner", detail);
        Size(owner, 22f);
        view.regionOwner = Label(owner, "Text", "", 15f, UIKit.MutedColor, TextAlignmentOptions.MidlineLeft);
        view.regionOwner.characterSpacing = 6f;
        RectTransform body = Node("Body", detail);
        Size(body, 96f);
        view.regionText = Label(body, "Text", "", 14f, UIKit.TextColor, TextAlignmentOptions.TopLeft, true);

        Heading(detail, "BUILDINGS");
        view.slotList = Node("Slots", detail);
        VerticalLayoutGroup slots = Column(view.slotList, 6f);
        slots.childForceExpandHeight = false;
        Size(view.slotList, 4 * 74f + 3 * 6f);

        RectTransform operations = Node("Operations", detail);
        Column(operations, 8f);
        view.operationsRoot = operations.gameObject;
        Heading(operations, "OPERATIONS");
        view.missionList = Node("Missions", operations);
        Column(view.missionList, 3f);
        view.missionOptionPrefab = missionOptionPrefab;

        RectTransform brief = Node("Brief", operations);
        Size(brief, 40f);
        view.missionBrief = Label(brief, "Text", "", 13f, UIKit.MutedColor, TextAlignmentOptions.TopLeft, true);
        RectTransform status = Node("Status", operations);
        Size(status, 22f);
        view.missionStatus = Label(status, "Text", "", 15f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);

        RectTransform buttons = Node("Buttons", operations);
        Size(buttons, 44f);
        Strip(buttons, 8f);
        view.launchButton = PillView(buttons, "Launch", "LAUNCH BATTLE", 15f, 44f);
        view.autoResolveButton = PillView(buttons, "AutoResolve", "AUTO-RESOLVE", 15f, 44f);
        RectTransform more = Node("More", detail);
        Size(more, 40f);
        Strip(more, 8f);
        view.deportButton = PillView(more, "Deport", "DEPORT", 14f, 40f);
        view.bombardButton = PillView(more, "Bombard", "BOMBARD", 14f, 40f);

        root.gameObject.SetActive(false);
        return canvasObject;
    }
}
