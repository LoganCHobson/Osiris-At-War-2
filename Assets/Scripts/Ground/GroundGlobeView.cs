using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GroundGlobeView : MonoBehaviour
{
    public static GroundGlobeView Instance { get; private set; }

    public const int GlobeLayer = 31;
    private static readonly Vector3 RigPosition = new Vector3(0f, -20000f, 0f);
    private static readonly Color Neutral = new Color(0.55f, 0.55f, 0.58f);
    private static readonly Color FrontLine = new Color(1f, 0.32f, 0.22f);
    private static readonly Color Warning = new Color(1f, 0.45f, 0.4f);
    private const int Subdivisions = 5;
    private const float BorderWidth = 0.022f;
    private const int MaxRegions = 16;
    private static readonly int SpinId = Shader.PropertyToID("_Spin");
    private static readonly int CentersId = Shader.PropertyToID("_Centers");
    private static readonly int RegionsId = Shader.PropertyToID("_Regions");
    private static readonly int OwnerColorsId = Shader.PropertyToID("_OwnerColors");
    private static readonly int RegionCountId = Shader.PropertyToID("_RegionCount");
    private static readonly int SelectedId = Shader.PropertyToID("_Selected");
    private const float RefreshInterval = 0.25f;

    [Header("Frame")]
    public GameObject root;
    public TMP_Text title;
    public TMP_Text subtitle;
    public Button closeButton;
    public Material globeMaterial;

    [Header("Globe")]
    public RawImage globeImage;
    public GroundGlobeSurface surface;
    public RectTransform markerLayer;
    public GroundRegionMarker markerPrefab;
    public RectTransform controlBar;
    public Image segmentPrefab;
    public TMP_Text controlLabel;

    [Header("Region")]
    public GameObject detailRoot;
    public TMP_Text regionTitle;
    public TMP_Text regionOwner;
    public TMP_Text regionText;
    public RectTransform slotList;
    public GroundSlotRow slotRowPrefab;
    public RectTransform missionList;
    public GroundMissionOptionView missionOptionPrefab;
    public TMP_Text missionBrief;
    public TMP_Text missionStatus;
    public PillButtonView launchButton;
    public PillButtonView autoResolveButton;
    public PillButtonView deportButton;
    public PillButtonView bombardButton;
    public GameObject operationsRoot;

    public bool IsOpen => root != null && root.activeSelf;

    private Planet planet;
    private int selected;
    private GroundMission pickedMission;
    private int pickedSlot = -1;
    private bool hasPick;
    private List<GroundMissions.Option> options = new List<GroundMissions.Option>();
    private readonly List<GroundMissionOptionView> optionRows = new List<GroundMissionOptionView>();
    private readonly Dictionary<int, GroundBuildingKind> choices = new Dictionary<int, GroundBuildingKind>();

    private GameObject rig;
    private Transform globe;
    private Camera globeCamera;

    private RenderTexture texture;
    private Quaternion rotation = Quaternion.identity;
    private float distance = 3.6f;
    private Material surfaceMaterial;
    private MeshRenderer bodyRenderer;
    private MeshRenderer atmosphere;
    private string paintedState;
    private float nextRefreshAt;

    private Vector3[] centers = new Vector3[0];
    private readonly List<GroundRegionMarker> markers = new List<GroundRegionMarker>();
    private readonly List<Image> segments = new List<Image>();
    private readonly List<GroundSlotRow> slotRows = new List<GroundSlotRow>();
    private int slotRowsFor = -1;

    private static Mesh sphere;

    private Faction Player => SpyProbes.Player;
    private Sector Selected => planet != null ? planet.Sectors.FirstOrDefault(s => s.index == selected) : null;

    public static void Open(Planet target)
    {
        if (Instance != null && target != null) Instance.Show(target);
    }

    private void Awake()
    {
        Instance = this;
        surface.view = this;
        closeButton.onClick.AddListener(Close);
        launchButton.button.onClick.AddListener(LaunchBattle);
        autoResolveButton.button.onClick.AddListener(AutoResolve);
        deportButton.button.onClick.AddListener(Deport);
        bombardButton.button.onClick.AddListener(Bombard);
        root.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (texture != null) texture.Release();
        if (rig != null) Destroy(rig);
        if (surfaceMaterial != null) Destroy(surfaceMaterial);
    }

    public void Show(Planet target)
    {
        planet = target;
        EnsureRig();
        Sector start = GroundWar.Capital(planet) ?? planet.Sectors.FirstOrDefault();
        selected = start != null ? start.index : 0;
        hasPick = false;
        choices.Clear();
        slotRowsFor = -1;
        rotation = Quaternion.identity;
        distance = 3.6f;
        BuildRegions();
        BuildMarkers();
        root.SetActive(true);
        rig.SetActive(true);
        UIBits.ModalOpen = true;
        paintedState = null;
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;
        root.SetActive(false);
        if (rig != null) rig.SetActive(false);
        UIBits.ModalOpen = false;
        UIBits.EscapeConsumedFrame = Time.frameCount;
        planet = null;
    }

    private void Update()
    {
        if (!IsOpen) return;
        if (planet == null || planet.Sectors.Count == 0) { Close(); return; }
        if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }

        rotation = Quaternion.AngleAxis(Time.unscaledDeltaTime * 2f, Vector3.up) * rotation;
        globe.localRotation = rotation;
        globeCamera.transform.localPosition = new Vector3(0f, 0f, -distance);

        if (Time.unscaledTime >= nextRefreshAt)
        {
            nextRefreshAt = Time.unscaledTime + RefreshInterval;
            Refresh();
        }
        PlaceMarkers();
    }

    public void Rotate(Vector2 delta)
    {
        rotation = Quaternion.AngleAxis(-delta.x * 0.3f, Vector3.up) * Quaternion.AngleAxis(delta.y * 0.3f, Vector3.right) * rotation;
    }

    public void Zoom(float amount)
    {
        distance = Mathf.Clamp(distance - amount * 0.25f, 2.4f, 5f);
    }

    public void Pick(Vector2 screenPosition)
    {
        RectTransform rect = globeImage.rectTransform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPosition, null, out Vector2 local)) return;
        Vector2 uv = new Vector2((local.x - rect.rect.xMin) / rect.rect.width, (local.y - rect.rect.yMin) / rect.rect.height);
        Ray ray = globeCamera.ViewportPointToRay(new Vector3(uv.x, uv.y, 0f));
        Vector3 origin = ray.origin - globe.position;
        float b = Vector3.Dot(origin, ray.direction);
        float c = origin.sqrMagnitude - 1f;
        float h = b * b - c;
        if (h < 0f) return;
        Vector3 hit = (origin + ray.direction * (-b - Mathf.Sqrt(h))).normalized;
        Vector3 dir = Quaternion.Inverse(rotation) * hit;
        Nearest(dir, out int region, out _, out _);
        Select(planet.Sectors[region].index);
    }

    private void Select(int index)
    {
        if (selected == index) return;
        selected = index;
        hasPick = false;
        slotRowsFor = -1;
        paintedState = null;
        Refresh();
    }

    private void EnsureRig()
    {
        if (rig != null) return;
        if (Camera.main != null) Camera.main.cullingMask &= ~(1 << GlobeLayer);

        rig = new GameObject("GroundGlobeRig");
        rig.transform.position = RigPosition;
        GameObject body = new GameObject("Globe", typeof(MeshFilter), typeof(MeshRenderer));
        body.layer = GlobeLayer;
        body.transform.SetParent(rig.transform, false);
        globe = body.transform;
        body.GetComponent<MeshFilter>().sharedMesh = Sphere();
        bodyRenderer = body.GetComponent<MeshRenderer>();
        bodyRenderer.sharedMaterial = Resources.Load<Material>("Planets/Planet");
        atmosphere = Shell("Atmosphere", 1.02f, Resources.Load<Material>("Planets/PlanetAtmosphere"));
        surfaceMaterial = new Material(globeMaterial) { name = "GroundGlobeSurface", renderQueue = 3100 };
        surfaceMaterial.EnableKeyword("_GLOBE_SURFACE");
        Shell("Regions", 1.002f, surfaceMaterial);

        GameObject eye = new GameObject("GlobeCamera", typeof(Camera));
        eye.transform.SetParent(rig.transform, false);
        eye.transform.localPosition = new Vector3(0f, 0f, -distance);
        globeCamera = eye.GetComponent<Camera>();
        globeCamera.cullingMask = 1 << GlobeLayer;
        globeCamera.clearFlags = CameraClearFlags.SolidColor;
        globeCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        globeCamera.fieldOfView = 34f;
        globeCamera.nearClipPlane = 0.1f;
        globeCamera.farClipPlane = 20f;
        texture = new RenderTexture(2048, 2048, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "GroundGlobe" };
        globeCamera.targetTexture = texture;
        globeImage.texture = texture;
        rig.SetActive(false);
    }

    private static Mesh Sphere()
    {
        if (sphere != null) return sphere;
        List<Vector3> vertices = new List<Vector3>();
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        foreach (Vector3 v in new[]
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
        }) vertices.Add(v.normalized);
        List<int> faces = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
        };
        for (int s = 0; s < Subdivisions; s++)
        {
            Dictionary<long, int> cache = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int found)) return found;
                vertices.Add(((vertices[a] + vertices[b]) * 0.5f).normalized);
                cache[key] = vertices.Count - 1;
                return vertices.Count - 1;
            }
            List<int> next = new List<int>(faces.Count * 4);
            for (int i = 0; i < faces.Count; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = next;
        }
        sphere = new Mesh { name = "GroundGlobe", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        sphere.SetVertices(vertices);
        sphere.SetNormals(vertices);
        sphere.SetTriangles(faces, 0);
        sphere.RecalculateBounds();
        return sphere;
    }

    private MeshRenderer Shell(string name, float scale, Material material)
    {
        GameObject shell = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        shell.layer = GlobeLayer;
        shell.transform.SetParent(globe, false);
        shell.transform.localScale = Vector3.one * scale;
        shell.GetComponent<MeshFilter>().sharedMesh = Sphere();
        MeshRenderer renderer = shell.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    private void BuildRegions()
    {
        centers = GroundRegions.Centers(planet);
        PlanetAppearance look = planet.Appearance;
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        look.ApplyTo(block);
        block.SetFloat(SpinId, 0f);
        bodyRenderer.SetPropertyBlock(block);
        if (atmosphere != null)
        {
            atmosphere.SetPropertyBlock(block);
            atmosphere.transform.localScale = Vector3.one * (1f + look.atmosphereThickness);
            atmosphere.enabled = look.atmosphereIntensity > 0.01f;
        }
        surfaceMaterial.SetColor("_FrontLine", FrontLine);
        surfaceMaterial.SetColor("_Accent", UIKit.Accent);
        surfaceMaterial.SetFloat("_Border", BorderWidth);
        Vector4[] packed = new Vector4[MaxRegions];
        for (int i = 0; i < centers.Length && i < MaxRegions; i++) packed[i] = centers[i];
        surfaceMaterial.SetVectorArray(CentersId, packed);
        surfaceMaterial.SetFloat(RegionCountId, Mathf.Min(centers.Length, MaxRegions));
    }

    private void Nearest(Vector3 v, out int first, out int second, out float gap) => GroundRegions.Nearest(centers, v, out first, out second, out gap);

    private static Color OwnerColor(Faction owner) => owner != null ? owner.color : Neutral;

    private void Paint()
    {
        string state = selected + "|" + string.Join(",", planet.Sectors.Select(s => s.owner != null ? s.owner.GetInstanceID() : 0));
        if (state == paintedState) return;
        paintedState = state;
        Vector4[] regions = new Vector4[MaxRegions];
        Vector4[] colors = new Vector4[MaxRegions];
        List<Faction> owners = new List<Faction>();
        for (int i = 0; i < planet.Sectors.Count && i < MaxRegions; i++)
        {
            Faction owner = planet.Sectors[i].owner;
            int id = owners.IndexOf(owner);
            if (id < 0) { owners.Add(owner); id = owners.Count - 1; }
            regions[i] = new Vector4(id, owner != null ? 0.38f : 0.12f, 0f, 0f);
            colors[i] = OwnerColor(owner);
        }
        surfaceMaterial.SetVectorArray(RegionsId, regions);
        surfaceMaterial.SetVectorArray(OwnerColorsId, colors);
        surfaceMaterial.SetFloat(SelectedId, planet.Sectors.FindIndex(s => s.index == selected));
    }

    private void BuildMarkers()
    {
        foreach (GroundRegionMarker marker in markers) Destroy(marker.gameObject);
        markers.Clear();
        foreach (Image segment in segments) Destroy(segment.gameObject);
        segments.Clear();
        for (int r = 0; r < planet.Sectors.Count; r++)
        {
            int index = planet.Sectors[r].index;
            GroundRegionMarker marker = Instantiate(markerPrefab, markerLayer);
            marker.button.onClick.AddListener(() => Select(index));
            markers.Add(marker);
            Image segment = Instantiate(segmentPrefab, controlBar);
            segment.GetComponent<Button>()?.onClick.AddListener(() => Select(index));
            segments.Add(segment);
        }
    }

    private void PlaceMarkers()
    {
        RectTransform rect = globeImage.rectTransform;
        Vector3 cameraDir = (globeCamera.transform.position - globe.position).normalized;
        for (int r = 0; r < markers.Count && r < centers.Length; r++)
        {
            Vector3 world = globe.position + rotation * centers[r] * 1.02f;
            float facing = Vector3.Dot(rotation * centers[r], cameraDir);
            GroundRegionMarker marker = markers[r];
            marker.group.alpha = Mathf.Clamp01((facing - 0.05f) * 4f);
            marker.group.blocksRaycasts = facing > 0.2f;
            Vector3 viewport = globeCamera.WorldToViewportPoint(world);
            Vector2 local = new Vector2(rect.rect.xMin + viewport.x * rect.rect.width, rect.rect.yMin + viewport.y * rect.rect.height);
            Vector3 position = markerLayer.InverseTransformPoint(rect.TransformPoint(local));
            ((RectTransform)marker.transform).anchoredPosition = position;
        }
    }

    private bool Known => planet != null && (planet.owner == Player || FogOfWar.CanSee(planet) || planet.Sectors.Any(s => s.owner == Player));

    private void Refresh()
    {
        if (planet == null) return;
        Paint();
        Faction player = Player;
        bool known = Known;

        title.text = planet.planetName.ToUpperInvariant();
        Faction orbit = GroundWar.OrbitHolder(planet);
        List<string> status = new List<string>();
        status.Add(planet.owner != null ? $"Held by {FactionName(planet.owner)}" : "Unclaimed");
        status.Add(orbit == null ? "Orbit open" : orbit == player ? "We hold orbit" : $"{FactionName(orbit)} holds orbit");
        if (GroundCampaign.IsBesieged(planet)) status.Add($"Under siege {ShipInfo.Time(GroundCampaign.SiegeTime(planet))}");
        if (GroundWar.ProductionHalted(planet)) status.Add("Production halted");
        string blocked = GroundCampaign.ConstructionBlockedReason(planet);
        if (blocked != null) status.Add(blocked);
        subtitle.text = string.Join("  ·  ", status);

        int held = planet.Sectors.Count(s => s.owner == player);
        controlLabel.text = $"LIBERATION  {held} / {planet.Sectors.Count}";
        for (int r = 0; r < planet.Sectors.Count && r < segments.Count; r++)
        {
            Sector region = planet.Sectors[r];
            Color color = OwnerColor(region.owner);
            color.a = region.index == selected ? 1f : 0.7f;
            segments[r].color = color;
            string detail = known ? $"{region.troops.Count} regiments  ·  {region.StructureCount} buildings" : "Unknown";
            if (GroundCampaign.IsBombarding(planet, region)) detail += "  ·  BOMBARDED";
            markers[r].Set((region.capital ? "★ " : "") + region.name, detail, MissionLine(region, player), color, region.index == selected);
        }

        RefreshRegion(player, known);
    }

    private static string FactionName(Faction faction) => faction == null ? "nobody" : string.IsNullOrEmpty(faction.factionName) ? faction.name : faction.factionName;

    private void RefreshRegion(Faction player, bool known)
    {
        Sector region = Selected;
        detailRoot.SetActive(region != null);
        if (region == null) return;
        bool mine = region.owner != null && region.owner == player;

        regionTitle.text = region.capital ? $"{region.name}  <size=60%><color=#{ColorUtility.ToHtmlStringRGB(UIKit.Accent)}>CAPITAL</color></size>" : region.name;
        regionOwner.text = region.owner == null ? "UNCLAIMED" : FactionName(region.owner).ToUpperInvariant();
        regionOwner.color = region.owner != null ? Color.Lerp(region.owner.color, Color.white, 0.25f) : UIKit.MutedColor;

        List<string> lines = new List<string>();
        if (known || mine)
        {
            if (region.troops.Count == 0) lines.Add("No troops");
            else
            {
                IEnumerable<string> groups = region.troops.GroupBy(a => a.type != null ? a.type.DisplayName : a.armyName).Select(g => g.Count() > 1 ? $"{g.Count()}x {g.Key}" : g.Key);
                lines.Add($"Troops ({region.Power:0} strength): {string.Join(", ", groups)}");
            }
            if (region.HasAvanti && region.avanti > 0.01f) lines.Add($"Avanti population {region.avanti * 100f:0}%");
            if (region.HasCaptives) lines.Add($"Captives held: {region.captives * 100f:0}%");
            if (region.deporting) lines.Add($"Deporting: {region.deportProgress * 100f:0}%");
            if (region.unrest > 0.05f) lines.Add($"Unrest {region.unrest * 100f:0}%");
            if (region.bombardment > 0.01f) lines.Add($"Bombarded: fortifications {(1f - GroundCampaign.Fortification(region)) * 100f:0}% down");
            if (region.owner != null && !GroundCampaign.Supplied(planet, region)) lines.Add(MapText.Tint("CUT OFF: no chain of held regions back to a city. Weaker in battle, starves in a siege, cannot recover.", MapText.Bad));
        }
        else lines.Add("No intelligence on this region.");
        regionText.text = string.Join("\n", lines);

        RefreshSlots(region, mine, known);
        bool ownWorld = player != null && planet.Sectors.All(s => s.owner == player);
        if (operationsRoot != null && operationsRoot.activeSelf == ownWorld) operationsRoot.SetActive(!ownWorld);
        RefreshMission(region, player, mine);
    }

    private void RefreshSlots(Sector region, bool mine, bool known)
    {
        int rows = region.slots.Count + (region.capital ? 1 : 0);
        if (slotRowsFor != region.index || slotRows.Count != rows)
        {
            foreach (GroundSlotRow row in slotRows) Destroy(row.gameObject);
            slotRows.Clear();
            slotRowsFor = region.index;
            if (region.capital) slotRows.Add(Instantiate(slotRowPrefab, slotList));
            for (int i = 0; i < region.slots.Count; i++)
            {
                int slot = i;
                GroundSlotRow row = Instantiate(slotRowPrefab, slotList);
                row.previous.onClick.AddListener(() => Choose(slot, -1));
                row.next.onClick.AddListener(() => Choose(slot, 1));
                row.action.onClick.AddListener(() => SlotAction(slot));
                slotRows.Add(row);
            }
        }

        int offset = 0;
        if (region.capital)
        {
            bool ruined = region.IsRuined(GroundBuildings.HeadquartersIndex);
            slotRows[0].Set("Headquarters", ruined ? "Ruined, under repair" : "Seat of planetary government", false, "", false, false, -1f);
            offset = 1;
        }
        for (int i = 0; i < region.slots.Count; i++)
        {
            GroundSlotRow row = slotRows[i + offset];
            GroundBuilding building = region.slots[i];
            if (!known && !mine) { row.Set("Building slot", "Unknown", false, "", false, false, -1f); continue; }
            if (building.Empty)
            {
                if (!mine) { row.Set("Empty slot", "Nothing built", false, "", false, false, -1f); continue; }
                GroundBuildingKind kind = Choice(i);
                bool can = GroundBuildings.CanBuild(planet, region, i, kind, region.owner, out string reason);
                string state = $"{GroundBuildings.Name(kind)}  ${GroundBuildings.Cost(kind)}  ·  {ShipInfo.Time(GroundBuildings.BuildTime(kind))}\n<size=85%>{(can ? GroundBuildings.Effect(kind) : $"<color=#{ColorUtility.ToHtmlStringRGB(Warning)}>{reason}</color>")}</size>";
                row.Set("Empty slot", state, true, "BUILD", true, can, -1f);
            }
            else if (building.UnderConstruction)
            {
                row.Set(GroundBuildings.Name(building.kind), $"Under construction  {building.progress * 100f:0}%", false, "CANCEL", mine, mine, building.progress);
            }
            else
            {
                bool ruined = region.IsRuined(i);
                row.Set(GroundBuildings.Name(building.kind), ruined ? "Ruined, under repair" : GroundBuildings.Effect(building.kind), false,
                    $"DEMOLISH +${Mathf.RoundToInt(GroundBuildings.Cost(building.kind) * GroundBuildings.DemolishRefund)}", mine, mine, -1f);
            }
        }
    }

    private GroundBuildingKind Choice(int slot)
    {
        if (!choices.TryGetValue(slot, out GroundBuildingKind kind)) kind = GroundBuildings.Buildable[0];
        return kind;
    }

    private void Choose(int slot, int step)
    {
        GroundBuildingKind[] list = GroundBuildings.Buildable;
        int at = System.Array.IndexOf(list, Choice(slot));
        choices[slot] = list[(at + step + list.Length) % list.Length];
        Refresh();
    }

    private void SlotAction(int slot)
    {
        Sector region = Selected;
        if (region == null || region.owner != Player || slot < 0 || slot >= region.slots.Count) return;
        if (region.slots[slot].Empty)
        {
            if (!GroundBuildings.Build(planet, region, slot, Choice(slot), region.owner, out string reason)) Toast.Show(reason);
        }
        else GroundBuildings.Demolish(planet, region, slot, region.owner);
        Refresh();
    }

    private string MissionLine(Sector region, Faction player)
    {
        List<GroundMissions.Option> list = GroundMissions.Options(planet, region, player);
        if (list.Count == 0) return "";
        IEnumerable<string> labels = list.Take(2).Select(o => "▸ " + o.label);
        string line = string.Join("\n", labels);
        if (list.Count > 2) line += $"\n+{list.Count - 2} more";
        return line;
    }

    private bool Picked(out GroundMissions.Option option)
    {
        option = default;
        if (!hasPick) return false;
        foreach (GroundMissions.Option o in options)
        {
            if (o.mission == pickedMission && o.slot == pickedSlot) { option = o; return true; }
        }
        return false;
    }

    private void Pick(int row)
    {
        if (row < 0 || row >= options.Count) return;
        pickedMission = options[row].mission;
        pickedSlot = options[row].slot;
        hasPick = true;
        Refresh();
    }

    private void RefreshMission(Sector region, Faction player, bool mine)
    {
        options = GroundMissions.Options(planet, region, player);
        if (!Picked(out GroundMissions.Option option) && options.Count > 0)
        {
            option = options[0];
            pickedMission = option.mission;
            pickedSlot = option.slot;
            hasPick = true;
        }

        while (optionRows.Count < options.Count)
        {
            int row = optionRows.Count;
            GroundMissionOptionView view = Instantiate(missionOptionPrefab, missionList);
            view.button.onClick.AddListener(() => Pick(row));
            optionRows.Add(view);
        }
        for (int i = 0; i < optionRows.Count; i++)
        {
            bool shown = i < options.Count;
            if (optionRows[i].gameObject.activeSelf != shown) optionRows[i].gameObject.SetActive(shown);
            if (!shown) continue;
            GroundMissions.Option o = options[i];
            float odds = GroundMissions.Odds(planet, region, player, o.mission);
            optionRows[i].Set(o.label, $"{odds:0.0} : 1", odds >= 1f ? UIKit.TextColor : Warning, o.mission == pickedMission && o.slot == pickedSlot);
        }

        bool any = options.Count > 0;
        bool canFight = false;
        if (any)
        {
            missionBrief.text = GroundMissions.Brief(option.mission, region, option.slot);
            canFight = GroundBattleLauncher.CanLaunch(planet, region, player, option.mission, out string fightReason);
            missionStatus.text = canFight ? "" : fightReason ?? "";
            missionStatus.color = Warning;
        }
        else
        {
            GroundMissions.Available(planet, region, player, GroundMission.Assault, out string reason);
            missionBrief.text = mine ? "No missions here." : "No missions available.";
            missionStatus.text = mine ? "" : reason ?? "";
            missionStatus.color = Warning;
        }
        launchButton.Set("LAUNCH BATTLE", canFight);
        autoResolveButton.Set("AUTO-RESOLVE", any);

        bool human = GroundCampaign.IsHuman(player);
        deportButton.Show(human && region.HasAvanti);
        if (human && region.HasAvanti) deportButton.Set(region.deporting ? "DEPORTING" : "DEPORT", !region.deporting && GroundCampaign.CanDeport(planet, region, player, out _));

        bool bombarding = GroundCampaign.IsBombarding(planet, region);
        bool canBombard = GroundCampaign.CanBombard(planet, region, player, out _);
        bombardButton.Show(!mine && (canBombard || bombarding));
        bombardButton.Set(bombarding ? "STOP BOMBARDMENT" : "BOMBARD", canBombard || bombarding);
    }

    private void LaunchBattle()
    {
        Sector region = Selected;
        Faction player = Player;
        if (region == null || !Picked(out GroundMissions.Option option)) return;
        if (!GroundBattleLauncher.CanLaunch(planet, region, player, option.mission, out string reason)) { Toast.Show(reason); return; }
        Planet target = planet;
        Close();
        GroundBattleLauncher.Launch(target, region, player, player, option.mission, option.slot);
    }

    private void AutoResolve()
    {
        Sector region = Selected;
        Faction player = Player;
        if (region == null || !Picked(out GroundMissions.Option option)) return;
        if (!GroundMissions.Available(planet, region, player, option.mission, out string reason)) { Toast.Show(reason); return; }
        GroundMissions.AutoResolve(planet, region, player, option.mission, option.slot);
        paintedState = null;
        Refresh();
    }

    private void Deport()
    {
        Sector region = Selected;
        if (region == null) return;
        if (!GroundCampaign.StartDeport(planet, region, Player, out string reason)) Toast.Show(reason);
        Refresh();
    }

    private void Bombard()
    {
        Sector region = Selected;
        if (region == null) return;
        if (!GroundCampaign.ToggleBombard(planet, region, Player, out string reason) && reason != null) Toast.Show(reason);
        Refresh();
    }
}
