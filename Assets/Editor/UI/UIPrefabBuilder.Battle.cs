using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static partial class UIPrefabBuilder
{
    private static void BuildBattle()
    {
        BuildSensorNotice();
        BuildHardpointOverlay();
        BuildSelectionBar();
        BuildShipBlade();
        BuildSideViewStrip();
        BuildHeroBar();
        BuildHeroMarkers();
        BuildRivalsPanel();
        BuildTransmissionPanel();
        BuildReplayHud();
        PatchReinforcementIcons();
    }

    private static void BuildSensorNotice()
    {
        GameObject canvas = UIBuild.Canvas("SensorNotice", 36);
        LabelView view = canvas.AddComponent<LabelView>();
        view.label = UIBuild.Text(canvas.transform, "", 15f, new Color(1f, 0.75f, 0.35f), TextAlignmentOptions.Top);
        view.label.rectTransform.offsetMax = new Vector2(0f, -96f);
        view.label.characterSpacing = 4f;
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        UIBuild.Save(canvas, "SensorNotice");
    }

    private static void BuildHardpointOverlay()
    {
        GameObject host = new GameObject("HardpointOverlay");
        HardpointOverlay overlay = host.AddComponent<HardpointOverlay>();
        GameObject canvas = UIBuild.Canvas("HardpointOverlayCanvas", 40);
        canvas.transform.SetParent(host.transform, false);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        overlay.root = (RectTransform)canvas.transform;

        overlay.diamond = ShapeSprite(HardpointOverlay.Shape.Diamond);
        overlay.triangle = ShapeSprite(HardpointOverlay.Shape.Triangle);
        overlay.circle = ShapeSprite(HardpointOverlay.Shape.Circle);
        overlay.square = ShapeSprite(HardpointOverlay.Shape.Square);
        overlay.bracket = ShapeSprite(HardpointOverlay.Shape.Bracket);

        RectTransform labelRect = UIBuild.Rect("HardpointLabel", canvas.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(320f, 30f));
        TextMeshProUGUI label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
        label.fontSize = 18f;
        label.fontStyle = FontStyles.Bold;
        label.color = Color.white;
        label.outlineWidth = 0.25f;
        label.outlineColor = new Color32(0, 0, 0, 255);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        overlay.label = label;

        RectTransform icon = UIBuild.Root("HardpointIcon", new Vector2(18f, 18f));
        icon.anchorMin = icon.anchorMax = Vector2.zero;
        icon.pivot = new Vector2(0.5f, 0.5f);
        Image iconImage = UIBuild.Image(icon, Color.white);
        overlay.iconPrefab = UIBuild.Save<Image>(iconImage, "HardpointIcon");

        GameObject lineObject = new GameObject("TargetLine");
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.sharedMaterial = OverlayLineMaterial();
        line.positionCount = 2;
        line.widthMultiplier = 0.5f;
        line.startColor = new Color(1f, 0.3f, 0.25f, 0.05f);
        line.endColor = new Color(1f, 0.3f, 0.25f, 0.45f);
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        overlay.linePrefab = UIBuild.Save<LineRenderer>(line, "TargetLine");
        UIBuild.Save(host, "HardpointOverlay");
    }

    private static Material OverlayLineMaterial()
    {
        Directory.CreateDirectory(GeneratedArt);
        string path = $"{GeneratedArt}/OverlayLine.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Sprites/Default")) { name = "OverlayLine" };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Sprite ShapeSprite(HardpointOverlay.Shape shape)
    {
        Directory.CreateDirectory(GeneratedArt);
        string path = $"{GeneratedArt}/Hardpoint{shape}.png";
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        Color fill = Color.white, edge = new Color(0.03f, 0.04f, 0.06f, 1f);
        float inner = shape == HardpointOverlay.Shape.Bracket ? 2.5f : 6f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float d = HardpointOverlay.Distance(shape, u, v) * size / 2f;
                pixels[y * size + x] = d <= -inner ? fill : d <= 0f ? edge : Color.clear;
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static void BuildSelectionBar()
    {
        GameObject canvas = UIBuild.Canvas("SelectionBar", 40);
        SelectionBar bar = canvas.AddComponent<SelectionBar>();
        bar.panel = UIBuild.Rect("SelectionBar", canvas.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 92f), new Vector2(200f, 100f));
        UIBuild.Image(bar.panel, UIKit.PanelColor, true);

        bar.header = UIBuild.Text(bar.panel, "", 14f, UIKit.MutedColor, TextAlignmentOptions.TopLeft);
        bar.header.richText = true;
        RectTransform headerRect = bar.header.rectTransform;
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0.5f, 1f);
        headerRect.anchoredPosition = new Vector2(0f, -4f);
        headerRect.sizeDelta = new Vector2(-20f, 20f);

        bar.grid = UIBuild.Rect("Tiles", bar.panel, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(-16f, -36f));
        GridLayoutGroup layout = bar.grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(SelectionBar.TileWidth, SelectionBar.TileHeight);
        layout.spacing = new Vector2(SelectionBar.Spacing, SelectionBar.Spacing);
        layout.startCorner = GridLayoutGroup.Corner.UpperLeft;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = SelectionBar.MaxColumns;

        bar.tilePrefab = BuildSelectionTile();
        bar.panel.gameObject.SetActive(false);
        UIBuild.Save(canvas, "SelectionBar");
    }

    private static SelectionTile BuildSelectionTile()
    {
        RectTransform root = UIBuild.Root("SelectionTile", new Vector2(SelectionBar.TileWidth, SelectionBar.TileHeight));
        UIBuild.Image(root, new Color(1f, 1f, 1f, 0.06f), true);
        SelectionTile tile = root.gameObject.AddComponent<SelectionTile>();

        RectTransform iconRect = UIBuild.Rect("Icon", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(-8f, -16f));
        tile.icon = UIBuild.Image(iconRect, Color.white);
        tile.icon.preserveAspect = true;

        RectTransform track = UIBuild.Rect("Hull", root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 3f), new Vector2(-8f, 5f));
        UIBuild.Image(track, new Color(0f, 0f, 0f, 0.6f));
        tile.hullFill = UIBuild.Rect("Fill", track, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        tile.hullImage = UIBuild.Image(tile.hullFill, new Color(0.35f, 0.95f, 0.45f));

        tile.overflow = UIBuild.Text(root, "", 18f, UIKit.TextColor, TextAlignmentOptions.Center);
        tile.overflow.gameObject.SetActive(false);

        tile.height = UIBuild.Text(root, "", 11f, new Color(0.45f, 0.9f, 1f), TextAlignmentOptions.TopRight);
        tile.height.rectTransform.offsetMax = new Vector2(-3f, -2f);
        return UIBuild.Save<SelectionTile>(tile, "SelectionTile");
    }

    private static void BuildShipBlade()
    {
        GameObject canvas = UIBuild.Canvas("ShipBlade", 60);
        ShipBlade blade = canvas.AddComponent<ShipBlade>();
        RectTransform panel = UIBuild.Rect("ShipBlade", canvas.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(ShipBlade.Width + 24f, 0f), new Vector2(ShipBlade.Width, 0f));
        UIBuild.Image(panel, UIKit.PanelColor);
        RectTransform edge = UIBuild.Rect("Edge", panel, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, 0f));
        UIBuild.Image(edge, UIKit.Accent);
        edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        blade.panel = panel;

        VerticalLayoutGroup layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(26, 22, 20, 22);
        layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        blade.title = BladeLabel(panel, 30f, UIKit.TextColor);
        blade.title.fontStyle = FontStyles.Bold;
        blade.subtitle = BladeLabel(panel, 15f, UIKit.MutedColor);
        blade.subtitle.textWrappingMode = TextWrappingModes.Normal;

        blade.heroRow = UIBuild.Rect("Hero", panel, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        blade.heroRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 112f;
        RectTransform portraitRect = UIBuild.Rect("Portrait", blade.heroRow, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(108f, 108f));
        blade.heroPortrait = UIBuild.Image(portraitRect, Color.white);
        blade.heroPortrait.preserveAspect = true;
        blade.heroText = UIBuild.Text(blade.heroRow, "", 17f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);
        blade.heroText.rectTransform.offsetMin = new Vector2(122f, 0f);
        blade.heroText.textWrappingMode = TextWrappingModes.Normal;
        blade.heroText.richText = true;
        blade.heroRow.gameObject.SetActive(false);

        blade.hullRow = BladeBar(panel, "HULL", new Color(0.55f, 0.9f, 0.6f), out blade.hullFill, out blade.hullText);
        blade.shieldRow = BladeBar(panel, "SHIELDS", new Color(0.45f, 0.75f, 1f), out blade.shieldFill, out blade.shieldText);

        blade.body = BladeLabel(panel, 18f, UIKit.TextColor);
        blade.body.lineSpacing = 6f;
        blade.body.textWrappingMode = TextWrappingModes.Normal;

        panel.gameObject.SetActive(false);
        UIBuild.Save(canvas, "ShipBlade");
    }

    private static TMP_Text BladeLabel(RectTransform parent, float size, Color color)
    {
        RectTransform rect = UIBuild.Rect("Label", parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.color = color;
        text.richText = true;
        text.raycastTarget = false;
        return text;
    }

    private static RectTransform BladeBar(RectTransform parent, string label, Color color, out RectTransform fill, out TMP_Text value)
    {
        RectTransform row = UIBuild.Rect(label, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;

        TMP_Text name = UIBuild.Text(row, label, 13f, UIKit.MutedColor, TextAlignmentOptions.TopLeft);
        name.characterSpacing = 6f;
        value = UIBuild.Text(row, "", 15f, UIKit.TextColor, TextAlignmentOptions.TopRight);

        RectTransform track = UIBuild.Rect("Track", row, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(0f, 8f));
        UIBuild.Image(track, new Color(1f, 1f, 1f, 0.1f));
        fill = UIBuild.Rect("Fill", track, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        UIBuild.Image(fill, color);
        return row;
    }

    private static void BuildSideViewStrip()
    {
        GameObject canvas = UIBuild.Canvas("SideViewStrip", 38);
        SideViewStrip strip = canvas.AddComponent<SideViewStrip>();
        const float padding = 10f;
        strip.panel = UIBuild.Rect("SideView", canvas.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(16f, 16f), new Vector2(380f, 150f));
        UIBuild.Image(strip.panel, new Color(UIKit.PanelColor.r, UIKit.PanelColor.g, UIKit.PanelColor.b, 0.8f), true);

        TMP_Text title = UIBuild.Text(strip.panel, "SIDE VIEW  [H]", 11f, UIKit.MutedColor, TextAlignmentOptions.TopLeft);
        title.characterSpacing = 6f;
        title.rectTransform.offsetMin = new Vector2(8f, 0f);
        title.rectTransform.offsetMax = new Vector2(0f, -4f);

        strip.plot = UIBuild.Rect("Plot", strip.panel, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(-padding * 2f, -padding * 2f - 12f));
        RectTransform plane = UIBuild.Rect("Plane", strip.plot, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 1f));
        UIBuild.Image(plane, new Color(1f, 1f, 1f, 0.25f));
        foreach (float mark in new[] { -0.5f, 0.5f })
        {
            RectTransform line = UIBuild.Rect("Mark", strip.plot, new Vector2(0f, 0.5f + mark * 0.5f), new Vector2(1f, 0.5f + mark * 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 1f));
            UIBuild.Image(line, new Color(1f, 1f, 1f, 0.06f));
        }
        UIBuild.Text(strip.plot, $"+{ShipAltitude.MaxAltitude:0}", 10f, UIKit.MutedColor, TextAlignmentOptions.TopRight);
        UIBuild.Text(strip.plot, $"-{ShipAltitude.MaxAltitude:0}", 10f, UIKit.MutedColor, TextAlignmentOptions.BottomRight);

        RectTransform dot = UIBuild.Root("SideViewDot", new Vector2(6f, 6f));
        dot.anchorMin = dot.anchorMax = dot.pivot = new Vector2(0.5f, 0.5f);
        SideViewDot view = dot.gameObject.AddComponent<SideViewDot>();
        view.image = UIBuild.Image(dot, new Color(0.35f, 0.8f, 1f, 0.85f), true);
        strip.dotPrefab = UIBuild.Save<SideViewDot>(view, "SideViewDot");
        UIBuild.Save(canvas, "SideViewStrip");
    }

    private static void BuildHeroBar()
    {
        GameObject canvas = UIBuild.Canvas("HeroBar", 37);
        HeroBar bar = canvas.AddComponent<HeroBar>();
        bar.row = UIBuild.Rect("Heroes", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(0f, HeroBar.CardHeight));
        HorizontalLayoutGroup layout = bar.row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        bar.row.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

        RectTransform root = UIBuild.Root("HeroCard", new Vector2(HeroBar.CardWidth, HeroBar.CardHeight));
        root.anchorMin = root.anchorMax = Vector2.zero;
        root.pivot = new Vector2(0.5f, 1f);
        UIBuild.Image(root, UIKit.PanelColor, true);
        HeroCard card = root.gameObject.AddComponent<HeroCard>();
        RectTransform edge = UIBuild.Rect("Frame", root, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, 0f));
        card.frame = UIBuild.Image(edge, new Color(0.35f, 0.8f, 1f));
        RectTransform portraitRect = UIBuild.Rect("Portrait", root, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(64f, 64f));
        card.portrait = UIBuild.Image(portraitRect, Color.white);
        card.portrait.preserveAspect = true;
        card.label = UIBuild.Text(root, "", 15f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        card.label.rectTransform.offsetMin = new Vector2(80f, 14f);
        card.label.rectTransform.offsetMax = new Vector2(-6f, -6f);
        card.label.richText = true;
        card.label.overflowMode = TextOverflowModes.Ellipsis;
        RectTransform track = UIBuild.Rect("Hull", root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(36f, 6f), new Vector2(-88f, 5f));
        UIBuild.Image(track, new Color(0f, 0f, 0f, 0.6f));
        card.hull = UIBuild.Rect("Fill", track, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        UIBuild.Image(card.hull, new Color(0.4f, 0.95f, 0.5f));
        bar.cardPrefab = UIBuild.Save<HeroCard>(card, "HeroCard");
        UIBuild.Save(canvas, "HeroBar");
    }

    private static void BuildHeroMarkers()
    {
        GameObject canvas = UIBuild.Canvas("HeroMarkers", 30);
        HeroMarkers markers = canvas.AddComponent<HeroMarkers>();
        markers.root = UIBuild.Fill("Markers", canvas.transform);

        RectTransform rect = UIBuild.Root("HeroMarker", new Vector2(HeroMarkers.Size, HeroMarkers.Size));
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0f);
        HeroCard marker = rect.gameObject.AddComponent<HeroCard>();
        marker.frame = UIBuild.Image(rect, new Color(0.35f, 0.8f, 1f), true);
        RectTransform portraitRect = UIBuild.Fill("Portrait", rect);
        portraitRect.offsetMin = new Vector2(3f, 3f);
        portraitRect.offsetMax = new Vector2(-3f, -3f);
        marker.portrait = UIBuild.Image(portraitRect, Color.white);
        marker.portrait.preserveAspect = true;
        RectTransform pointer = UIBuild.Rect("Pointer", rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(10f, 10f));
        pointer.localRotation = Quaternion.Euler(0f, 0f, 45f);
        UIBuild.Image(pointer, new Color(1f, 1f, 1f, 0.6f));
        marker.label = UIBuild.Text(rect, "", 13f, new Color(0.35f, 0.8f, 1f), TextAlignmentOptions.Top);
        RectTransform labelRect = marker.label.rectTransform;
        labelRect.anchorMin = labelRect.anchorMax = new Vector2(0.5f, 1f);
        labelRect.pivot = new Vector2(0.5f, 0f);
        labelRect.anchoredPosition = new Vector2(0f, 2f);
        labelRect.sizeDelta = new Vector2(180f, 18f);
        marker.label.fontStyle = FontStyles.Bold;
        marker.label.outlineWidth = 0.2f;
        marker.label.outlineColor = new Color32(0, 0, 0, 200);
        markers.markerPrefab = UIBuild.Save<HeroCard>(marker, "HeroMarker");
        UIBuild.Save(canvas, "HeroMarkers");
    }

    private static void BuildRivalsPanel()
    {
        GameObject canvas = UIBuild.Canvas("RivalsPanel", 60);
        RivalsPanel panel = canvas.AddComponent<RivalsPanel>();

        RectTransform holder = UIBuild.Rect("RivalsButton", canvas.transform, Vector2.one, Vector2.one, Vector2.one, new Vector2(-20f, -160f), new Vector2(170f, 44f));
        UIBuild.Image(holder, new Color(0.05f, 0.07f, 0.1f, 0.88f), true);
        panel.rivalsButton = UIBuild.MenuButton(holder, "RIVALS", 22f, new Vector2(170f, 44f));

        RectTransform shade = UIBuild.Fill("Rivals", canvas.transform);
        UIBuild.Image(shade, UIKit.Dim, true);
        panel.window = UIBuild.Rect("Window", shade, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1320f, 980f));
        UIBuild.Image(panel.window, UIKit.PanelColor, true);

        RectTransform header = UIBuild.Rect("Header", panel.window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 90f));
        TMP_Text heading = UIBuild.Text(header, "RIVALS", 40f, UIKit.TextColor, TextAlignmentOptions.Center);
        heading.characterSpacing = 12f;
        heading.fontStyle = FontStyles.Bold;

        panel.list = UIBuild.Rect("List", panel.window, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        panel.list.offsetMin = new Vector2(40f, 110f);
        panel.list.offsetMax = new Vector2(-40f, -96f);
        UIBuild.List(panel.list, 8f);

        RectTransform footer = UIBuild.Rect("Footer", panel.window, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(-80f, 70f));
        panel.footnote = UIBuild.Text(footer, "", 20f, UIKit.MutedColor);
        panel.footnote.rectTransform.offsetMax = new Vector2(-220f, 0f);
        panel.footnote.textWrappingMode = TextWrappingModes.Normal;
        panel.footnote.richText = true;
        panel.closeButton = UIBuild.MenuButton(footer, "CLOSE", 28f, new Vector2(200f, 56f));
        UIBuild.Anchor((RectTransform)panel.closeButton.transform, new Vector2(1f, 0.5f), Vector2.zero);

        RectTransform row = UIBuild.Root("RivalRow", new Vector2(0f, 120f));
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        UIBuild.Image(row, UIKit.RowColor);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;
        RivalRow view = row.gameObject.AddComponent<RivalRow>();
        RectTransform stripe = UIBuild.Rect("Stripe", row, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(5f, 0f));
        view.stripe = UIBuild.Image(stripe, UIKit.Accent);
        view.who = UIBuild.Text(row, "", 26f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        view.who.rectTransform.anchorMax = new Vector2(0.52f, 1f);
        view.who.rectTransform.offsetMin = new Vector2(24f, 10f);
        view.who.rectTransform.offsetMax = new Vector2(0f, -12f);
        view.who.textWrappingMode = TextWrappingModes.Normal;
        view.info = UIBuild.Text(row, "", 21f, UIKit.TextColor, TextAlignmentOptions.TopLeft);
        view.info.rectTransform.anchorMin = new Vector2(0.54f, 0f);
        view.info.rectTransform.offsetMin = new Vector2(0f, 10f);
        view.info.rectTransform.offsetMax = new Vector2(-20f, -12f);
        view.info.textWrappingMode = TextWrappingModes.Normal;
        panel.rowPrefab = UIBuild.Save<RivalRow>(view, "RivalRow");

        shade.gameObject.SetActive(false);
        UIBuild.Save(canvas, "RivalsPanel");
    }

    private static void BuildTransmissionPanel()
    {
        GameObject host = new GameObject("TransmissionPanel");
        TransmissionPanel panel = host.AddComponent<TransmissionPanel>();
        GameObject canvas = UIBuild.Canvas("TransmissionCanvas", 985);
        canvas.transform.SetParent(host.transform, false);

        RectTransform box = UIBuild.Rect("Box", canvas.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(40f, 40f), new Vector2(760f, 150f));
        UIBuild.Image(box, UIKit.PanelColor, true);
        box.gameObject.AddComponent<TransmissionClick>().owner = panel;
        RectTransform stripe = UIBuild.Rect("Stripe", box, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(6f, 0f));
        UIBuild.Image(stripe, UIKit.Accent);

        panel.group = box.gameObject.AddComponent<CanvasGroup>();
        panel.group.alpha = 0f;
        panel.group.blocksRaycasts = false;

        TMP_Text header = TransmissionLine(box, 16f, UIKit.Accent, -14f);
        header.text = "INCOMING TRANSMISSION";
        header.characterSpacing = 10f;
        panel.speaker = TransmissionLine(box, 24f, UIKit.TextColor, -40f);
        panel.speaker.fontStyle = FontStyles.Bold;
        panel.quote = TransmissionLine(box, 24f, UIKit.TextColor, -76f);
        panel.quote.fontStyle = FontStyles.Italic;
        panel.quote.textWrappingMode = TextWrappingModes.Normal;
        panel.quote.rectTransform.sizeDelta = new Vector2(-60f, 64f);
        UIBuild.Save(host, "TransmissionPanel");
    }

    private static TMP_Text TransmissionLine(RectTransform box, float size, Color color, float y)
    {
        TMP_Text text = UIBuild.Text(box, "", size, color, TextAlignmentOptions.TopLeft);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(10f, y);
        rect.sizeDelta = new Vector2(-60f, size * 1.4f);
        return text;
    }

    private static void BuildReplayHud()
    {
        GameObject canvas = UIBuild.Canvas("ReplayHud", 900);
        ReplayHud hud = canvas.AddComponent<ReplayHud>();

        hud.topBar = UIBuild.Rect("Letterbox Top", canvas.transform, new Vector2(0f, 1f), Vector2.one, new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        UIBuild.Image(hud.topBar, Color.black);
        hud.bottomBar = UIBuild.Rect("Letterbox Bottom", canvas.transform, Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);
        UIBuild.Image(hud.bottomBar, Color.black);

        hud.panel = UIBuild.Rect("Controls", canvas.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(1500f, 118f));
        UIBuild.Image(hud.panel, UIKit.PanelColor, true);
        Vector2 topLeft = new Vector2(0f, 1f);

        TMP_Text title = UIBuild.Text(hud.panel, "<b>BATTLE REPLAY</b>", 20f, UIKit.Accent);
        Place(title.rectTransform, topLeft, new Vector2(24f, -10f), new Vector2(260f, 28f));
        hud.shotLabel = UIBuild.Text(hud.panel, "", 20f, UIKit.MutedColor);
        Place(hud.shotLabel.rectTransform, topLeft, new Vector2(300f, -10f), new Vector2(900f, 28f));
        TMP_Text keys = UIBuild.Text(hud.panel, "Space play  ←/→ skip  [ ] speed  C camera  Tab next shot  H hide  Esc leave", 16f, UIKit.MutedColor, TextAlignmentOptions.MidlineRight);
        Place(keys.rectTransform, topLeft, new Vector2(760f, -10f), new Vector2(716f, 28f));

        RectTransform area = UIBuild.Rect("Timeline", hud.panel, topLeft, topLeft, topLeft, new Vector2(24f, -44f), new Vector2(1452f, 26f));
        hud.timeline = TimelineSlider(area);

        float x = 24f, y = -78f;
        hud.back30 = HudButton(hud.panel, ref x, y, 70f, "-30s", out _);
        hud.back5 = HudButton(hud.panel, ref x, y, 70f, "-5s", out _);
        hud.playButton = HudButton(hud.panel, ref x, y, 110f, "Pause", out hud.playLabel);
        hud.forward5 = HudButton(hud.panel, ref x, y, 70f, "+5s", out _);
        hud.forward30 = HudButton(hud.panel, ref x, y, 70f, "+30s", out _);
        x += 20f;
        hud.slower = HudButton(hud.panel, ref x, y, 44f, "-", out _);
        RectTransform speedRect = UIBuild.Rect("Speed", hud.panel, topLeft, topLeft, topLeft, new Vector2(x, y), new Vector2(80f, 32f));
        hud.speedLabel = UIBuild.Text(speedRect, "1x", 20f, UIKit.TextColor, TextAlignmentOptions.Center);
        x += 88f;
        hud.faster = HudButton(hud.panel, ref x, y, 44f, "+", out _);
        x += 20f;
        hud.cameraButton = HudButton(hud.panel, ref x, y, 190f, "Cinematic", out hud.cameraLabel);
        hud.nextShot = HudButton(hud.panel, ref x, y, 130f, "Next shot", out _);
        hud.clock = UIBuild.Text(hud.panel, "", 22f, UIKit.TextColor, TextAlignmentOptions.MidlineRight);
        Place(hud.clock.rectTransform, topLeft, new Vector2(1100f, y), new Vector2(220f, 30f));
        float exitX = 1476f - 130f;
        hud.leave = HudButton(hud.panel, ref exitX, y, 130f, "Leave", out _);
        UIBuild.Save(canvas, "ReplayHud");
    }

    private static Slider TimelineSlider(RectTransform area)
    {
        RectTransform track = UIBuild.Rect("Track", area, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 6f));
        UIBuild.Image(track, new Color(1f, 1f, 1f, 0.15f), true);
        RectTransform fillArea = UIBuild.Fill("Fill Area", track);
        RectTransform fill = UIBuild.Rect("Fill", fillArea, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        UIBuild.Image(fill, UIKit.Accent);
        RectTransform handleArea = UIBuild.Fill("Handle Area", track);
        RectTransform handle = UIBuild.Rect("Handle", handleArea, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 30f));
        Image handleImage = UIBuild.Image(handle, UIKit.TextColor, true);
        Slider slider = track.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;
        track.gameObject.AddComponent<EventTrigger>();
        return slider;
    }

    private static Button HudButton(RectTransform panel, ref float x, float y, float width, string text, out TMP_Text label)
    {
        Vector2 topLeft = new Vector2(0f, 1f);
        RectTransform rect = UIBuild.Rect(text, panel, topLeft, topLeft, topLeft, new Vector2(x, y), new Vector2(width, 32f));
        Image image = UIBuild.Image(rect, new Color(1f, 1f, 1f, 0.08f), true);
        Button button = UIBuild.PlainButton(rect, image);
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1f, 0.74f, 0.32f, 1f);
        colors.pressedColor = new Color(1f, 0.6f, 0.2f, 1f);
        button.colors = colors;
        label = UIBuild.Text(rect, text, 18f, UIKit.TextColor, TextAlignmentOptions.Center);
        x += width + 8f;
        return button;
    }

    public static void PatchReinforcementIcons()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || asset.GetComponent<IconShipRef>() == null) continue;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            PatchIcon(root.GetComponent<IconShipRef>());
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    public static void PatchIcon(IconShipRef icon)
    {
        if (icon == null) return;
        RectTransform rect = (RectTransform)icon.transform;
        foreach (string old in new[] { "CountBadge", "DropHeight" })
        {
            Transform stale = rect.Find(old);
            if (stale != null) Object.DestroyImmediate(stale.gameObject);
        }

        RectTransform holder = UIBuild.Rect("CountBadge", rect, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-2f, 2f), new Vector2(48f, 22f));
        UIBuild.Image(holder, new Color(0f, 0f, 0f, 0.65f));
        icon.badge = UIBuild.Text(holder, "", 16f, UIKit.Accent, TextAlignmentOptions.Center);
        icon.badge.fontStyle = FontStyles.Bold;
        holder.gameObject.SetActive(false);

        RectTransform drop = UIBuild.Rect("DropHeight", rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(110f, 24f));
        UIBuild.Image(drop, new Color(0f, 0f, 0f, 0.7f));
        icon.heightLabel = UIBuild.Text(drop, "", 15f, new Color(0.45f, 0.9f, 1f), TextAlignmentOptions.Center);
        drop.gameObject.SetActive(false);
    }
}
