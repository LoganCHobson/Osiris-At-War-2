using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

public static partial class UIPrefabBuilder
{
    private const string MapArt = "Assets/Art/Map/Generated";
    private const string MapMarkerFolder = "Assets/Resources/MapMarkers";
    private static readonly Color MarkerBody = new Color(0.05f, 0.07f, 0.11f, 0.92f);

    private static void BuildMapMarkers()
    {
        Directory.CreateDirectory(MapArt);
        Directory.CreateDirectory(MapMarkerFolder);
        Material material = MapSpriteMaterial();
        BuildTroopMarkers(material);
        BuildSpyProbes(material);
        BuildFleetIcon(material);
        BuildDeliveryMarkers();
    }

    private static void BuildDeliveryMarkers()
    {
        GameObject holder = new GameObject("Holder");
        TextMeshPro label = WorldText(holder.transform, "DeliveryMarker", Vector3.zero, 6f, new Color(1f, 0.7f, 0.25f), new Vector2(12f, 1.5f), 105);
        label.transform.SetParent(null, false);
        Object.DestroyImmediate(holder);
        TextMeshPro prefab = SaveWorld<TextMeshPro>(label, "DeliveryMarker");

        GameObject layer = new GameObject("DeliveryMarkers");
        layer.AddComponent<DeliveryMarkers>().labelPrefab = prefab;
        SaveWorld(layer, "DeliveryMarkers");
    }

