using System;
using System.Collections.Generic;
using UnityEngine;

public static class GroundMapGenerator
{
    public const int MaxRegions = 5;

    public static GroundMap Generate(Planet planet)
    {
        GroundMap map = ScriptableObject.CreateInstance<GroundMap>();
        Fill(map, planet.planetName, planet.Appearance);
        return map;
    }

    public static void Fill(GroundMap map, string planetName, PlanetAppearance look)
    {
        map.name = GroundMap.Key(planetName);
        map.planetName = planetName;
        map.archetype = look.archetype;
        map.palette = Palette(look);
        map.regions = new List<RegionMap>();
        int baseSeed = look.seed ^ StableHash(planetName);
        for (int index = 0; index < MaxRegions; index++)
            map.regions.Add(Region(index, baseSeed * 31 + (index + 1) * 7919, look, map.palette));
    }

    public static int StableHash(string text)
    {
        unchecked
        {
            int hash = 23;
            if (text != null) foreach (char c in text) hash = hash * 31 + c;
            return hash;
        }
    }

    public static GroundPalette Palette(PlanetAppearance look)
    {
        PlanetArchetype type = look.archetype;
        bool dry = type == PlanetArchetype.Desert || type == PlanetArchetype.Arid || type == PlanetArchetype.Barren || type == PlanetArchetype.Volcanic;
        float frost = type == PlanetArchetype.Tundra ? 0.65f : type == PlanetArchetype.Taiga ? 0.25f : look.iceCaps * 0.4f;
        Color atmo = look.atmosphere;
        float thinness = type == PlanetArchetype.Barren ? 0.75f : Mathf.Clamp01(1f - look.atmosphereIntensity * 0.6f);
        Color sky = Color.Lerp(atmo, new Color(0.02f, 0.02f, 0.05f), thinness * 0.7f);
        Color horizon = Color.Lerp(atmo, Color.white, 0.45f);
        Color cloudRgb = new Color(look.clouds.r, look.clouds.g, look.clouds.b);
        Color fog = Color.Lerp(horizon, cloudRgb, look.cloudCover * 0.5f);
        fog = Color.Lerp(fog, look.midland, 0.15f);
        Color prop = Color.Lerp(look.highland, look.midland, 0.3f) * 0.75f;
        prop.a = 1f;

        return new GroundPalette
        {
            soilLow = Color.Lerp(look.lowland, look.ice, frost * 0.6f),
            soilMid = Color.Lerp(look.midland, look.ice, frost * 0.4f),
            soilHigh = Color.Lerp(look.highland, look.ice, frost * 0.25f),
            peaks = look.peaks,
            water = look.shallowWater,
            lava = look.lava,
            ice = look.ice,
            sky = sky,
            horizon = horizon,
            fog = fog,
            clouds = look.clouds,
            cloudCover = look.cloudCover,
            fogDensity = Mathf.Clamp(0.002f + look.atmosphereThickness * 0.03f + look.cloudCover * 0.004f, 0.001f, 0.012f),
            hasWater = !dry && look.seaLevel >= 0.42f,
            hasLava = type == PlanetArchetype.Volcanic || look.lavaAmount > 0.25f,
            frost = frost,
            propTint = prop
        };
    }

    public static GroundRelief Relief(PlanetArchetype type)
    {
        switch (type)
        {
            case PlanetArchetype.Desert: return GroundRelief.Dunes;
            case PlanetArchetype.Arid:
            case PlanetArchetype.Toxic: return GroundRelief.Mesas;
            case PlanetArchetype.Tundra:
            case PlanetArchetype.Taiga:
            case PlanetArchetype.Exotic: return GroundRelief.Alpine;
            case PlanetArchetype.Volcanic:
            case PlanetArchetype.Barren: return GroundRelief.Craters;
            case PlanetArchetype.Swamp:
            case PlanetArchetype.Jungle: return GroundRelief.Wetlands;
            default: return GroundRelief.Rolling;
        }
    }

    private static RegionMap Region(int index, int seed, PlanetAppearance look, GroundPalette palette)
    {
        System.Random rng = new System.Random(seed);
        RegionMap region = new RegionMap { index = index, seed = seed };
        region.props = new List<GroundProp>();
        float flatness = index == 0 ? 0.75f : 1f;
        region.relief = Relief(look.archetype);
        region.mountains = Mathf.Clamp01(look.mountains * 0.8f + 0.2f);
        region.roughness = Mathf.Clamp01(0.3f + look.surfaceDetail);
        region.heightScale = (14f + look.mountains * 26f) * flatness;
        region.rimHeight = 45f + look.mountains * 65f;
        region.liquid = palette.hasWater || palette.hasLava;
        region.liquidLevel = region.liquid ? region.heightScale * 0.14f : 0f;

        Layout(region, index == 0, rng);
        region.ResetField();
        Scatter(region, rng, look, palette, index == 0);
        region.PackProps();
        return region;
    }

    private static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    private static bool Dry(RegionMap region, Vector2 at) => !region.liquid || GroundHeightField.Raw(region, at.x, at.y) > region.liquidLevel + 1.5f;

