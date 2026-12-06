using System.Collections.Generic;
using UnityEngine;

public static class GroundTerrainBuilder
{
    public const int HeightResolution = 513;
    private const int SplatResolution = 512;
    private const int DetailResolution = 512;

    private const int BaseLayer = 0, PatchLayer = 1, RockLayer = 2, HighLayer = 3;

    public static Terrain Build(RegionMap region, GroundPalette palette, PlanetArchetype archetype, Transform parent, int layer, IList<Vector2> clear, out Color[] layerTints)
    {
        GroundFlora flora = GroundFlora.Load();
        GroundFlora.Biome biome = flora != null ? flora.For(archetype) : new GroundFlora.Biome();
        float[] field = region.Field(HeightResolution);
        float extent = region.Extent;
        float floor = region.Floor, ceiling = region.Ceiling;

        TerrainData data = new TerrainData { name = "GroundTerrain" };
        data.heightmapResolution = HeightResolution;
        data.size = new Vector3(extent, ceiling - floor, extent);
        float[,] heights = new float[HeightResolution, HeightResolution];
        for (int z = 0; z < HeightResolution; z++)
            for (int x = 0; x < HeightResolution; x++)
                heights[z, x] = Mathf.Clamp01((field[z * HeightResolution + x] - floor) / (ceiling - floor));
        data.SetHeights(0, 0, heights);

        layerTints = LayerTints(palette, biome);
        GroundSurface[] surfaces = { biome.baseSurface, biome.patchSurface, GroundSurface.Rock, palette.frost > 0.05f || biome.highSurface != GroundSurface.Snow ? biome.highSurface : GroundSurface.Rock };
        TerrainLayer[] layers = new TerrainLayer[4];
        float[] tiles = { 9f, 11f, 16f, 13f };
        for (int i = 0; i < 4; i++)
        {
            GroundFlora.SurfaceSet photo = flora != null ? flora.Surface(surfaces[i]) : null;
            Texture2D albedo, normal;
            if (photo != null)
            {
                albedo = GroundSurfaces.FromPhoto(photo, surfaces[i], layerTints[i]);
                normal = photo.normal;
                tiles[i] = photo.tile;
            }
            else GroundSurfaces.Build(surfaces[i], layerTints[i], region.seed + i * 977, out albedo, out normal);
            layers[i] = new TerrainLayer
            {
                name = surfaces[i].ToString(),
                diffuseTexture = albedo,
                normalMapTexture = normal,
                normalScale = 1f,
                tileSize = new Vector2(tiles[i], tiles[i]),
                smoothness = surfaces[i] == GroundSurface.Snow ? 0.35f : surfaces[i] == GroundSurface.Mud ? 0.4f : 0.05f,
                metallic = 0f
            };
        }
        data.terrainLayers = layers;
        data.alphamapResolution = SplatResolution;
        data.SetAlphamaps(0, 0, Splat(region, palette, field, clear));

        System.Random rng = new System.Random(region.seed ^ 0x2f6b);
        List<Vector2> occupied = new List<Vector2>(clear);
        foreach (GroundProp prop in region.Props) occupied.Add(prop.position);
        Trees(data, region, biome, palette, field, occupied, rng);
        Details(data, region, biome, palette, flora, field, rng);

        GameObject go = Terrain.CreateTerrainGameObject(data);
        go.name = "Terrain";
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(-extent * 0.5f, floor, -extent * 0.5f);
        Terrain terrain = go.GetComponent<Terrain>();
        if (flora != null && flora.terrainMaterial != null) terrain.materialTemplate = flora.terrainMaterial;
        terrain.drawInstanced = false;
        terrain.heightmapPixelError = 3f;
        terrain.basemapDistance = 600f;
        terrain.treeDistance = 1200f;
        terrain.treeBillboardDistance = 1200f;
        terrain.treeMaximumFullLODCount = 10000;
        terrain.detailObjectDistance = 160f;
        terrain.detailObjectDensity = 1f;
        terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        terrain.allowAutoConnect = false;
        return terrain;
    }

