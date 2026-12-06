using TMPro;
using UnityEngine;

public enum PowerMarkerStyle { RingGauge, Pips, SlimChevrons }

[DisallowMultipleComponent]
public class FleetMapIcon : MonoBehaviour
{
    [Header("Look")]
    public float iconSize = 1.2f;
    public float hoverHeight = 0.4f;
    public bool hideShipModel = true;
    public float referenceCameraDistance = 16f;
    public float maxZoomScale = 2.5f;
    public Color fillColor = new Color(0.05f, 0.07f, 0.11f, 0.92f);
    public Color powerColor = new Color(1f, 0.82f, 0.35f);
    public Color unlitPowerColor = new Color(1f, 1f, 1f, 0.18f);
    public Color selectedColor = new Color(1f, 1f, 1f, 0.9f);
    public Color dropTargetColor = new Color(1f, 0.78f, 0.25f, 1f);

    [Header("Power tiers")]
    public PowerMarkerStyle powerStyle = PowerMarkerStyle.RingGauge;
    public float[] powerThresholds = { 1f, 200f, 450f, 800f, 1300f };

    private const int MaxMarkers = 8;

    private GalacticFleet fleet;
    private Transform root;
    private SpriteRenderer ring;
    private SpriteRenderer fill;
    private SpriteRenderer selection;
    private TextMeshPro countText;
    private TextMeshPro deliveryText;
    public Color deliveryColor = new Color(1f, 0.7f, 0.25f);
    private SpriteRenderer[] markers = new SpriteRenderer[0];
    private Transform markerRoot;
    private PowerMarkerStyle builtStyle;
    private Camera cam;

    private int shownCount = -1;
    private int shownTier = -1;
    private Color shownFaction;

    private FleetIconView view;

    public Transform Root => root;

    public static int TierFor(float power, float[] thresholds)
    {
        int tier = 0;
        for (int i = 0; i < thresholds.Length; i++)
        {
            if (power >= thresholds[i]) tier = i + 1;
        }
        return tier;
    }

    public bool IsIconPart(Transform part)
    {
        return root != null && part != null && part.IsChildOf(root);
    }

    private void Awake()
    {
        fleet = GetComponent<GalacticFleet>();
        Build();

        if (hideShipModel)
        {
            HideShipModel();
        }
    }

    private void Build()
    {
        FleetIconView prefab = UIPrefabs.Load<FleetIconView>("MapMarkers/FleetIcon");
        if (prefab == null) return;
        view = Instantiate(prefab, transform, false);
        view.name = "MapIcon";
        root = view.transform;
        SetLayer(root, gameObject.layer);

        float parentScale = Mathf.Max(0.0001f, transform.lossyScale.x);
        root.localScale = Vector3.one * (iconSize / parentScale);
        root.position = transform.position + Vector3.up * hoverHeight;

        selection = view.selection;
        selection.enabled = false;
        fill = view.fill;
        fill.color = fillColor;
        ring = view.ring;
        countText = view.count;
        deliveryText = view.delivery;
        deliveryText.color = deliveryColor;
        deliveryText.enabled = false;
        markerRoot = view.markerRoot;

        BuildMarkers();
    }

    private static void SetLayer(Transform part, int layer)
    {
        part.gameObject.layer = layer;
        foreach (Transform child in part) SetLayer(child, layer);
    }

    private void BuildMarkers()
    {
        foreach (SpriteRenderer marker in markers)
        {
            if (marker != null) Destroy(marker.gameObject);
        }
        builtStyle = powerStyle;

        int count = Mathf.Min(MaxMarkers, powerThresholds.Length);
        markers = new SpriteRenderer[count];

        for (int i = 0; i < count; i++)
        {
            switch (powerStyle)
            {
                case PowerMarkerStyle.RingGauge:
                    markers[i] = CreateMarker($"Gauge{i + 1}", view.arc, new Vector3(0f, 0f, -0.005f), 1.2f);
                    markers[i].transform.localRotation = Quaternion.Euler(0f, 0f, -360f / count * i);
                    break;

                case PowerMarkerStyle.Pips:
                    float x = (i - (count - 1) * 0.5f) * 0.26f;
                    markers[i] = CreateMarker($"Pip{i + 1}", view.pip, new Vector3(x, -0.8f, -0.01f), 0.2f);
                    break;

                default:
                    markers[i] = CreateMarker($"Chevron{i + 1}", view.chevron, new Vector3(0f, -0.74f - i * 0.12f, -0.01f), 0.6f);
                    break;
            }
        }

        shownTier = -1;
    }

