using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class TroopMarkerLayer : MonoBehaviour
{
    public static TroopMarkerLayer Instance { get; private set; }

    private const float PickRadiusPixels = 24f;
    private const float IconSize = 0.7f;
    private const float ReferenceCameraDistance = 16f;
    private const float MaxZoomScale = 2.5f;
    private const float SpotDrop = 0.75f;
    private const float FanSpacing = 0.8f;

    public TroopMarkerView markerPrefab;
    public LineRenderer linePrefab;

    private class Marker
    {
        public Transform root;
        public TroopMarkerView view;
        public Planet planet;
        public Faction faction;
        public bool used;
        public int shownCount = -1;
    }

    private readonly Dictionary<(Planet, Faction), Marker> markers = new Dictionary<(Planet, Faction), Marker>();
    private readonly List<(Marker marker, Vector3 spot, int count, bool contested)> shown = new List<(Marker, Vector3, int, bool)>();
    private const float RefreshInterval = 0.25f;
    private float nextRefresh;
    private Camera cam;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public static Vector3 SpotFor(Planet planet) => planet.PlanetSpotPosition + Vector3.back * SpotDrop;

    private static bool Visible(Planet planet, Faction player)
    {
        if (player == null) return false;
        if (planet.owner == player || GroundWar.HoldsAnySector(planet, player)) return true;
        return FogOfWar.CanSee(planet);
    }

    private void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + RefreshInterval;
            Refresh();
        }
        foreach ((Marker marker, Vector3 spot, int count, bool contested) in shown)
        {
            if (marker.root != null) Place(marker, spot, count, contested);
        }
    }

    private void Refresh()
    {
        shown.Clear();
        Faction player = SpyProbes.Player;
        foreach (Marker marker in markers.Values) marker.used = false;

        foreach (Planet planet in Planet.All)
        {
            if (planet == null || !planet.GroundBattlesEnabled || !Visible(planet, player)) continue;
            List<(Faction faction, int count)> sides = planet.Sectors
                .Where(s => s.owner != null && s.troops.Count > 0)
                .GroupBy(s => s.owner)
                .Select(g => (g.Key, g.Sum(s => s.troops.Count)))
                .OrderByDescending(side => side.Item1 == planet.owner)
                .ToList();

            for (int i = 0; i < sides.Count; i++)
            {
                (Faction faction, int count) = sides[i];
                if (!markers.TryGetValue((planet, faction), out Marker marker))
                {
                    marker = MakeMarker(planet, faction);
                    markers[(planet, faction)] = marker;
                }
                marker.used = true;
                float offset = (i - (sides.Count - 1) * 0.5f) * FanSpacing;
                shown.Add((marker, SpotFor(planet) + Vector3.right * offset, count, GroundWar.IsContested(planet)));
            }
        }

        foreach (KeyValuePair<(Planet, Faction), Marker> entry in markers.Where(m => !m.Value.used || m.Key.Item1 == null).ToList())
        {
            if (entry.Value.root != null) Destroy(entry.Value.root.gameObject);
            markers.Remove(entry.Key);
        }
    }

    private const float SnapRadius = 1.6f;
    private const float DragThresholdPixels = 8f;

    private Marker dragging;
    private Vector3 dragStart;
    private bool dragMoved;
    private Planet dropPlanet;
    private LineRenderer dragLine;

    public bool IsDragging => dragging != null;

    public bool TryBeginDrag(Vector3 mousePosition)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;
        Marker best = null;
        float bestDistance = PickRadiusPixels;
        foreach (Marker marker in markers.Values)
        {
            if (marker.root == null || !marker.root.gameObject.activeSelf) continue;
            Vector3 screen = cam.WorldToScreenPoint(marker.root.position);
            if (screen.z < 0f) continue;
            float distance = Vector2.Distance(screen, mousePosition);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = marker;
            }
        }
        if (best == null) return false;
        dragging = best;
        dragStart = mousePosition;
        dragMoved = false;
        dropPlanet = null;
        return true;
    }

    private void Update()
    {
        if (dragging == null) return;
        if (dragging.root == null || dragging.planet == null) { EndDrag(); return; }
        if (Input.GetMouseButtonDown(1)) { EndDrag(); return; }
        if (!dragMoved && Vector2.Distance(Input.mousePosition, dragStart) > DragThresholdPixels) dragMoved = true;

        Faction player = SpyProbes.Player;
        bool ours = player != null && dragging.faction == player;
        if (dragMoved && ours) UpdateDragLine(player);

        if (Input.GetMouseButtonUp(0) || !Input.GetMouseButton(0))
        {
            Marker marker = dragging;
            Planet target = dropPlanet;
            bool moved = dragMoved;
            EndDrag();
            if (!moved)
            {
                FleetPanel.Instance?.Show(marker.planet);
                PlanetBuildPanel.Instance?.ShowGround(marker.planet);
            }
            else if (ours && target != null) MoveGarrison(marker.planet, target, player);
        }
    }

    private void UpdateDragLine(Faction player)
    {
        EnsureLine();
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        Vector3 origin = dragging.root.position;
        Plane plane = new Plane(Vector3.up, origin);
        Vector3 point = plane.Raycast(ray, out float enter) ? ray.GetPoint(enter) : origin;

        dropPlanet = null;
        float best = SnapRadius * SnapRadius;
        foreach (Planet planet in Planet.All)
        {
            if (planet == null || planet == dragging.planet) continue;
            Vector3 offset = planet.transform.position - point;
            offset.y = 0f;
            if (offset.sqrMagnitude < best) { best = offset.sqrMagnitude; dropPlanet = planet; }
        }
        List<Planet> route = dropPlanet != null ? GalacticPathfinder.FindPath(dragging.planet, dropPlanet, player) : null;
        bool valid = route != null && route.Count >= 2;
        if (!valid) dropPlanet = null;

        Vector3 lift = Vector3.up * 0.1f;
        if (valid)
        {
            dragLine.positionCount = route.Count;
            dragLine.SetPosition(0, origin + lift);
            for (int i = 1; i < route.Count; i++) dragLine.SetPosition(i, route[i].transform.position + lift);
        }
        else
        {
            dragLine.positionCount = 2;
            dragLine.SetPosition(0, origin + lift);
            dragLine.SetPosition(1, point + lift);
        }
        Color tint = player.color;
        dragLine.startColor = dragLine.endColor = valid ? new Color(tint.r, tint.g, tint.b, 0.85f) : new Color(1f, 1f, 1f, 0.35f);

        int regiments = GroundWar.LaunchableAt(dragging.planet, player, true).Count;
        PlanetTooltip.Instance?.SetRouteInfo(valid
            ? $"<b>Garrison of {dragging.planet.planetName}</b>  {MapText.Plural(regiments, "regiment")} lift off in transports  |  {MapText.Plural(route.Count - 1, "jump")}"
            : MapText.Tint("Drop on a planet to send the whole garrison there", MapText.Muted));
    }

    private void MoveGarrison(Planet from, Planet to, Faction player)
    {
        if (!GroundWar.CanLaunch(from, player, true)) { Toast.Show("No regiments to lift."); return; }
        GalacticFleet fleet = GroundWar.LaunchAll(from, player);
        if (fleet == null) { Toast.Show($"No free fleet slot at {from.planetName} to lift the garrison."); return; }
        if (!fleet.TrySetDestination(to)) Toast.Show($"Garrison lifted into orbit, but it cannot reach {to.planetName}.");
        else Toast.Show($"Garrison of {from.planetName} bound for {to.planetName}.");
    }

    private void EndDrag()
    {
        dragging = null;
        dropPlanet = null;
        if (dragLine != null) dragLine.positionCount = 0;
        PlanetTooltip.Instance?.SetRouteInfo(null);
    }

    private void EnsureLine()
    {
        if (dragLine != null) return;
        dragLine = Instantiate(linePrefab, transform, false);
        dragLine.name = "GarrisonOrderLine";
        dragLine.positionCount = 0;
    }

    private void Place(Marker marker, Vector3 position, int count, bool contested)
    {
        marker.root.position = position + Vector3.up * 0.4f;
        float zoom = 1f;
        if (cam != null)
        {
            marker.root.rotation = cam.transform.rotation;
            zoom = Mathf.Clamp(Vector3.Distance(cam.transform.position, marker.root.position) / ReferenceCameraDistance, 1f, MaxZoomScale);
        }
        marker.root.localScale = Vector3.one * IconSize * zoom;
        if (marker.shownCount != count)
        {
            marker.shownCount = count;
            marker.view.count.text = count.ToString();
        }
        float pulse = contested ? 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 4f) : 1f;
        Color tint = marker.faction != null ? marker.faction.color : Color.gray;
        marker.view.edge.color = new Color(tint.r, tint.g, tint.b, pulse);
    }

    private Marker MakeMarker(Planet planet, Faction faction)
    {
        TroopMarkerView view = Instantiate(markerPrefab, transform, false);
        return new Marker { root = view.transform, view = view, planet = planet, faction = faction };
    }
}
