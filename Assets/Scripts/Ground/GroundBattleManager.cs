using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public class GroundBattleManager : MonoBehaviour, IBattleBounds
{
    public static GroundBattleManager Instance { get; private set; }

    [Header("Scene")]
    public NavMeshSurface surface;
    public Light sun;
    public VolumeProfile lookProfile;
    public Transform worldRoot;
    public Transform unitRoot;

    [Header("Materials")]
    public Material terrainMaterial;
    public Material waterMaterial;
    public Material lavaMaterial;
    public Material skyMaterial;
    public Material cloudMaterial;

    [Header("Prefabs")]
    public Squad squadPrefab;
    public StrategicPoint pointPrefab;
    public GameObject[] propPrefabs;
    public ObjectiveStructure[] objectivePrefabs;
    public GameObject bunkerPrefab;
    public GameObject wreckPrefab;
    public GameObject zoneMarkerPrefab;
    public GameObject[] weatherPrefabs;

    [Header("Preview without a campaign")]
    public Faction previewAttacker;
    public Faction previewDefender;
    public bool previewCapital;
    public GroundBuildingKind[] previewBuildings = { GroundBuildingKind.Barracks, GroundBuildingKind.DefenseBattery };
    public GroundMission previewMission = GroundMission.Assault;
    public PlanetArchetype previewArchetype = PlanetArchetype.Terran;
    public bool previewPlayerAttacks = true;

    [Header("Auto battles")]
    public float autoTimeScale = 4f;

    public GroundBattleContext Context { get; private set; }
    public RegionMap Region { get; private set; }
    public GroundPalette Palette { get; private set; }
    public int PlayerSide { get; private set; } = -1;
    public bool Over { get; private set; }
    public bool AttackerWon { get; private set; }
    public float Elapsed { get; private set; }
    public float PadHold { get; private set; }
    public float CampHold { get; private set; }
    public bool Extracting { get; private set; }
    public bool Briefing { get; private set; }
    public GroundWeather Weather { get; private set; }
    public GroundHazards Hazards { get; private set; }
    public Rect Map { get; private set; }
    public List<Vector2> LandingZones { get; } = new List<Vector2>();
    public float WeatherAccuracy => GroundEnvironment.Accuracy(Weather);
    public float TimeLimit => Context != null && Context.lastStand ? GroundMissions.LastStandTime : GroundBattleRules.TimeLimit;
    public Squad Escort { get; private set; }
    public bool Replaying { get; private set; }

    private GroundMission missionType;
    private bool capitalRegion;
    private GroundBuildingKind[] regionBuildings = new GroundBuildingKind[0];
    private int ruinedAtStart;

    private readonly float[] requisition = new float[2];
    private readonly float[,] strikeReadyAt = new float[2, 4];
    private readonly int[] podsInFlight = new int[2];
    private readonly GroundAI[] ai = new GroundAI[2];
    private Transform cloudLayer;
    private Material cloudInstance;
    private float returnAt = -1f;
    private int raidTarget;
    private bool escortSpawned;
    private bool escortLost;
    private float baseFogStart;
    private float baseFogEnd;
    private GroundReplayRecorder recorder;

    public static float GroundHeight(Vector3 at) =>
        Instance != null && Instance.Region != null ? Instance.Region.Height(at.x, at.z) : 0f;

    private void Awake()
    {
        Instance = this;
        BattleBounds.Current = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (ReferenceEquals(BattleBounds.Current, this)) BattleBounds.Current = null;
    }

    private void Start()
    {
        GameSpeed.Reset();
        GroundVision.Reset();
        GroundVision.Enabled = true;
        Context = GroundBattleContext.Instance;
        if (Context != null && Context.replay != null)
        {
            gameObject.AddComponent<GroundReplayPlayer>().Begin(this, Context.replay);
            return;
        }
        if (Context == null || !Context.hasPendingBattle || Context.finished) Context = PreviewContext();

        if (Context.map == null) Context.map = PreviewMap();
        Region = Context.Region;
        Palette = Context.map.palette;
        float inset = 12f;
        Map = new Rect(-Region.Half + inset, -Region.Half + inset, Region.size - inset * 2f, Region.size - inset * 2f);

        PlayerSide = Context.PlayerIsAttacker ? GroundBattleRules.Attacker : Context.PlayerIsDefender ? GroundBattleRules.Defender : -1;
        for (int side = 0; side < 2; side++)
        {
            requisition[side] = GroundBattleRules.StartRequisition;
            for (int k = 0; k < 3; k++) strikeReadyAt[side, k] = GroundBattleRules.StrikeCooldown((GroundStrike)k) * 0.5f;
            if (side != PlayerSide) ai[side] = new GroundAI(side);
        }

        missionType = Context.mission;
        capitalRegion = Context.capitalRegion;
        regionBuildings = Context.buildings ?? new GroundBuildingKind[0];
        ruinedAtStart = Context.startRuinedMask;
        Weather = GroundEnvironment.PickWeather(Context.map.archetype, Region.seed + Context.planetName.GetHashCode());
        Hazards = new GroundHazards(GroundEnvironment.PickHazard(Context.map.archetype, Weather));
        GroundVision.SightMultiplier = GroundEnvironment.Sight(Weather);

        BuildWorld();
        FindLandingZones();
        recorder = new GroundReplayRecorder(this);

        if (PlayerSide >= 0 && !Context.autoBattle && !Context.briefed)
        {
            Briefing = true;
            FocusCamera();
            return;
        }
        BeginBattle(Context.landingZone);
    }

    public void BeginBattle(int zone)
    {
        if (!Briefing && Squad.All.Count > 0) return;
        Briefing = false;
        Context.briefed = true;
        Context.landingZone = Mathf.Clamp(zone, 0, Mathf.Max(0, LandingZones.Count - 1));

        Hazards.SpawnBeasts(this);
        DeployOpening();
        if (PlayerSide < 0 || Context.autoBattle) GameSpeed.SetSpeed(autoTimeScale);
        FocusCamera();
    }

    private void DeployOpening()
    {
        foreach (GroundUnitToken token in Units(GroundBattleRules.Attacker).Where(t => !t.reserve)) Deploy(GroundBattleRules.Attacker, token, false);
        if (Context.mission == GroundMission.Purge)
        {
            List<Vector3> hides = HidingSpots();
            int i = 0;
            foreach (GroundUnitToken token in Units(GroundBattleRules.Defender))
            {
                token.reserve = false;
                Vector3 at = hides.Count > 0 ? hides[i++ % hides.Count] : RandomPoint();
                Squad cell = SpawnSquad(GroundBattleRules.Defender, token, at, FactionOf(GroundBattleRules.Defender));
                if (cell == null) continue;
                cell.ambush = true;
                GroundGarrison ruin = GroundGarrison.Nearest(at, 10f);
                if (ruin != null && ruin.Accepts(cell)) cell.Enter(ruin);
            }
            return;
        }
        foreach (GroundUnitToken token in Units(GroundBattleRules.Defender).Where(t => !t.reserve)) Deploy(GroundBattleRules.Defender, token, false);
    }

    private List<Vector3> HidingSpots()
    {
        List<Vector3> spots = new List<Vector3>();
        Vector2 landing = ZoneOf(GroundBattleRules.Attacker);
        foreach (GroundGarrison ruin in GroundGarrison.All)
            if (Vector2.Distance(new Vector2(ruin.Position.x, ruin.Position.z), landing) > 45f) spots.Add(ruin.Position);
        foreach (Vector2 point in Region.strategicPoints)
            if (Vector2.Distance(point, landing) > 45f) spots.Add(Region.World(point));
        return spots.OrderBy(_ => Random.value).ToList();
    }

    private GroundMap PreviewMap()
    {
        GroundMap map = ScriptableObject.CreateInstance<GroundMap>();
        GroundMapGenerator.Fill(map, "Preview", PlanetArchetypes.Create(previewArchetype, Random.Range(1, 100000)));
        return map;
    }

    private GroundBattleContext PreviewContext()
    {
        GroundBattleContext context = GroundBattleContext.Ensure();
        context.Clear();
        context.hasPendingBattle = true;
        context.planetName = "Preview";
        context.capitalRegion = previewCapital;
        context.regionName = previewCapital ? "Capital Preview" : "Region Preview";
        context.buildings = previewBuildings;
        context.mission = previewMission;
        context.attacker = previewAttacker;
        context.defender = previewDefender;
        context.player = previewPlayerAttacks ? previewAttacker : null;
        context.map = PreviewMap();
        context.attackerOrbitalSupport = true;
        context.captives = previewMission == GroundMission.Rescue ? 0.5f : 0f;
        if (previewMission == GroundMission.RescueCommander)
        {
            GroundHeroDefinition hero = GroundHeroes.All.FirstOrDefault(h => previewAttacker != null && h.avanti == previewAttacker.IsAvanti);
            context.captiveHero = hero?.id;
        }
        AddPreviewUnits(context.attackerUnits, previewAttacker);
        if (previewMission == GroundMission.Purge)
        {
            RegimentType partisans = GroundRoster.Partisans ?? GroundRoster.Militia(null);
            for (int i = 0; i < 5 && partisans != null; i++) context.defenderUnits.Add(new GroundUnitToken { type = partisans, armyName = $"Resistance Cell {i + 1}", strength = 0.8f, result = 0.8f });
            context.defender = null;
        }
        else AddPreviewUnits(context.defenderUnits, previewDefender);
        GroundBattleContext.MarkReserves(context.attackerUnits, GroundBattleRules.InitialWave);
        GroundBattleContext.MarkReserves(context.defenderUnits, GroundBattleRules.InitialWave + 1);
        return context;
    }

    private static void AddPreviewUnits(List<GroundUnitToken> units, Faction faction)
    {
        List<RegimentType> trainable = GroundRoster.Trainable(faction).Where(t => !t.commander).ToList();
        if (trainable.Count == 0) trainable = GroundRoster.All.Where(r => !r.militia && !r.commander).ToList();
        for (int i = 0; i < 5 && trainable.Count > 0; i++) units.Add(GroundUnitToken.From(ArmyEntry.New(trainable[i % trainable.Count], 1f)));
    }

    public void AutoPilot(int side)
    {
        if (side >= 0 && side < 2 && ai[side] == null) ai[side] = new GroundAI(side);
    }

    public List<GroundUnitToken> Units(int side) => side == GroundBattleRules.Attacker ? Context.attackerUnits : Context.defenderUnits;
    private bool DefenderAvanti => FactionOf(GroundBattleRules.Defender)?.IsAvanti ?? false;

    public Faction FactionOf(int side) => side == GroundBattleRules.Attacker ? Context.attacker : side == GroundBattleRules.Defender ? Context.defender : null;

    public Color ColorOf(int side)
    {
        Faction faction = FactionOf(side);
        if (faction != null) return faction.color;
        if (side == GroundBattleRules.Neutral) return new Color(0.55f, 0.45f, 0.3f);
        return side == GroundBattleRules.Attacker ? new Color(0.3f, 0.6f, 1f) : new Color(0.85f, 0.2f, 0.15f);
    }

    public float ModifierOf(int side) => side == GroundBattleRules.Attacker ? Context.attackerModifier : side == GroundBattleRules.Defender ? Context.defenderModifier : 1f;
    public bool HasOrbitalSupport(int side) => side == GroundBattleRules.Attacker ? Context.attackerOrbitalSupport : side == GroundBattleRules.Defender && Context.defenderOrbitalSupport;

    public Vector2 ZoneOf(int side)
    {
        if (side == GroundBattleRules.Attacker && LandingZones.Count > 0) return LandingZones[Mathf.Clamp(Context.landingZone, 0, LandingZones.Count - 1)];
        return side == GroundBattleRules.Attacker ? Region.attackerZone : Region.defenderZone;
    }

    private void FindLandingZones()
    {
        LandingZones.Clear();
        List<Vector2> candidates = new List<Vector2>();
        float edge = Region.Half - 30f;
        if (Context.mission == GroundMission.Sabotage)
        {
            float z = Mathf.Clamp(Region.defenderZone.y - 35f, -edge, edge);
            candidates.Add(new Vector2(-edge, z));
            candidates.Add(new Vector2(edge, z));
            candidates.Add(new Vector2(Region.defenderZone.x > 0f ? -edge * 0.5f : edge * 0.5f, edge));
        }
        else
        {
            candidates.Add(Region.attackerZone);
            candidates.Add(new Vector2(-edge, Region.attackerZone.y * 0.4f));
            candidates.Add(new Vector2(edge, Region.attackerZone.y * 0.4f));
        }
        foreach (Vector2 candidate in candidates)
        {
            Vector3 at = Region.World(candidate);
            if (Region.Submerged(candidate.x, candidate.y)) continue;
            if (!NavMesh.SamplePosition(at, out NavMeshHit hit, 14f, NavMesh.AllAreas & ~(1 << GroundBattleRules.LiquidArea))) continue;
            if (Vector2.Distance(candidate, Region.defenderZone) < 40f) continue;
            LandingZones.Add(new Vector2(hit.position.x, hit.position.z));
        }
        if (LandingZones.Count == 0) LandingZones.Add(Region.attackerZone);
    }

    public Terrain GroundTerrain { get; private set; }

    private void BuildWorld()
    {
        int groundLayer = LayerMask.NameToLayer("Ground");
        Region.Field(GroundTerrainBuilder.HeightResolution);
        List<Vector2> clear = new List<Vector2>(Region.strategicPoints) { Region.attackerZone, Region.defenderZone };
        clear.AddRange(Region.objectives.Select(o => o.position));
        GroundTerrain = GroundTerrainBuilder.Build(Region, Palette, Context != null && Context.map != null ? Context.map.archetype : previewArchetype, worldRoot, groundLayer, clear, out Color[] tints);
        TerrainTexture = GroundTerrainPainter.Paint(Region, Palette, tints, 256);

        if (Region.liquid)
        {
            Material liquid = new Material(Palette.hasLava ? lavaMaterial : waterMaterial);
            Color tint = Palette.hasLava ? Palette.lava : new Color(Palette.water.r, Palette.water.g, Palette.water.b, 0.82f);
            liquid.SetColor("_BaseColor", tint);
            if (Palette.hasLava) liquid.SetColor("_EmissionColor", Palette.lava * 2.2f);
            GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Quad);
            plane.name = "Liquid";
            Destroy(plane.GetComponent<Collider>());
            plane.transform.SetParent(worldRoot, false);
            plane.transform.position = new Vector3(0f, Region.liquidLevel, 0f);
            plane.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            plane.transform.localScale = new Vector3(Region.Extent, Region.Extent, 1f);
            plane.GetComponent<Renderer>().sharedMaterial = liquid;
            MarkLiquid(groundLayer);
        }

        ApplyAtmosphere();

        foreach (GroundProp prop in Region.Props) SpawnProp(prop, groundLayer);
        SpawnObjectives();
        foreach (Vector2 point in Region.strategicPoints)
        {
            StrategicPoint spawned = Instantiate(pointPrefab, Region.World(point), Quaternion.identity, worldRoot);
            spawned.progress = point.y > Region.Half * 0.05f && missionType != GroundMission.Purge ? -1f : 0f;
        }
        SpawnBunkers(groundLayer);

        if (surface != null)
        {
            surface.collectObjects = CollectObjects.Volume;
            surface.center = new Vector3(0f, Region.heightScale, 0f);
            surface.size = new Vector3(Region.size + 20f, Region.Ceiling * 2f, Region.size + 20f);
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = 1 << groundLayer;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.3f;
            surface.overrideTileSize = true;
            surface.tileSize = 256;
            surface.BuildNavMesh();
        }
    }

    public Texture2D TerrainTexture { get; private set; }

    public void BuildReplayWorld(GroundReplayData data)
    {
        Replaying = true;
        GroundMap map = data.map != null ? data.map : PreviewMap();
        Region = map.Region(data.region) ?? map.regions.FirstOrDefault();
        Palette = map.palette;
        float inset = 12f;
        Map = new Rect(-Region.Half + inset, -Region.Half + inset, Region.size - inset * 2f, Region.size - inset * 2f);
        missionType = data.mission;
        capitalRegion = data.capital;
        regionBuildings = data.buildings ?? new GroundBuildingKind[0];
        ruinedAtStart = data.ruinedAtStart;
        Weather = data.weather;
        Hazards = new GroundHazards(GroundHazard.None);
        GroundVision.Enabled = false;
        BuildWorld();
        foreach (StrategicPoint point in StrategicPoint.All) point.Show(ColorOf(GroundBattleRules.Attacker), ColorOf(GroundBattleRules.Defender));
        RTSCameraController rig = RTSCameraController.instance != null ? RTSCameraController.instance : FindFirstObjectByType<RTSCameraController>();
        if (rig != null)
        {
            rig.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            rig.JumpTo(new Vector3(0f, 0f, -60f));
        }
    }

    private void MarkLiquid(int groundLayer)
    {
        float cell = 4f;
        int count = Mathf.CeilToInt((Region.size + 40f) / cell);
        float start = -(Region.size + 40f) * 0.5f;
        for (int z = 0; z < count; z++)
        {
            int run = -1;
            float cz = start + (z + 0.5f) * cell;
            for (int x = 0; x <= count; x++)
            {
                bool wet = x < count && Region.Height(start + (x + 0.5f) * cell, cz) < Region.liquidLevel + 0.2f;
                if (wet && run < 0) run = x;
                if ((!wet || x == count) && run >= 0)
                {
                    int end = x - 1;
                    GameObject block = new GameObject("Liquid") { layer = groundLayer };
                    block.transform.SetParent(worldRoot, false);
                    block.transform.position = new Vector3(start + (run + end + 1) * 0.5f * cell, Region.liquidLevel, cz);
                    NavMeshModifierVolume volume = block.AddComponent<NavMeshModifierVolume>();
                    volume.size = new Vector3((end - run + 1) * cell + 1f, 60f, cell * 1.05f);
                    volume.center = Vector3.zero;
                    volume.area = GroundBattleRules.LiquidArea;
                    run = -1;
                }
            }
        }
    }

    private void ApplyLook()
    {
        Camera view = Camera.main;
        if (view != null)
        {
            UniversalAdditionalCameraData data = view.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        }
        if (lookProfile == null) return;
        VolumeProfile profile = Instantiate(lookProfile);
        GameObject holder = new GameObject("GroundLook");
        holder.transform.SetParent(worldRoot, false);
        Volume volume = holder.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f;
        volume.sharedProfile = profile;
        if (profile.TryGet(out WhiteBalance balance))
        {
            balance.active = true;
            balance.temperature.Override(Weather switch
            {
                GroundWeather.DustStorm => 18f,
                GroundWeather.AshFall => 8f,
                GroundWeather.Snow => -12f,
                GroundWeather.Night => -22f,
                GroundWeather.Storm => -8f,
                GroundWeather.Rain => -6f,
                _ => Context.map != null && (Context.map.archetype == PlanetArchetype.Desert || Context.map.archetype == PlanetArchetype.Arid) ? 10f : 4f
            });
        }
        if (profile.TryGet(out ColorAdjustments grade))
        {
            grade.active = true;
            grade.saturation.Override(Weather == GroundWeather.AshFall ? -25f : Weather == GroundWeather.Night ? -20f : Weather == GroundWeather.Storm || Weather == GroundWeather.Rain ? -8f : 6f);
            grade.postExposure.Override(Weather == GroundWeather.Night ? 0.7f : Weather == GroundWeather.Rain || Weather == GroundWeather.Storm || Weather == GroundWeather.AshFall ? 0.6f : 0.4f);
            grade.contrast.Override(10f);
        }
    }

    private void ApplyAtmosphere()
    {
        Color fog = GroundEnvironment.FogTint(Weather, Palette.fog);
        if (skyMaterial != null)
        {
            Material sky = new Material(skyMaterial);
            sky.SetColor("_SkyTint", Weather == GroundWeather.Night ? Palette.sky * 0.15f : Color.Lerp(Palette.sky, fog, 1f - GroundEnvironment.FogScale(Weather)));
            sky.SetColor("_GroundColor", Palette.soilMid * 0.6f);
            sky.SetFloat("_AtmosphereThickness", Mathf.Lerp(0.6f, 1.6f, Palette.fogDensity / 0.012f));
            sky.SetFloat("_Exposure", 1.2f * GroundEnvironment.SunScale(Weather));
            RenderSettings.skybox = sky;
        }

        float haze = Mathf.InverseLerp(0.001f, 0.012f, Palette.fogDensity);
        float scale = GroundEnvironment.FogScale(Weather);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = fog;
        baseFogStart = Mathf.Lerp(380f, 150f, haze) * scale;
        baseFogEnd = Mathf.Lerp(1300f, 650f, haze) * scale;
        RenderSettings.fogStartDistance = baseFogStart;
        RenderSettings.fogEndDistance = baseFogEnd;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        float sunScale = GroundEnvironment.SunScale(Weather);
        float ambient = Mathf.Max(0.5f, sunScale);
        Color skyLight = Color.Lerp(Palette.sky, new Color(0.62f, 0.72f, 0.85f), 0.45f);
        RenderSettings.ambientSkyColor = skyLight * 1.05f * ambient;
        RenderSettings.ambientEquatorColor = Color.Lerp(Palette.horizon, skyLight, 0.4f) * 0.85f * ambient;
        RenderSettings.ambientGroundColor = Color.Lerp(Palette.soilMid, new Color(0.35f, 0.32f, 0.28f), 0.4f) * 0.5f * ambient;

        if (sun != null)
        {
            sun.color = Weather == GroundWeather.Night ? new Color(0.55f, 0.65f, 0.95f) : Color.Lerp(new Color(1f, 0.93f, 0.82f), Palette.horizon, 0.15f);
            sun.intensity = (1.75f - Palette.cloudCover * 0.4f) * Mathf.Lerp(sunScale, 1f, 0.25f);
            sun.shadowStrength = 0.85f;
            float elevation = Weather == GroundWeather.Night ? 50f : 34f + (Mathf.Abs(Context.planetName != null ? Context.planetName.GetHashCode() : 0) % 14);
            sun.transform.rotation = Quaternion.Euler(elevation, sun.transform.eulerAngles.y, 0f);
        }
        ApplyLook();

        int weatherIndex = (int)Weather;
        if (weatherPrefabs != null && weatherIndex < weatherPrefabs.Length && weatherPrefabs[weatherIndex] != null)
        {
            GameObject fx = Instantiate(weatherPrefabs[weatherIndex], worldRoot);
            fx.name = "Weather";
            weatherFx = fx.transform;
            foreach (ParticleSystemRenderer renderer in fx.GetComponentsInChildren<ParticleSystemRenderer>(true)) renderer.maxParticleSize = Mathf.Min(renderer.maxParticleSize, 0.05f);
            foreach (ParticleSystem system in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = system.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
            }
        }

        if (cloudMaterial != null && Palette.cloudCover > 0.05f)
        {
            cloudInstance = new Material(cloudMaterial);
            Texture2D clouds = GroundTerrainPainter.Clouds(Palette, 256, Region.seed);
            cloudInstance.SetTexture("_BaseMap", clouds);
            cloudInstance.mainTexture = clouds;
            cloudInstance.SetColor("_BaseColor", new Color(Palette.clouds.r, Palette.clouds.g, Palette.clouds.b, Mathf.Clamp01(Palette.clouds.a)) * Mathf.Max(0.3f, GroundEnvironment.SunScale(Weather)));
            GameObject layer = GameObject.CreatePrimitive(PrimitiveType.Quad);
            layer.name = "Clouds";
            Destroy(layer.GetComponent<Collider>());
            layer.transform.SetParent(worldRoot, false);
            layer.transform.position = new Vector3(0f, Region.Ceiling + 60f, 0f);
            layer.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            layer.transform.localScale = new Vector3(Region.Extent * 2.5f, Region.Extent * 2.5f, 1f);
            Renderer cloudRenderer = layer.GetComponent<Renderer>();
            cloudRenderer.sharedMaterial = cloudInstance;
            cloudRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cloudLayer = layer.transform;
        }
        DynamicGI.UpdateEnvironment();
    }

    private void SpawnProp(GroundProp prop, int groundLayer)
    {
        int index = (int)prop.kind;
        if (propPrefabs == null || index >= propPrefabs.Length || propPrefabs[index] == null) return;
        Vector3 at = Region.World(prop.position);
        GameObject spawned = Instantiate(propPrefabs[index], at, Quaternion.Euler(0f, prop.rotation, 0f), worldRoot);
        spawned.transform.localScale = Vector3.one * prop.size;
        foreach (Transform child in spawned.GetComponentsInChildren<Transform>()) child.gameObject.layer = groundLayer;
        Tint(spawned);

        CoverProp cover = spawned.GetComponent<CoverProp>();
        if (cover == null) cover = spawned.AddComponent<CoverProp>();
        cover.heavy = prop.Heavy;
        cover.radius = prop.size * 0.6f;
        cover.Prime();

        GroundGarrison garrison = spawned.GetComponent<GroundGarrison>();
        if (garrison != null)
        {
            garrison.enabled = prop.Heavy;
            garrison.enterRadius = Mathf.Max(3f, prop.size * 0.7f);
        }
    }

    private void Tint(GameObject spawned)
    {
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        Color foliage = Color.Lerp(Palette.soilLow, Palette.soilMid, 0.3f) * 0.75f;
        Color crystal = Color.Lerp(Palette.sky, Color.white, 0.25f);
        foreach (Renderer renderer in spawned.GetComponentsInChildren<Renderer>())
        {
            if (renderer.name.StartsWith("Paint") || renderer.name.StartsWith("Glow") && renderer.sharedMaterial != null && renderer.sharedMaterial.name.StartsWith("GroundHover")) continue;
            if (renderer.sharedMaterial != null && renderer.sharedMaterial.name.Contains("Hull")) continue;
            Color color = renderer.name.StartsWith("Foliage") ? foliage
                : renderer.name.StartsWith("Glow") ? crystal
                : renderer.name.StartsWith("Metal") ? new Color(0.35f, 0.36f, 0.38f)
                : PropShade(Palette.propTint);
            color.a = 1f;
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
        }
    }

    private static Color PropShade(Color color)
    {
        Color.RGBToHSV(color, out float h, out float s, out float v);
        return Color.HSVToRGB(h, Mathf.Min(s, 0.3f), Mathf.Clamp(v, 0.42f, 0.7f));
    }

    private void SpawnObjectives()
    {
        List<GroundObjective> sites = Region.objectives;
        List<GroundObjective> slots = sites.Where(o => o.kind != ObjectiveKind.Headquarters).ToList();
        if (capitalRegion && sites.Any(o => o.kind == ObjectiveKind.Headquarters))
            Place(ObjectiveKind.Headquarters, sites.First(o => o.kind == ObjectiveKind.Headquarters), GroundBuildings.HeadquartersIndex);
        for (int i = 0; i < regionBuildings.Length && i < slots.Count; i++)
        {
            if (regionBuildings[i] == GroundBuildingKind.None) continue;
            Place(GroundBuildings.Objective(regionBuildings[i]), slots[i], i);
        }

        void Place(ObjectiveKind kind, GroundObjective site, int index)
        {
            ObjectiveStructure spawned = SpawnObjective(kind, Region.World(site.position), site.rotation);
            if (spawned == null || !spawned.Destructible) return;
            spawned.index = index;
            if ((ruinedAtStart & (1 << index)) != 0) spawned.SetRuined();
            else spawned.MakeGarrison();
        }

        List<ObjectiveStructure> standing = ObjectiveStructure.All.Where(o => o.Alive).ToList();
        if (Replaying) return;
        if (Context.mission == GroundMission.Raid)
        {
            raidTarget = Mathf.Max(1, Mathf.CeilToInt(standing.Count * GroundMissions.RaidShare));
            foreach (ObjectiveStructure o in standing) o.Mark(true);
        }
        if (Context.mission == GroundMission.Sabotage && standing.Count > 0)
        {
            ObjectiveStructure chosen = standing.FirstOrDefault(o => o.index == Context.sabotageSlot) ?? standing[Random.Range(0, standing.Count)];
            chosen.Mark(true);
        }
        if (Context.mission == GroundMission.Rescue || Context.mission == GroundMission.RescueCommander)
        {
            Vector2 site = Region.defenderZone + new Vector2(Random.Range(-14f, 14f), Random.Range(-6f, 6f));
            ObjectiveStructure camp = SpawnObjective(ObjectiveKind.Camp, Region.World(site), Random.Range(0f, 360f));
            if (camp != null) camp.Mark(true);
        }
    }

    private ObjectiveStructure SpawnObjective(ObjectiveKind kind, Vector3 at, float rotation)
    {
        int index = (int)kind;
        ObjectiveStructure prefab = DefenderAvanti ? GroundFactionArt.Load()?.Objective(index) : null;
        if (prefab == null && objectivePrefabs != null && index < objectivePrefabs.Length) prefab = objectivePrefabs[index];
        if (prefab == null) return null;
        ObjectiveStructure spawned = Instantiate(prefab, at, Quaternion.Euler(0f, rotation, 0f), worldRoot);
        spawned.side = GroundBattleRules.Defender;
        spawned.Setup(GroundFactionArt.Paint(FactionOf(GroundBattleRules.Defender), ColorOf(GroundBattleRules.Defender), false));
        return spawned;
    }

    private void SpawnBunkers(int groundLayer)
    {
        GameObject prefab = DefenderAvanti && GroundFactionArt.Load()?.avantiBunker != null ? GroundFactionArt.Load().avantiBunker : bunkerPrefab;
        if (prefab == null || missionType == GroundMission.Purge) return;
        int count = capitalRegion ? 4 : 2;
        List<Vector3> posts = ObjectiveStructure.All.Select(o => o.Position).ToList();
        posts.AddRange(Region.strategicPoints.Where(p => p.y > 0f).Select(p => Region.World(p)));
        for (int i = 0; i < count && posts.Count > 0; i++)
        {
            Vector3 post = posts[i % posts.Count];
            Vector3 toward = new Vector3(Region.attackerZone.x, 0f, Region.attackerZone.y) - post;
            toward.y = 0f;
            Vector3 at = post + toward.normalized * 14f + Quaternion.Euler(0f, 90f, 0f) * toward.normalized * Random.Range(-8f, 8f);
            at.y = Region.Height(at.x, at.z);
            if (Region.Submerged(at.x, at.z)) continue;
            GameObject bunker = Instantiate(prefab, at, Quaternion.LookRotation(toward.sqrMagnitude > 0.01f ? toward : Vector3.back), worldRoot);
            foreach (Transform child in bunker.GetComponentsInChildren<Transform>()) child.gameObject.layer = groundLayer;
            Tint(bunker);
            bunker.GetComponent<CoverProp>()?.Prime();
            GroundGarrison hold = bunker.GetComponent<GroundGarrison>();
            if (hold != null) hold.capacity = Mathf.Max(hold.capacity, GroundBattleRules.BunkerCapacity);
        }
    }

    public void SpawnWreck(Vector3 at, Quaternion rotation, float footprint, bool showMesh = true)
    {
        if (wreckPrefab == null) return;
        at.y = Region.Height(at.x, at.z);
        GameObject wreck = Instantiate(wreckPrefab, at, rotation, worldRoot);
        wreck.transform.localScale = Vector3.one * Mathf.Clamp(footprint / 3.6f, 0.3f, 2.5f);
        if (!showMesh) foreach (Renderer renderer in wreck.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        float size = footprint * 0.5f;
        GroundFx.Instance?.Burn(wreck.transform, size, Random.Range(25f, 45f));
        CoverProp cover = wreck.GetComponent<CoverProp>();
        if (cover != null)
        {
            cover.heavy = true;
            cover.wreck = true;
            cover.radius = Mathf.Max(1f, size);
            cover.Prime();
        }
    }

    private void FocusCamera()
    {
        RTSCameraController rig = RTSCameraController.instance != null ? RTSCameraController.instance : FindFirstObjectByType<RTSCameraController>();
        if (rig == null) return;
        int side = PlayerSide >= 0 ? PlayerSide : GroundBattleRules.Attacker;
        Vector2 zone = ZoneOf(side);
        Vector3 toward = new Vector3(-zone.x, 0f, -zone.y);
        Vector3 forward = toward.sqrMagnitude > 1f ? toward.normalized : (side == GroundBattleRules.Attacker ? Vector3.forward : Vector3.back);
        if (Briefing) forward = Vector3.forward;
        rig.transform.rotation = Quaternion.LookRotation(forward);
        rig.JumpTo(Briefing ? Vector3.zero - forward * 60f : new Vector3(zone.x, 0f, zone.y) - forward * 28f);
    }

    public Squad Deploy(int side, GroundUnitToken token, bool dropPod)
    {
        Vector2 zone = ZoneOf(side);
        int index = Squad.All.Count(s => s.Side == side);
        float angle = index * 2.39996f;
        Vector3 at = new Vector3(zone.x + Mathf.Cos(angle) * (4f + index * 1.6f), 0f, zone.y + Mathf.Sin(angle) * (4f + index * 1.6f));
        Squad squad = SpawnSquad(side, token, at, FactionOf(side));
        if (squad != null && dropPod) GroundFx.Instance?.DropPod(squad.Position, 0.01f);
        return squad;
    }

    public Squad SpawnSquad(int side, GroundUnitToken token, Vector3 at, Faction faction)
    {
        if (token == null || token.type == null) return null;
        token.deployed = true;
        at.y = Region.Height(at.x, at.z);
        int mask = token.type.hover ? NavMesh.AllAreas : NavMesh.AllAreas & ~(1 << GroundBattleRules.LiquidArea);
        if (NavMesh.SamplePosition(at, out NavMeshHit hit, 24f, mask)) at = hit.position;
        Vector3 facing = side == GroundBattleRules.Attacker ? Vector3.forward : Vector3.back;
        Squad squad = Instantiate(squadPrefab, at, Quaternion.LookRotation(facing), unitRoot);
        squad.name = token.armyName;
        squad.Setup(token, side, faction, ModifierOf(side));
        return squad;
    }

    public float Requisition(int side) => requisition[side];
    public GroundUnitToken NextReserve(int side) => Units(side).FirstOrDefault(t => t.reserve && !t.deployed);
    public int ReservesLeft(int side) => Units(side).Count(t => t.reserve && !t.deployed);
    public IEnumerable<GroundUnitToken> Reserves(int side) => Units(side).Where(t => t.reserve && !t.deployed);

    public float ReinforceCost(int side, GroundUnitToken token)
    {
        float cost = GroundBattleRules.ReinforceCost(token);
        if (Context.munitions[side]) cost *= 1f - GroundBattleRules.MunitionsDiscount;
        if (!Context.supplied[side]) cost *= 1f + GroundBattleRules.UnsuppliedSurcharge;
        return cost;
    }

    public bool CanReinforce(int side)
    {
        GroundUnitToken next = NextReserve(side);
        return !Over && !Briefing && next != null && requisition[side] >= ReinforceCost(side, next);
    }

    public void Reinforce(int side)
    {
        if (!CanReinforce(side)) return;
        GroundUnitToken next = NextReserve(side);
        requisition[side] -= ReinforceCost(side, next);
        CallDropPod(side, next);
    }

    public const float DropZoneRadius = 35f;
    public const float DropPointRadius = 18f;

    public bool CanDropAt(int side, Vector3 point)
    {
        if (Over || Briefing || side < 0 || side > 1) return false;
        Vector2 flat = new Vector2(point.x, point.z);
        if (Vector2.Distance(flat, ZoneOf(side)) <= DropZoneRadius) return true;
        foreach (StrategicPoint held in StrategicPoint.All)
            if (held != null && held.Owner == side && GroundBattleRules.FlatDistance(held.transform.position, point) <= DropPointRadius) return true;
        return false;
    }

    public bool ReinforceAt(int side, GroundUnitToken token, Vector3 at)
    {
        if (Over || Briefing || token == null || !token.reserve || token.deployed || !Units(side).Contains(token)) return false;
        if (!CanDropAt(side, at)) return false;
        float cost = ReinforceCost(side, token);
        if (requisition[side] < cost) return false;
        requisition[side] -= cost;
        CallDropPod(side, token, at);
        return true;
    }

    private float PodDelay(int side) => GroundBattleRules.DropPodDelay * (Context.spaceport[side] ? GroundBattleRules.SpaceportPodFactor : 1f);

    private void CallDropPod(int side, GroundUnitToken token, Vector3? target = null)
    {
        token.deployed = true;
        podsInFlight[side]++;
        Vector3 at = target.HasValue ? target.Value + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f)) : Region.World(ZoneOf(side) + Random.insideUnitCircle * 6f);
        at.y = Region.Height(at.x, at.z);
        if (side == GroundBattleRules.Attacker) GroundFx.Instance?.DropPod(at, PodDelay(side));
        StartCoroutine(Land(side, token, target.HasValue ? at : (Vector3?)null));
    }

    private IEnumerator Land(int side, GroundUnitToken token, Vector3? at)
    {
        yield return new WaitForSeconds(PodDelay(side));
        podsInFlight[side]--;
        if (Over) yield break;
        if (at.HasValue) SpawnSquad(side, token, at.Value, FactionOf(side));
        else Deploy(side, token, false);
    }

    public bool StrikeAvailable(int side, GroundStrike strike)
    {
        if (side < 0 || side > 1) return false;
        bool air = Context.airfield != null && Context.airfield[side];
        if (strike == GroundStrike.Strafe) return air;
        if (strike == GroundStrike.BombingRun) return HasOrbitalSupport(side) || air;
        return HasOrbitalSupport(side);
    }

    public bool StrikeAvailable(int side) => StrikeAvailable(side, GroundStrike.Lance);
    public float StrikeCooldown(int side, GroundStrike strike) => Mathf.Max(0f, strikeReadyAt[side, (int)strike] - Elapsed);
    public float StrikeCooldown(int side) => StrikeCooldown(side, GroundStrike.Lance);
    public bool StrikeReady(int side, GroundStrike strike) => !Over && !Briefing && StrikeAvailable(side, strike) && StrikeCooldown(side, strike) <= 0f;
    public bool StrikeReady(int side) => StrikeReady(side, GroundStrike.Lance);

    public void OrbitalStrike(int side, Vector3 at) => CallStrike(side, GroundStrike.Lance, at, at);

    public void CallStrike(int side, GroundStrike strike, Vector3 from, Vector3 to)
    {
        if (!StrikeReady(side, strike)) return;
        strikeReadyAt[side, (int)strike] = Elapsed + GroundBattleRules.StrikeCooldown(strike);
        from.y = Region.Height(from.x, from.z);
        to.y = Region.Height(to.x, to.z);
        recorder?.Strike(strike, from, to);
        switch (strike)
        {
            case GroundStrike.Lance:
                GroundFx.Instance?.Warning(from, GroundBattleRules.OrbitalStrikeRadius, GroundBattleRules.OrbitalStrikeDelay + GroundBattleRules.OrbitalStrikeDuration);
                StartCoroutine(LaserBarrage(side, from, GroundBattleRules.OrbitalStrikeRadius, GroundBattleRules.OrbitalStrikeDelay, GroundBattleRules.OrbitalStrikeDuration, GroundBattleRules.OrbitalStrikeBolts, GroundBattleRules.OrbitalStrikeDamage * GroundBattleRules.OrbitalBoltShare, GroundBattleRules.OrbitalBoltRadius, 1f));
                break;
            case GroundStrike.BombingRun:
            case GroundStrike.Strafe:
                StartCoroutine(AirRun(side, strike, from, to));
                break;
            case GroundStrike.Bombardment:
                GroundFx.Instance?.Warning(from, GroundBattleRules.BombardmentRadius, GroundBattleRules.BombardmentDuration + 1.5f);
                StartCoroutine(LaserBarrage(side, from, GroundBattleRules.BombardmentRadius, 1.5f, GroundBattleRules.BombardmentDuration, GroundBattleRules.BombardmentShells, GroundBattleRules.BombardmentDamage, GroundBattleRules.BombardmentShellRadius, 1.5f));
                break;
        }
    }

    private IEnumerator LaserBarrage(int side, Vector3 at, float radius, float delay, float duration, int bolts, float damage, float boltRadius, float size)
    {
        const float flight = 0.7f;
        Color color = GroundFx.LaserColor(FactionOf(side), ColorOf(side));
        if (delay > flight) yield return new WaitForSeconds(delay - flight);
        for (int i = 0; i < bolts && !Over; i++)
        {
            Vector2 offset = Random.insideUnitCircle * radius;
            Vector3 hit = at + new Vector3(offset.x, 0f, offset.y);
            hit.y = Region.Height(hit.x, hit.z);
            GroundFx.Instance?.OrbitalLaser(hit, flight, size, color, i % 5 == 2);
            Explode(side, hit, boltRadius, damage, GroundRole.Artillery, flight, null, GroundFx.Look.None);
            yield return new WaitForSeconds(duration / Mathf.Max(1, bolts) * Random.Range(0.6f, 1.4f));
        }
        yield return new WaitForSeconds(flight);
        GroundFx.Instance?.DustCloud(at, radius);
    }

    public static Vector3 BombingEnd(Vector3 from, Vector3 to) => RunEnd(from, to, GroundBattleRules.BombingRunLength);

    public static Vector3 RunEnd(Vector3 from, Vector3 to, float length)
    {
        Vector3 dir = to - from;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1f) dir = Vector3.forward;
        return from + dir.normalized * length;
    }

    private IEnumerator AirRun(int side, GroundStrike strike, Vector3 from, Vector3 to)
    {
        bool strafe = strike == GroundStrike.Strafe;
        int hits = strafe ? GroundBattleRules.StrafeHits : GroundBattleRules.BombingRunBombs;
        float width = strafe ? GroundBattleRules.StrafeWidth : GroundBattleRules.BombingRunWidth;
        float damage = strafe ? GroundBattleRules.StrafeDamage : GroundBattleRules.BombingRunDamage;
        float duration = strafe ? GroundBattleRules.StrafeDuration : GroundBattleRules.BombingRunDuration;
        float chance = Context.antiAir != null ? Context.antiAir[side] : 0f;
        int cut = Random.value < chance ? Random.Range(0, hits / 2 + 1) : hits;
        Vector3 end = RunEnd(from, to, GroundBattleRules.RunLength(strike));
        GroundFx.Instance?.WarningLine(from, end, width * 2f, GroundBattleRules.BombingRunDelay + duration);
        Faction owner = FactionOf(side);
        GroundFx.Instance?.BombingRun(from, end, GroundBattleRules.BombingRunDelay, owner != null && owner.IsAvanti);
        float fall = GroundBattleRules.BombingRunFall;
        yield return new WaitForSeconds(Mathf.Max(0f, GroundBattleRules.BombingRunDelay - fall));
        float step = duration / hits;
        Vector3 forward = (end - from);
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
        for (int i = 0; i < hits && !Over; i++)
        {
            if (i == cut)
            {
                if (side == PlayerSide) Toast.Show($"Enemy anti-air shot down our {GroundBattleRules.StrikeName(strike).ToLowerInvariant()}.");
                else if (GroundBattleRules.Enemy(side) == PlayerSide) Toast.Show($"Our anti-air shot down the enemy {GroundBattleRules.StrikeName(strike).ToLowerInvariant()}.");
                yield break;
            }
            Vector3 at = Vector3.Lerp(from, end, (i + 0.5f) / hits);
            if (strafe) at += new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f));
            at.y = Region.Height(at.x, at.z);
            Explode(side, at, width, damage, strafe ? GroundRole.Infantry : GroundRole.Artillery, fall, null, strafe ? GroundFx.Look.Blast : GroundFx.Look.None);
            yield return new WaitForSeconds(step);
        }
    }

    public void Explode(int side, Vector3 at, float radius, float damage, GroundRole role, float delay, Squad source, GroundFx.Look visual = GroundFx.Look.Blast)
    {
        StartCoroutine(Detonate(side, at, radius, damage, role, delay, source, visual));
    }

    private IEnumerator Detonate(int side, Vector3 at, float radius, float damage, GroundRole role, float delay, Squad source, GroundFx.Look visual)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (Over) yield break;
        if (visual != GroundFx.Look.None)
        {
            if (visual == GroundFx.Look.Shell) GroundFx.Instance?.ShellImpact(at, radius * 1.5f);
            else GroundFx.Instance?.Blast(at + Vector3.up, radius * 1.5f);
            recorder?.Blast(at, radius * 1.5f);
        }
        foreach (Squad squad in Squad.All.ToList())
        {
            if (!squad.Alive) continue;
            if (side != GroundBattleRules.Neutral && squad.Side == side) continue;
            float distance = GroundBattleRules.FlatDistance(squad.Position, at);
            if (distance > radius + squad.Radius * 0.5f) continue;
            squad.Hit(damage * (1f - Mathf.Clamp01(distance / radius) * 0.6f), role, source, true);
        }
        CoverProp.DamageArea(at, radius, damage * 0.5f);
        GroundGarrison.Flush(side, at, radius, role == GroundRole.Artillery ? GroundBattleRules.FlushChance : GroundBattleRules.FlushChance * 0.4f);
        if (side == GroundBattleRules.Attacker)
        {
            foreach (ObjectiveStructure structure in ObjectiveStructure.All.ToList())
                if (structure.Alive && GroundBattleRules.FlatDistance(structure.Position, at) <= radius + structure.Radius) structure.TakeDamage(damage * 0.35f, role);
        }
    }

    public void Barrage(int side, Vector3 at, float radius, int shells, float damage, float duration, Squad source, float warmup = 0.6f, float shellRadius = 3.5f)
    {
        StartCoroutine(Shelling(side, at, radius, shells, damage, duration, source, warmup, shellRadius));
    }

    private IEnumerator Shelling(int side, Vector3 at, float radius, int shells, float damage, float duration, Squad source, float warmup, float shellRadius)
    {
        Vector3 origin = source != null ? source.Position + Vector3.up * 2.5f : at + Vector3.up * 2.5f;
        yield return new WaitForSeconds(warmup);
        float step = duration / Mathf.Max(1, shells);
        for (int i = 0; i < shells && !Over; i++)
        {
            Vector2 offset = Random.insideUnitCircle * radius;
            Vector3 hit = at + new Vector3(offset.x, 0f, offset.y);
            hit.y = Region.Height(hit.x, hit.z);
            if (source != null && source.Alive) origin = source.Position + Vector3.up * 2.5f;
            float flight = Mathf.Clamp(GroundBattleRules.FlatDistance(origin, hit) / 45f, 0.8f, 2.2f);
            GroundFx.Instance?.Shell(origin, hit, flight);
            Explode(side, hit, shellRadius, damage, GroundRole.Artillery, flight, source, GroundFx.Look.Shell);
            yield return new WaitForSeconds(step);
        }
    }

    public bool CanEvacuate(Squad squad)
    {
        if (squad == null || !squad.Alive || Over || squad.Side != GroundBattleRules.Attacker || !HasOrbitalSupport(GroundBattleRules.Attacker)) return false;
        Vector2 zone = ZoneOf(GroundBattleRules.Attacker);
        return Vector2.Distance(new Vector2(squad.Position.x, squad.Position.z), zone) <= GroundBattleRules.ExtractRadius;
    }

    public void Evacuate(Squad squad)
    {
        if (!CanEvacuate(squad)) return;
        squad.Evacuate();
    }

    public string MissionName => GroundMissions.Name(Context.mission, Context.capitalRegion) + (Context.lastStand ? " - Last Stand" : "");

    public string ObjectiveSummary()
    {
        if (Briefing) return "Choose a landing zone";
        string mission = MissionName;
        switch (Context.mission)
        {
            case GroundMission.Raid:
                int downRaid = ObjectiveStructure.All.Count(o => o.marked && o.Ruined);
                return Extracting ? $"{mission}: pull back to the landing zone ({RemainingAttackers()} squads still out)" : $"{mission}: {downRaid}/{raidTarget} structures wrecked";
            case GroundMission.Sabotage:
                return $"{mission}: destroy the marked structure";
            case GroundMission.Rescue:
            case GroundMission.RescueCommander:
                float hold = Context.mission == GroundMission.Rescue ? GroundMissions.RescueHold : GroundMissions.PrisonHold;
                if (!escortSpawned) return $"{mission}: hold the camp {Mathf.FloorToInt(CampHold)}/{Mathf.RoundToInt(hold)}s";
                return $"{mission}: escort {(Escort != null ? Escort.Label : "them")} to the landing zone";
            case GroundMission.Purge:
                return $"{mission}: {Squad.All.Count(s => s.Alive && s.Side == GroundBattleRules.Defender)} resistance cells remain";
        }
        string clock = Context.lastStand ? $"  -  hold out {Clock(Mathf.Max(0f, TimeLimit - Elapsed))}" : "";
        string secure = PadHold > 0f ? $"  -  every point held {Mathf.FloorToInt(PadHold)}/{Mathf.RoundToInt(GroundBattleRules.PadHoldSeconds)}s" : $"  -  points {PointsHeld(GroundBattleRules.Attacker)}/{StrategicPoint.All.Count}";
        ObjectiveStructure seat = Headquarters;
        if (seat != null) return $"{mission}: {(seat.Alive ? "destroy the headquarters" : "headquarters destroyed")}{secure}{clock}";
        return $"{mission}: break the defenders{secure}{clock}";
    }

    private static string Clock(float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        return $"{s / 60}:{s % 60:00}";
    }

    public int PointsHeld(int side) => StrategicPoint.All.Count(p => p.Owner == side);

    public bool RandomOpenGround(float clearance, out Vector3 at)
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            Vector3 p = RandomPoint();
            Vector2 flat = new Vector2(p.x, p.z);
            if (Region.Submerged(p.x, p.z)) continue;
            if (Vector2.Distance(flat, ZoneOf(GroundBattleRules.Attacker)) < clearance + Region.zoneRadius) continue;
            if (Vector2.Distance(flat, Region.defenderZone) < clearance + Region.zoneRadius) continue;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 6f, NavMesh.AllAreas & ~(1 << GroundBattleRules.LiquidArea))) continue;
            at = hit.position;
            return true;
        }
        at = Vector3.zero;
        return false;
    }

    public Vector3 RandomPoint()
    {
        float x = Random.Range(Map.xMin, Map.xMax), z = Random.Range(Map.yMin, Map.yMax);
        return new Vector3(x, Region.Height(x, z), z);
    }

    public void SquadDied(Squad squad)
    {
        recorder?.Blast(squad.Position, squad.type.role == GroundRole.Infantry ? 2f : 5f);
        if (squad == Escort) escortLost = true;
    }

    public void StructureDestroyed(ObjectiveStructure structure)
    {
        if (structure.index >= 0) Context.ruinedMask |= 1 << structure.index;
        recorder?.Blast(structure.Position, structure.radius * 1.4f);
    }

    private int RemainingAttackers() => Squad.All.Count(s => s.Alive && s.Side == GroundBattleRules.Attacker);

    private Transform weatherFx;

    private void LateUpdate()
    {
        if (weatherFx == null) return;
        Camera view = Camera.main;
        if (view == null) return;
        Vector3 at = view.transform.position;
        weatherFx.position = new Vector3(at.x, GroundHeight(at), at.z);
    }

    private void Update()
    {
        if (cloudInstance != null)
        {
            Vector2 offset = cloudInstance.mainTextureOffset + new Vector2(0.004f, 0.0015f) * Time.deltaTime;
            cloudInstance.mainTextureOffset = offset;
            cloudInstance.SetTextureOffset("_BaseMap", offset);
        }

        if (Region == null || Briefing || Replaying) return;

        if (Over)
        {
            if (returnAt > 0f && Time.unscaledTime >= returnAt) ReturnToGalaxy();
            return;
        }

        float dt = Time.deltaTime;
        Elapsed += dt;

        GroundVision.SightMultiplier = GroundEnvironment.Sight(Weather) * (Hazards.Whiteout ? 0.45f : 1f);
        GroundVision.Tick(dt, PlayerSide);
        RenderSettings.fogEndDistance = Hazards.Whiteout ? baseFogEnd * 0.45f : baseFogEnd;
        RenderSettings.fogStartDistance = Hazards.Whiteout ? baseFogStart * 0.3f : baseFogStart;

        Color attackerColor = ColorOf(GroundBattleRules.Attacker), defenderColor = ColorOf(GroundBattleRules.Defender);
        foreach (StrategicPoint point in StrategicPoint.All)
        {
            point.Tick(dt);
            point.Show(attackerColor, defenderColor);
        }
        for (int side = 0; side < 2; side++)
        {
            float income = GroundBattleRules.BaseIncome + GroundBattleRules.IncomePerPoint * PointsHeld(side);
            if (Context.capital[side]) income *= 1f + GroundBattleRules.CapitalIncomeBonus;
            requisition[side] += income * dt;
        }

        UpdatePad(dt);
        UpdateCamp(dt);
        Hazards.Tick(this, dt);
        for (int side = 0; side < 2; side++) ai[side]?.Tick(this, dt);
        recorder?.Tick(dt);
        CheckVictory();
    }

    private void UpdatePad(float dt)
    {
        if (Context.mission != GroundMission.Assault || StrategicPoint.All.Count == 0) return;
        bool all = StrategicPoint.All.All(p => p.Owner == GroundBattleRules.Attacker);
        PadHold = all ? PadHold + dt : Mathf.Max(0f, PadHold - dt * 0.5f);
    }

    public ObjectiveStructure Headquarters => ObjectiveStructure.All.FirstOrDefault(o => o.kind == ObjectiveKind.Headquarters);

    public ObjectiveStructure Camp => ObjectiveStructure.All.FirstOrDefault(o => o.kind == ObjectiveKind.Camp);

    private void UpdateCamp(float dt)
    {
        if (Context.mission != GroundMission.Rescue && Context.mission != GroundMission.RescueCommander) return;
        ObjectiveStructure camp = Camp;
        if (camp == null || escortSpawned) return;
        bool attackers = Squad.All.Any(s => s.Alive && s.Combatant && s.Side == GroundBattleRules.Attacker && GroundBattleRules.FlatDistance(s.Position, camp.Position) <= GroundBattleRules.CampRadius);
        bool defenders = Squad.All.Any(s => s.Alive && s.Side == GroundBattleRules.Defender && GroundBattleRules.FlatDistance(s.Position, camp.Position) <= GroundBattleRules.CampRadius);
        if (attackers && !defenders) CampHold += dt;
        float needed = Context.mission == GroundMission.Rescue ? GroundMissions.RescueHold : GroundMissions.PrisonHold;
        camp.holdProgress = CampHold / needed;
        if (CampHold < needed) return;

        escortSpawned = true;
        camp.Mark(false);
        GroundUnitToken token;
        if (Context.mission == GroundMission.RescueCommander)
        {
            GroundHeroDefinition hero = GroundHeroes.Find(Context.captiveHero);
            RegimentType commander = GroundRoster.Commander(hero != null && hero.avanti);
            token = new GroundUnitToken { type = commander, armyName = hero != null ? hero.FullName : "Commander", strength = GroundHeroes.WoundedStrength, result = GroundHeroes.WoundedStrength, hero = hero?.id };
        }
        else
        {
            token = new GroundUnitToken { type = GroundRoster.Civilians, armyName = "Freed captives", strength = 1f, result = 1f };
        }
        Escort = SpawnSquad(GroundBattleRules.Attacker, token, camp.Position, FactionOf(GroundBattleRules.Attacker));
        if (Escort == null)
        {
            escortLost = true;
            return;
        }
        Escort.escort = Context.mission == GroundMission.Rescue;
        Vector2 zone = ZoneOf(GroundBattleRules.Attacker);
        Escort.MoveTo(new Vector3(zone.x, 0f, zone.y), false);
    }

    private bool EscortHome()
    {
        if (Escort == null || !Escort.Alive) return false;
        Vector2 zone = ZoneOf(GroundBattleRules.Attacker);
        return Vector2.Distance(new Vector2(Escort.Position.x, Escort.Position.z), zone) <= GroundBattleRules.ExtractRadius * 0.6f;
    }

    private void CheckVictory()
    {
        bool attackersLeft = Squad.All.Any(s => s.Alive && s.Combatant && s.Side == GroundBattleRules.Attacker) || podsInFlight[GroundBattleRules.Attacker] > 0;
        bool defendersLeft = Squad.All.Any(s => s.Alive && s.Side == GroundBattleRules.Defender) || podsInFlight[GroundBattleRules.Defender] > 0;

        if (!attackersLeft)
        {
            GroundUnitToken next = NextReserve(GroundBattleRules.Attacker);
            if (next != null && !Extracting) CallDropPod(GroundBattleRules.Attacker, next);
            else
            {
                bool evacuated = Units(GroundBattleRules.Attacker).Any(t => t.evacuated);
                End(Extracting && evacuated && Context.mission == GroundMission.Raid, false);
                return;
            }
        }

        switch (Context.mission)
        {
            case GroundMission.Raid:
                if (!Extracting && ObjectiveStructure.All.Count(o => o.marked && o.Ruined) >= raidTarget) Extracting = true;
                if (Extracting && Squad.All.Where(s => s.Alive && s.Side == GroundBattleRules.Attacker).All(s => Vector2.Distance(new Vector2(s.Position.x, s.Position.z), ZoneOf(GroundBattleRules.Attacker)) <= GroundBattleRules.ExtractRadius))
                {
                    End(true, false);
                    return;
                }
                break;
            case GroundMission.Sabotage:
                if (ObjectiveStructure.All.Any(o => o.marked && o.Ruined) || (ObjectiveStructure.All.Count(o => o.marked) == 0 && ObjectiveStructure.All.Any(o => o.Ruined)))
                {
                    End(true, false);
                    return;
                }
                break;
            case GroundMission.Rescue:
            case GroundMission.RescueCommander:
                if (escortLost)
                {
                    End(false, false);
                    return;
                }
                if (EscortHome())
                {
                    End(true, false);
                    return;
                }
                break;
            case GroundMission.Purge:
                if (!defendersLeft)
                {
                    End(true, false);
                    return;
                }
                break;
            default:
                if (!defendersLeft)
                {
                    GroundUnitToken next = NextReserve(GroundBattleRules.Defender);
                    if (next != null) CallDropPod(GroundBattleRules.Defender, next);
                    else
                    {
                        End(true, false);
                        return;
                    }
                }
                ObjectiveStructure seat = Headquarters;
                if (seat != null && !seat.Alive)
                {
                    End(true, false);
                    return;
                }
                if (PadHold >= GroundBattleRules.PadHoldSeconds)
                {
                    End(true, false);
                    return;
                }
                break;
        }
        if (Elapsed >= TimeLimit) End(false, false);
    }

    public void Retreat()
    {
        if (Over || Briefing) return;
        End(false, true);
    }

    private void End(bool attackerWon, bool retreated)
    {
        if (Over) return;
        Over = true;
        AttackerWon = attackerWon;
        foreach (Squad squad in Squad.All.ToList()) if (squad.Side < 2) squad.Result();
        if (retreated)
        {
            bool orbit = HasOrbitalSupport(GroundBattleRules.Attacker);
            foreach (GroundUnitToken token in Context.attackerUnits)
            {
                if (!token.deployed || token.evacuated) continue;
                token.result = orbit ? token.result * GroundBattleRules.RetreatPenalty : token.result * 0.4f;
            }
        }
        if (Escort != null && !attackerWon && Context.mission == GroundMission.RescueCommander) Escort = null;
        Context.Finish(attackerWon, retreated);
        recorder?.Finish(attackerWon);
        GameSpeed.SetSpeed(1f);
        if (PlayerSide < 0 || Context.autoBattle) returnAt = Time.unscaledTime + 1.5f;
    }

    public string ResultTitle()
    {
        if (!Over) return "";
        if (PlayerSide < 0) return AttackerWon ? "Attackers victorious" : "Defenders held";
        bool won = (PlayerSide == GroundBattleRules.Attacker) == AttackerWon;
        return won ? "Victory" : Context.attackerRetreated && PlayerSide == GroundBattleRules.Attacker ? "Retreat" : "Defeat";
    }

    public string ResultDetail()
    {
        if (!Over) return "";
        int attackersLeft = Context.attackerUnits.Count(t => t.result >= ArmyEntry.DestroyedBelow);
        int defendersLeft = Context.defenderUnits.Count(t => t.result >= ArmyEntry.DestroyedBelow);
        string sector = Context.regionName;
        string outcome = Context.mission switch
        {
            GroundMission.Raid => AttackerWon ? $"The raid on the {sector} succeeded. The damage will last." : "The raid failed.",
            GroundMission.Sabotage => AttackerWon ? "The saboteurs did their work." : "The saboteurs were stopped.",
            GroundMission.Rescue => AttackerWon ? "The captives are free." : "The captives remain in chains.",
            GroundMission.RescueCommander => AttackerWon ? "The commander is safe." : "The commander is still a prisoner.",
            GroundMission.Purge => AttackerWon ? "The resistance here is broken." : "The resistance holds on.",
            _ => AttackerWon ? $"The {sector} has fallen." : $"The {sector} holds."
        };
        int wrecked = CountBits(Context.ruinedMask & ~Context.startRuinedMask);
        return $"{outcome}\nAttacking regiments surviving: {attackersLeft}/{Context.attackerUnits.Count}\nDefending regiments surviving: {defendersLeft}/{Context.defenderUnits.Count}" +
               (wrecked > 0 ? $"\nStructures wrecked: {wrecked}" : "");
    }

    private static int CountBits(int mask)
    {
        int count = 0;
        while (mask != 0)
        {
            count += mask & 1;
            mask >>= 1;
        }
        return count;
    }

    public bool HasReplay => recorder != null && recorder.Data != null && Over;

    public void WatchReplay()
    {
        if (!HasReplay) return;
        GroundReplayData data = recorder.Data;
        GroundBattleContext context = GroundBattleContext.Ensure();
        context.replay = data;
        context.replayReturn = Context.planetName == "Preview" ? SceneManager.GetActiveScene().name : Context.returnScene;
        SceneManager.LoadScene(GroundBattleContext.SceneName);
    }

    public void ReturnToGalaxy()
    {
        returnAt = -1f;
        GameSpeed.Reset();
        if (string.IsNullOrEmpty(Context.returnScene)) return;
        if (Context.planetName == "Preview")
        {
            Context.Clear();
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            return;
        }
        SceneManager.LoadScene(Context.returnScene);
    }
}