    private SpriteRenderer CreateMarker(string partName, Sprite sprite, Vector3 localPosition, float scale)
    {
        SpriteRenderer renderer = Instantiate(view.markerPrefab, markerRoot, false);
        renderer.name = partName;
        renderer.gameObject.layer = gameObject.layer;
        renderer.transform.localPosition = localPosition;
        renderer.transform.localScale = Vector3.one * scale;
        renderer.sprite = sprite;
        return renderer;
    }

    private void HideShipModel()
    {
        foreach (MeshRenderer model in GetComponentsInChildren<MeshRenderer>(true))
        {
            if (IsIconPart(model.transform)) continue;

            if (model.transform == transform)
            {
                model.forceRenderingOff = true;
            }
            else
            {
                model.gameObject.SetActive(false);
            }
        }
    }

    private void LateUpdate()
    {
        if (root == null) return;

        if (cam == null) cam = Camera.main;
        if (cam != null)
        {
            root.rotation = cam.transform.rotation;
        }
        root.position = transform.position + Vector3.up * hoverHeight;

        float zoom = 1f;
        if (cam != null && referenceCameraDistance > 0f)
        {
            float distance = Vector3.Distance(cam.transform.position, root.position);
            zoom = Mathf.Clamp(distance / referenceCameraDistance, 1f, maxZoomScale);
        }
        root.localScale = Vector3.one * (iconSize * zoom / Mathf.Max(0.0001f, transform.lossyScale.x));

        if (powerStyle != builtStyle || markers.Length != Mathf.Min(MaxMarkers, powerThresholds.Length))
        {
            BuildMarkers();
        }

        RefreshContents();
        RefreshHighlight();
    }

    private void RefreshContents()
    {
        if (fleet == null) return;

        int count = fleet.ships.Count;
        int tier = Mathf.Min(markers.Length, TierFor(Strength.Of(fleet), powerThresholds));
        Color factionColor = fleet.faction != null ? fleet.faction.color : Color.gray;

        bool showUnlit = powerStyle != PowerMarkerStyle.SlimChevrons;
        for (int i = 0; i < markers.Length; i++)
        {
            markers[i].enabled = fleet.IsRevealed && (i < tier || showUnlit);
        }

        bool gathering = !string.IsNullOrEmpty(fleet.pendingDelivery);
        bool enRoute = !gathering && !string.IsNullOrEmpty(fleet.deliveringTo);
        bool delivering = (gathering || enRoute) && fleet.faction != null && fleet.faction.isPlayerFaction && fleet.IsRevealed;
        deliveryText.enabled = delivering;
        if (delivering) deliveryText.text = gathering ? $"BUILD ORDER  > {fleet.pendingDelivery}" : $"CONVOY  > {fleet.deliveringTo}";

        if (count == shownCount && tier == shownTier && factionColor == shownFaction) return;

        shownCount = count;
        shownTier = tier;
        shownFaction = factionColor;

        ring.color = Color.Lerp(factionColor, Color.white, 0.2f);
        countText.text = count.ToString();

        for (int i = 0; i < markers.Length; i++)
        {
            markers[i].color = i < tier ? powerColor : unlitPowerColor;
        }
    }

    private void RefreshHighlight()
    {
        GalacticMapManager map = GalacticMapManager.Instance;
        bool isDropTarget = map != null && map.DropTargetFleet == fleet;
        bool isSelected = map != null && map.IsSelected(fleet);

        bool show = fleet != null && fleet.IsRevealed && (isDropTarget || isSelected);
        selection.enabled = show;
        if (!show) return;

        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
        Color color = isDropTarget ? dropTargetColor : selectedColor;
        color.a *= isDropTarget ? 1f : pulse;
        selection.color = color;
        selection.transform.localScale = Vector3.one * (isDropTarget ? 1.6f : 1.45f);
    }

    private void OnValidate()
    {
        shownCount = -1;
    }
}