    public static Color[] LayerTints(GroundPalette palette, GroundFlora.Biome biome)
    {
        Color rock = Color.Lerp(palette.soilHigh, new Color(0.42f, 0.41f, 0.4f), 0.45f);
        Color high = biome.highSurface == GroundSurface.Snow ? Color.Lerp(palette.ice, Color.white, 0.4f) : Color.Lerp(palette.peaks, rock, 0.5f);
        Color baseTint = palette.soilLow;
        if (biome.baseSurface == GroundSurface.Grass || biome.baseSurface == GroundSurface.Moss) baseTint = Color.Lerp(baseTint, biome.leaves, 0.45f);
        if (biome.baseSurface == GroundSurface.Snow) baseTint = Color.Lerp(palette.ice, Color.white, 0.3f);
        return new[] { Boost(baseTint, 0.46f), Boost(Color.Lerp(palette.soilMid, palette.soilHigh, 0.25f) * 0.92f, 0.42f), Boost(rock, 0.42f), Boost(high, 0.45f) };
    }

    private static Color Boost(Color c, float floor)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        Color boosted = Color.HSVToRGB(h, Mathf.Clamp(s * 0.85f, 0f, 0.42f), Mathf.Clamp(v, floor, 0.68f));
        boosted.a = 1f;
        return boosted;
    }

    private static float SampleField(float[] field, float gx, float gz)
    {
        int res = HeightResolution;
        gx = Mathf.Clamp(gx, 0f, res - 1.001f);
        gz = Mathf.Clamp(gz, 0f, res - 1.001f);
        int x0 = (int)gx, z0 = (int)gz;
        float tx = gx - x0, tz = gz - z0;
        int i = z0 * res + x0;
        return Mathf.Lerp(Mathf.Lerp(field[i], field[i + 1], tx), Mathf.Lerp(field[i + res], field[i + res + 1], tx), tz);
    }

    private static float Slope(float[] field, float gx, float gz, float cell)
    {
        float dx = SampleField(field, gx + 1f, gz) - SampleField(field, gx - 1f, gz);
        float dz = SampleField(field, gx, gz + 1f) - SampleField(field, gx, gz - 1f);
        return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / (2f * cell)) * Mathf.Rad2Deg;
    }

    private static float[,,] Splat(RegionMap region, GroundPalette palette, float[] field, IList<Vector2> clear)
    {
        float[,,] maps = new float[SplatResolution, SplatResolution, 4];
        float extent = region.Extent, half = extent * 0.5f;
        float cell = extent / (HeightResolution - 1);
        float ox = (region.seed & 1023) * 0.37f, oz = ((region.seed >> 10) & 1023) * 0.41f;
        float snowLine = region.heightScale * (1.35f - palette.frost * 1.2f);
        for (int sz = 0; sz < SplatResolution; sz++)
        {
            for (int sx = 0; sx < SplatResolution; sx++)
            {
                float u = (sx + 0.5f) / SplatResolution, v = (sz + 0.5f) / SplatResolution;
                float gx = u * (HeightResolution - 1), gz = v * (HeightResolution - 1);
                float wx = -half + u * extent, wz = -half + v * extent;
                float h = SampleField(field, gx, gz);
                float slope = Slope(field, gx, gz, cell);
                float noise = GroundHeightField.Fbm(wx * 0.02f + ox, wz * 0.02f + oz, 4, 0.55f);
                float fine = Mathf.PerlinNoise(wx * 0.11f + oz, wz * 0.11f + ox);

                float rock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(22f + noise * 8f, 36f + noise * 6f, slope));
                float high = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(snowLine, snowLine + region.heightScale * 0.35f, h + (noise - 0.5f) * region.heightScale * 0.5f));
                if (palette.frost > 0.4f) high = Mathf.Max(high, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f - palette.frost * 0.4f, 0.75f - palette.frost * 0.4f, noise)) * (1f - rock * 0.8f));
                float patch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f, 0.66f, noise * 0.75f + fine * 0.35f));
                foreach (Vector2 site in clear)
                {
                    float d = Vector2.Distance(site, new Vector2(wx, wz));
                    if (d < 26f) patch = Mathf.Max(patch, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(26f, 10f, d + (fine - 0.5f) * 10f)));
                }
                if (region.liquid)
                {
                    float shore = Mathf.InverseLerp(region.liquidLevel + 2.5f, region.liquidLevel + 0.2f, h);
                    patch = Mathf.Max(patch, shore);
                }

                float wRock = rock;
                float wHigh = high * (1f - rock * 0.6f);
                float wPatch = patch * (1f - wRock) * (1f - wHigh);
                float wBase = Mathf.Max(0f, 1f - wRock - wHigh - wPatch);
                float sum = wRock + wHigh + wPatch + wBase;
                maps[sz, sx, BaseLayer] = wBase / sum;
                maps[sz, sx, PatchLayer] = wPatch / sum;
                maps[sz, sx, RockLayer] = wRock / sum;
                maps[sz, sx, HighLayer] = wHigh / sum;
            }
        }
        return maps;
    }

    private static GameObject Tinted(GameObject prefab, GroundPalette palette, GroundFlora.Biome biome, float shift)
    {
        GameObject clone = Object.Instantiate(prefab);
        clone.name = prefab.name;
        clone.SetActive(false);
        clone.hideFlags = HideFlags.HideAndDontSave;
        Color leaves = Color.Lerp(biome.leaves, Color.Lerp(palette.soilLow, palette.soilMid, 0.3f), biome.leavesFromSoil);
        Color.RGBToHSV(leaves, out float lh, out float ls, out float lv);
        leaves = Color.HSVToRGB(Mathf.Repeat(lh + shift * 0.04f, 1f), Mathf.Clamp(ls * (1f + shift * 0.15f), 0f, 0.5f), Mathf.Clamp(lv * (1f + shift * 0.18f), 0f, 0.42f));
        foreach (Renderer renderer in clone.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;
                Material copy = new Material(materials[i]);
                string key = materials[i].name;
                Color color = key.Contains("Leaves") ? leaves
                    : key.Contains("Bark") ? biome.bark
                    : key.Contains("Stone") ? Color.Lerp(palette.soilHigh, new Color(0.45f, 0.44f, 0.42f), 0.5f)
                    : copy.HasProperty("_BaseColor") ? copy.GetColor("_BaseColor") : Color.white;
                if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", color);
                copy.enableInstancing = true;
                materials[i] = copy;
            }
            renderer.sharedMaterials = materials;
        }
        return clone;
    }

    private static void Trees(TerrainData data, RegionMap region, GroundFlora.Biome biome, GroundPalette palette, float[] field, List<Vector2> occupied, System.Random rng)
    {
        List<TreePrototype> prototypes = new List<TreePrototype>();
        List<int> treeKinds = new List<int>(), shrubKinds = new List<int>();
        foreach (GameObject tree in biome.trees)
        {
            if (tree == null) continue;
            for (int variant = 0; variant < 2; variant++)
            {
                treeKinds.Add(prototypes.Count);
                prototypes.Add(new TreePrototype { prefab = Tinted(tree, palette, biome, variant == 0 ? -1f : 1f), bendFactor = 0f });
            }
        }
        foreach (GameObject shrub in biome.shrubs)
        {
            if (shrub == null) continue;
            shrubKinds.Add(prototypes.Count);
            prototypes.Add(new TreePrototype { prefab = Tinted(shrub, palette, biome, (float)rng.NextDouble() * 2f - 1f), bendFactor = 0f });
        }
        data.treePrototypes = prototypes.ToArray();
        if (prototypes.Count == 0) return;

        float extent = region.Extent, half = extent * 0.5f;
        float cell = extent / (HeightResolution - 1);
        float ox = (float)rng.NextDouble() * 400f, oz = (float)rng.NextDouble() * 400f;
        float treeLine = region.heightScale * 1.2f + region.rimHeight * 0.55f;
        List<TreeInstance> instances = new List<TreeInstance>();
        float playHalf = region.Half;
        float step = 5.5f;
        SpatialHash blocked = new SpatialHash(12f);
        foreach (Vector2 p in occupied) blocked.Add(p);

        for (float z = -half + step; z < half - step; z += step)
        {
            for (float x = -half + step; x < half - step; x += step)
            {
                float jx = x + ((float)rng.NextDouble() - 0.5f) * step * 0.9f;
                float jz = z + ((float)rng.NextDouble() - 0.5f) * step * 0.9f;
                bool inside = Mathf.Abs(jx) < playHalf && Mathf.Abs(jz) < playHalf;
                float density = GroundHeightField.Fbm(jx * 0.009f + ox, jz * 0.009f + oz, 4, 0.5f);
                float threshold = inside ? 0.66f - biome.forest * 0.22f : 0.6f - biome.forest * 0.3f;
                bool shrub = false;
                if (density < threshold)
                {
                    if (shrubKinds.Count == 0 || !inside || rng.NextDouble() > 0.035 + biome.forest * 0.03) continue;
                    shrub = true;
                }
                else if (rng.NextDouble() > (inside ? 0.55 : 0.8)) continue;

                float gx = (jx + half) / extent * (HeightResolution - 1), gz = (jz + half) / extent * (HeightResolution - 1);
                float h = SampleField(field, gx, gz);
                if (region.liquid && h < region.liquidLevel + 0.8f) continue;
                if (h > treeLine) continue;
                if (Slope(field, gx, gz, cell) > (shrub ? 30f : 34f)) continue;
                if (inside && blocked.Near(new Vector2(jx, jz), shrub ? 5f : 9f)) continue;
                if (inside && ClearOfSites(region, jx, jz) == false) continue;

                List<int> kinds = shrub || treeKinds.Count == 0 ? shrubKinds : treeKinds;
                if (kinds.Count == 0) continue;
                float scale = shrub ? 0.7f + (float)rng.NextDouble() * 0.7f : 0.75f + (float)rng.NextDouble() * 0.7f;
                instances.Add(new TreeInstance
                {
                    prototypeIndex = kinds[rng.Next(kinds.Count)],
                    position = new Vector3((jx + half) / extent, 0f, (jz + half) / extent),
                    widthScale = scale * (0.9f + (float)rng.NextDouble() * 0.2f),
                    heightScale = scale,
                    rotation = (float)rng.NextDouble() * Mathf.PI * 2f,
                    color = Color.white,
                    lightmapColor = Color.white
                });
                if (instances.Count >= 9000) break;
            }
            if (instances.Count >= 9000) break;
        }
        data.SetTreeInstances(instances.ToArray(), true);
    }

    private static bool ClearOfSites(RegionMap region, float x, float z)
    {
        Vector2 at = new Vector2(x, z);
        foreach (GroundObjective objective in region.objectives) if (Vector2.Distance(objective.position, at) < 34f) return false;
        foreach (Vector2 point in region.strategicPoints) if (Vector2.Distance(point, at) < 22f) return false;
        if (Vector2.Distance(region.attackerZone, at) < region.zoneRadius + 18f) return false;
        if (Vector2.Distance(region.defenderZone, at) < region.zoneRadius + 18f) return false;
        return true;
    }

    private static void Details(TerrainData data, RegionMap region, GroundFlora.Biome biome, GroundPalette palette, GroundFlora flora, float[] field, System.Random rng)
    {
        List<DetailPrototype> prototypes = new List<DetailPrototype>();
        bool grass = biome.grass > 0.02f;
        Color leaves = Color.Lerp(biome.leaves, Color.Lerp(palette.soilLow, palette.soilMid, 0.3f), biome.leavesFromSoil);
        if (grass)
        {
            prototypes.Add(new DetailPrototype
            {
                prototypeTexture = GroundSurfaces.GrassBlades(region.seed),
                renderMode = DetailRenderMode.Grass,
                usePrototypeMesh = false,
                useInstancing = false,
                healthyColor = Color.Lerp(leaves, palette.soilLow, 0.35f) * 1.15f,
                dryColor = Color.Lerp(palette.soilMid, palette.soilHigh, 0.3f),
                minWidth = 0.7f,
                maxWidth = 1.4f,
                minHeight = 0.5f,
                maxHeight = 1.2f,
                noiseSpread = 0.35f,
                useDensityScaling = true
            });
        }
        List<GameObject> pebbles = new List<GameObject>();
        if (flora != null)
        {
            foreach (GameObject pebble in flora.pebbles)
            {
                if (pebble == null) continue;
                GameObject tinted = Tinted(pebble, palette, biome, 0f);
                pebbles.Add(tinted);
                prototypes.Add(new DetailPrototype
                {
                    prototype = tinted,
                    usePrototypeMesh = true,
                    renderMode = DetailRenderMode.VertexLit,
                    useInstancing = true,
                    minWidth = 0.6f,
                    maxWidth = 1.5f,
                    minHeight = 0.6f,
                    maxHeight = 1.4f,
                    noiseSpread = 0.5f,
                    healthyColor = Color.white,
                    dryColor = Color.white
                });
            }
        }
        data.SetDetailResolution(DetailResolution, 32);
        data.detailPrototypes = prototypes.ToArray();
        if (prototypes.Count == 0) return;

        float extent = region.Extent, half = extent * 0.5f;
        float cell = extent / (HeightResolution - 1);
        float ox = (float)rng.NextDouble() * 300f, oz = (float)rng.NextDouble() * 300f;
        int[][,] layers = new int[prototypes.Count][,];
        for (int i = 0; i < prototypes.Count; i++) layers[i] = new int[DetailResolution, DetailResolution];
        float[,,] splat = data.GetAlphamaps(0, 0, SplatResolution, SplatResolution);
        for (int dz = 0; dz < DetailResolution; dz++)
        {
            for (int dx = 0; dx < DetailResolution; dx++)
            {
                float u = (dx + 0.5f) / DetailResolution, v = (dz + 0.5f) / DetailResolution;
                float wx = -half + u * extent, wz = -half + v * extent;
                float gx = u * (HeightResolution - 1), gz = v * (HeightResolution - 1);
                float h = SampleField(field, gx, gz);
                if (region.liquid && h < region.liquidLevel + 0.3f) continue;
                int sx = Mathf.Min(SplatResolution - 1, (int)(u * SplatResolution)), sz = Mathf.Min(SplatResolution - 1, (int)(v * SplatResolution));
                float baseWeight = splat[sz, sx, BaseLayer];
                float rockWeight = splat[sz, sx, RockLayer];
                int next = 0;
                if (grass)
                {
                    float clump = Mathf.PerlinNoise(wx * 0.05f + ox, wz * 0.05f + oz);
                    float amount = baseWeight * biome.grass * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.6f, clump));
                    layers[0][dz, dx] = Mathf.RoundToInt(amount * 9f);
                    next = 1;
                }
                for (int p = next; p < prototypes.Count; p++)
                {
                    if (rng.NextDouble() > 0.06 + rockWeight * 0.25) continue;
                    layers[p][dz, dx] = rng.Next(1, 3);
                }
            }
        }
        for (int i = 0; i < prototypes.Count; i++) data.SetDetailLayer(0, 0, i, layers[i]);
    }

    private class SpatialHash
    {
        private readonly float cell;
        private readonly Dictionary<long, List<Vector2>> buckets = new Dictionary<long, List<Vector2>>();

        public SpatialHash(float cell) => this.cell = cell;

        private long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public void Add(Vector2 p)
        {
            long key = Key(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell));
            if (!buckets.TryGetValue(key, out List<Vector2> list)) buckets[key] = list = new List<Vector2>();
            list.Add(p);
        }

        public bool Near(Vector2 p, float radius)
        {
            int cx = Mathf.FloorToInt(p.x / cell), cz = Mathf.FloorToInt(p.y / cell);
            int reach = Mathf.CeilToInt(radius / cell);
            for (int z = cz - reach; z <= cz + reach; z++)
                for (int x = cx - reach; x <= cx + reach; x++)
                    if (buckets.TryGetValue(Key(x, z), out List<Vector2> list))
                        foreach (Vector2 q in list)
                            if ((q - p).sqrMagnitude < radius * radius) return true;
            return false;
        }
    }
}