    private static Material MapSpriteMaterial()
    {
        string path = $"{MapArt}/MapSprite.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Sprites/Default")) { name = "MapSprite" };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static GameObject SaveWorld(GameObject root, string name)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{MapMarkerFolder}/{name}.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static T SaveWorld<T>(Component root, string name) where T : Component => SaveWorld(root.gameObject, name).GetComponent<T>();

    private static void BuildTroopMarkers(Material material)
    {
        const int size = 96;
        Sprite shield = CenteredSprite("TroopShield", size, (x, y) => MapCoverage(ShieldDistance(x, y), size));
        Sprite ring = CenteredSprite("TroopRing", size, (x, y) => MapCoverage(Mathf.Abs(ShieldDistance(x, y) + 0.05f) - 0.05f, size));

        GameObject marker = new GameObject("TroopMarker");
        TroopMarkerView view = marker.AddComponent<TroopMarkerView>();
        view.body = MapSprite("Body", shield, marker.transform, 101, material);
        view.body.color = MarkerBody;
        view.edge = MapSprite("Edge", ring, marker.transform, 102, material);
        view.edge.transform.localScale = Vector3.one * 1.05f;
        view.count = WorldText(marker.transform, "Count", new Vector3(0f, 0.02f, -0.02f), 4.2f, Color.white, new Vector2(1.2f, 0.8f), 103);
        TroopMarkerView prefab = SaveWorld<TroopMarkerView>(view, "TroopMarker");

        GameObject layer = new GameObject("TroopMarkers");
        TroopMarkerLayer troops = layer.AddComponent<TroopMarkerLayer>();
        troops.markerPrefab = prefab;
        troops.linePrefab = OrderLine("GarrisonOrderLine", material);
        SaveWorld(layer, "TroopMarkers");
    }

    private static void BuildSpyProbes(Material material)
    {
        const int size = 96;
        Sprite diamond = CenteredSprite("ProbeDiamond", size, (x, y) => MapCoverage((Mathf.Abs(x) + Mathf.Abs(y) - 0.9f) * 0.7f, size));
        Sprite ring = CenteredSprite("ProbeRing", size, (x, y) => MapCoverage(Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.88f) - 0.06f, size));
        Sprite eye = CenteredSprite("ProbeEye", size, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float almond = MapCoverage((Mathf.Sqrt(x * x / 0.81f + y * y / 0.25f) - 1f) * 0.45f, size);
            float hole = MapCoverage(r - 0.32f, size);
            float pupil = MapCoverage(r - 0.17f, size);
            return Mathf.Max(almond * (1f - hole), pupil);
        });

        GameObject marker = new GameObject("SpyProbe");
        ProbeMarkerView view = marker.AddComponent<ProbeMarkerView>();
        view.ring = MapSprite("Ring", ring, marker.transform, 101, material);
        view.ring.transform.localScale = Vector3.one * 1.35f;
        view.body = MapSprite("Body", diamond, marker.transform, 102, material);
        view.body.color = MarkerBody;
        view.edge = MapSprite("Edge", ring, marker.transform, 103, material);
        view.edge.transform.localScale = Vector3.one * 0.95f;
        view.eye = MapSprite("Eye", eye, marker.transform, 104, material);
        view.eye.transform.localScale = Vector3.one * 0.5f;
        view.timer = WorldText(marker.transform, "Timer", new Vector3(0f, -0.85f, -0.02f), 3.4f, new Color(0.55f, 0.9f, 1f), new Vector2(3f, 0.6f), 105);
        ProbeMarkerView prefab = SaveWorld<ProbeMarkerView>(view, "SpyProbe");

        SpriteRenderer spot = MapSprite("ProbeSpot", ring, null, 95, material);
        SpriteRenderer spotPrefab = SaveWorld<SpriteRenderer>(spot, "ProbeSpot");

        GameObject layer = new GameObject("SpyProbes");
        SpyProbeLayer probes = layer.AddComponent<SpyProbeLayer>();
        probes.markerPrefab = prefab;
        probes.spotPrefab = spotPrefab;
        probes.linePrefab = OrderLine("ProbeOrderLine", material);
        SaveWorld(layer, "SpyProbes");
    }

    private static void BuildFleetIcon(Material material)
    {
        const int size = 128;
        Sprite hexFill = FleetSprite("FleetHexFill", size, size, (x, y) => MapCoverage(Hex(x, y, 0.92f), size));
        Sprite hexRing = FleetSprite("FleetHexRing", size, size, (x, y) => MapCoverage(Mathf.Abs(Hex(x, y, 0.84f)) - 0.09f, size));
        Sprite circleRing = FleetSprite("FleetSelection", size, size, (x, y) => MapCoverage(Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.9f) - 0.05f, size));
        Sprite chevron = FleetSprite("FleetChevron", size, size / 2, (x, y) => MapCoverage(Chevron(x, y), size));
        Sprite pip = FleetSprite("FleetPip", 64, 64, (x, y) => MapCoverage((Mathf.Abs(x) + Mathf.Abs(y) - 0.8f) * 0.7f, 64));
        Sprite arc = FleetSprite("FleetArc", size, size, (x, y) => MapCoverage(Arc(x, y, 0.88f, 0.06f, 27f), size));

        SpriteRenderer marker = MapSprite("PowerMarker", arc, null, 103, material);
        SpriteRenderer markerPrefab = SaveWorld<SpriteRenderer>(marker, "FleetPowerMarker");

        GameObject root = new GameObject("FleetIcon");
        FleetIconView view = root.AddComponent<FleetIconView>();
        view.selection = MapSprite("Selection", circleRing, root.transform, 100, material);
        view.selection.transform.localPosition = new Vector3(0f, 0f, 0.02f);
        view.selection.transform.localScale = Vector3.one * 1.45f;
        view.selection.enabled = false;
        view.fill = MapSprite("Fill", hexFill, root.transform, 101, material);
        view.fill.color = MarkerBody;
        view.ring = MapSprite("Ring", hexRing, root.transform, 102, material);
        view.ring.transform.localPosition = new Vector3(0f, 0f, -0.01f);

        view.markerRoot = new GameObject("PowerMarkers").transform;
        view.markerRoot.SetParent(root.transform, false);
        view.markerPrefab = markerPrefab;
        view.arc = arc;
        view.pip = pip;
        view.chevron = chevron;

        view.count = WorldText(root.transform, "Count", new Vector3(0f, 0.02f, -0.02f), 6f, Color.white, new Vector2(1.4f, 0.8f), 104);
        view.delivery = WorldText(root.transform, "BuildOrder", new Vector3(0f, 0.85f, -0.02f), 3.2f, new Color(1f, 0.7f, 0.25f), new Vector2(4f, 0.6f), 104);
        view.delivery.enabled = false;

        SphereCollider clickTarget = root.AddComponent<SphereCollider>();
        clickTarget.radius = 0.55f;
        clickTarget.center = new Vector3(0f, -0.2f, 0f);
        SaveWorld(root, "FleetIcon");
    }

    private static LineRenderer OrderLine(string name, Material material)
    {
        GameObject go = new GameObject(name);
        LineRenderer line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.widthMultiplier = 0.12f;
        line.positionCount = 0;
        line.sortingOrder = 90;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return SaveWorld<LineRenderer>(line, name);
    }

    private static SpriteRenderer MapSprite(string name, Sprite sprite, Transform parent, int order, Material material)
    {
        GameObject part = new GameObject(name);
        if (parent != null) part.transform.SetParent(parent, false);
        SpriteRenderer renderer = part.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.sortingOrder = order;
        return renderer;
    }

    private static TextMeshPro WorldText(Transform parent, string name, Vector3 position, float size, Color color, Vector2 box, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        TextMeshPro text = go.AddComponent<TextMeshPro>();
        text.transform.localPosition = position;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.color = color;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.rectTransform.sizeDelta = box;
        text.sortingOrder = order;
        return text;
    }

    private static float MapCoverage(float distance, int size) => Mathf.Clamp01(0.5f - distance * size * 0.5f);

    private static float ShieldDistance(float x, float y)
    {
        float top = y - 0.85f;
        float sides = Mathf.Abs(x) - 0.75f;
        float point = (Mathf.Abs(x) * 1.1f - (y + 0.95f)) * 0.7f;
        return Mathf.Max(top, Mathf.Max(sides, point));
    }

    private static float Hex(float x, float y, float radius)
    {
        x = Mathf.Abs(x);
        y = Mathf.Abs(y);
        return Mathf.Max(x, x * 0.5f + y * 0.866f) - radius * 0.866f;
    }

    private static float Chevron(float x, float y)
    {
        Vector2 p = new Vector2(Mathf.Abs(x), y);
        Vector2 a = new Vector2(0f, 0.15f);
        Vector2 b = new Vector2(0.62f, -0.15f);
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t) - 0.075f;
    }

    private static float Arc(float x, float y, float radius, float halfThickness, float halfSpanDegrees)
    {
        float r = Mathf.Sqrt(x * x + y * y);
        float ringDistance = Mathf.Abs(r - radius) - halfThickness;
        float angle = Mathf.Abs(Mathf.Atan2(x, y)) * Mathf.Rad2Deg;
        float spanDistance = (angle - halfSpanDegrees) * Mathf.Deg2Rad * radius;
        return Mathf.Max(ringDistance, spanDistance);
    }

    private static Sprite CenteredSprite(string name, int size, System.Func<float, float, float> alphaAt) =>
        WriteMapSprite(name, size, size, size, (px, py) => alphaAt((px + 0.5f) / size * 2f - 1f, (py + 0.5f) / size * 2f - 1f));

    private static Sprite FleetSprite(string name, int width, int height, System.Func<float, float, float> alphaAt)
    {
        float half = width * 0.5f;
        return WriteMapSprite(name, width, height, width, (px, py) => alphaAt((px + 0.5f - half) / half, (py + 0.5f - height * 0.5f) / half));
    }

    private static Sprite WriteMapSprite(string name, int width, int height, float pixelsPerUnit, System.Func<int, int, float> alphaAt)
    {
        string path = $"{MapArt}/{name}.png";
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[width * height];
        for (int py = 0; py < height; py++)
        {
            for (int px = 0; px < width; px++)
            {
                pixels[py * width + px] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alphaAt(px, py)) * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = pixelsPerUnit;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