    private static void Layout(RegionMap region, bool capital, System.Random rng)
    {
        float half = region.Half;
        float lane = region.liquid ? 0.55f * half : 0.8f * half;
        region.attackerZone = new Vector2(Range(rng, -0.15f, 0.15f) * half, -half + 42f);
        region.defenderZone = new Vector2(Range(rng, -0.15f, 0.15f) * half, half - 40f);

        foreach ((ObjectiveKind type, Vector2 at) in ObjectiveSlots(capital))
        {
            Vector2 position = at * half + new Vector2(Range(rng, -10f, 10f), Range(rng, -10f, 10f));
            position.x = Mathf.Clamp(position.x, -lane, lane);
            region.objectives.Add(new GroundObjective { kind = type, position = position, rotation = Range(rng, -25f, 25f) + 180f });
        }

        region.strategicPoints.Add(new Vector2(Range(rng, -25f, 25f), -half + 100f));
        int wanted = 8 + rng.Next(4);
        for (int attempt = 0; attempt < 1200 && region.strategicPoints.Count < wanted; attempt++)
        {
            Vector2 candidate = new Vector2(Range(rng, -lane, lane), Range(rng, -0.55f, 0.55f) * half);
            if (region.strategicPoints.Exists(p => Vector2.Distance(p, candidate) < 60f)) continue;
            if (region.objectives.Exists(o => Vector2.Distance(o.position, candidate) < 38f)) continue;
            if (Vector2.Distance(candidate, region.defenderZone) < region.zoneRadius + 24f) continue;
            if (!Dry(region, candidate)) continue;
            region.strategicPoints.Add(candidate);
        }
    }

    public static IEnumerable<(ObjectiveKind, Vector2)> ObjectiveSlots(bool capital)
    {
        if (capital)
        {
            yield return (ObjectiveKind.Headquarters, new Vector2(0f, 0.62f));
            yield return (ObjectiveKind.Factory, new Vector2(-0.3f, 0.44f));
            yield return (ObjectiveKind.Factory, new Vector2(0.3f, 0.44f));
            yield return (ObjectiveKind.Factory, new Vector2(0f, 0.26f));
            yield break;
        }
        yield return (ObjectiveKind.Factory, new Vector2(-0.26f, 0.5f));
        yield return (ObjectiveKind.Factory, new Vector2(0.26f, 0.5f));
        yield return (ObjectiveKind.Factory, new Vector2(0f, 0.3f));
    }

    private static GroundPropKind[] PropKinds(PlanetArchetype type)
    {
        switch (type)
        {
            case PlanetArchetype.Terran:
            case PlanetArchetype.Jungle:
            case PlanetArchetype.Swamp:
                return new[] { GroundPropKind.Tree, GroundPropKind.Tree, GroundPropKind.Tree, GroundPropKind.Rock, GroundPropKind.Boulders };
            case PlanetArchetype.Taiga:
                return new[] { GroundPropKind.Tree, GroundPropKind.Tree, GroundPropKind.Rock, GroundPropKind.Boulders };
            case PlanetArchetype.Desert:
            case PlanetArchetype.Arid:
                return new[] { GroundPropKind.Spire, GroundPropKind.Rock, GroundPropKind.Boulders, GroundPropKind.Boulders };
            case PlanetArchetype.Volcanic:
                return new[] { GroundPropKind.Spire, GroundPropKind.Spire, GroundPropKind.Rock };
            case PlanetArchetype.Toxic:
                return new[] { GroundPropKind.Spire, GroundPropKind.Rock, GroundPropKind.Crystal };
            case PlanetArchetype.Exotic:
                return new[] { GroundPropKind.Crystal, GroundPropKind.Crystal, GroundPropKind.Spire, GroundPropKind.Rock };
            default:
                return new[] { GroundPropKind.Rock, GroundPropKind.Boulders, GroundPropKind.Spire };
        }
    }

    private static void Scatter(RegionMap region, System.Random rng, PlanetAppearance look, GroundPalette palette, bool capital)
    {
        GroundPropKind[] natural = PropKinds(look.archetype);
        float urban = Mathf.Clamp01(look.cityDensity + (capital ? 0.35f : 0.12f));
        float ox = (float)rng.NextDouble() * 500f, oz = (float)rng.NextDouble() * 500f;
        int target = 230 + rng.Next(110);
        float edge = region.Half - 10f;
        for (int attempt = 0; attempt < 12000 && region.props.Count < target; attempt++)
        {
            Vector2 at = new Vector2(Range(rng, -edge, edge), Range(rng, -edge, edge));
            if (Mathf.PerlinNoise(at.x * 0.012f + ox, at.y * 0.012f + oz) < 0.42f) continue;
            if (region.Submerged(at.x, at.y)) continue;
            if (Vector2.Distance(at, region.attackerZone) < region.zoneRadius + 10f) continue;
            if (Vector2.Distance(at, region.defenderZone) < region.zoneRadius + 8f) continue;
            if (region.objectives.Exists(o => Vector2.Distance(o.position, at) < 22f)) continue;
            if (region.strategicPoints.Exists(p => Vector2.Distance(p, at) < 13f)) continue;
            if (region.props.Exists(p => Vector2.Distance(p.position, at) < 6f)) continue;

            GroundPropKind prop;
            double roll = rng.NextDouble();
            if (roll < urban * 0.45) prop = GroundPropKind.Ruin;
            else if (roll < urban * 0.45 + 0.08) prop = GroundPropKind.Wreck;
            else prop = natural[rng.Next(natural.Length)];

            float size = 1.2f + Mathf.Pow((float)rng.NextDouble(), 1.6f) * 3.6f;
            if (prop == GroundPropKind.Wreck) size = Mathf.Max(size, 3.4f);
            region.props.Add(new GroundProp { position = at, rotation = Range(rng, 0f, 360f), size = size, kind = prop });
        }
    }
}
