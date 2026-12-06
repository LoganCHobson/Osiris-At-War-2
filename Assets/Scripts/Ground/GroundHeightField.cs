using System.Collections.Generic;
using UnityEngine;

public static class GroundHeightField
{
    private struct Site
    {
        public Vector2 at;
        public float radius;
        public float height;
    }

    private struct Offsets
    {
        public float ax, az, bx, bz, cx, cz, dx, dz, ex, ez, fx, fz;
        public float duneAngle;
    }

    public static float[] Build(RegionMap region, int resolution)
    {
        Offsets o = OffsetsFor(region.seed);
        List<Site> sites = Sites(region, o);
        float[] heights = new float[resolution * resolution];
        float extent = region.Extent;
        float half = extent * 0.5f;
        float step = extent / (resolution - 1);
        for (int z = 0; z < resolution; z++)
        {
            float wz = -half + z * step;
            for (int x = 0; x < resolution; x++)
            {
                float wx = -half + x * step;
                heights[z * resolution + x] = Sample(region, o, sites, wx, wz);
            }
        }
        return heights;
    }

    private static Offsets OffsetsFor(int seed)
    {
        System.Random rng = new System.Random(seed ^ 0x5bd1e995);
        float R() => (float)rng.NextDouble() * 900f + 50f;
        return new Offsets
        {
            ax = R(), az = R(), bx = R(), bz = R(), cx = R(), cz = R(),
            dx = R(), dz = R(), ex = R(), ez = R(), fx = R(), fz = R(),
            duneAngle = (float)rng.NextDouble() * Mathf.PI
        };
    }

    private static List<Site> Sites(RegionMap region, Offsets o)
    {
        List<Site> sites = new List<Site>();
        void Add(Vector2 at, float radius)
        {
            float h = Raw(region, o, at.x, at.y);
            if (region.liquid) h = Mathf.Max(h, region.liquidLevel + 1.2f);
            sites.Add(new Site { at = at, radius = radius, height = h });
        }
        foreach (GroundObjective objective in region.objectives) Add(objective.position, 22f);
        foreach (Vector2 point in region.strategicPoints) Add(point, 14f);
        Add(region.attackerZone, region.zoneRadius + 12f);
        Add(region.defenderZone, region.zoneRadius + 12f);
        return sites;
    }

    private static float Sample(RegionMap region, Offsets o, List<Site> sites, float x, float z)
    {
        float h = Raw(region, o, x, z);
        float flat = 0f;
        foreach (Site site in sites)
        {
            float dx = x - site.at.x, dz = z - site.at.y;
            float reach = site.radius * 1.9f;
            float d2 = dx * dx + dz * dz;
            if (d2 > reach * reach) continue;
            float distance = Mathf.Sqrt(d2);
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(reach, site.radius * 0.7f, distance));
            if (weight <= flat) continue;
            h = Mathf.Lerp(h, site.height, weight);
            flat = weight;
        }
        float detail = (Fbm(x * 0.06f + o.fx, z * 0.06f + o.fz, 3, 0.5f) - 0.5f) * 1.6f * (0.4f + region.roughness);
        return h + detail * (1f - flat * 0.85f);
    }

    public static float Raw(RegionMap region, float x, float z) => Raw(region, OffsetsFor(region.seed), x, z);

    private static float Raw(RegionMap region, Offsets o, float x, float z)
    {
        float scale = 1f / Mathf.Max(60f, region.size);
        float u = x * scale, v = z * scale;
        float warpU = u + (Fbm(u * 1.4f + o.ax, v * 1.4f + o.az, 3, 0.5f) - 0.5f) * 0.45f;
        float warpV = v + (Fbm(u * 1.4f + o.bx, v * 1.4f + o.bz, 3, 0.5f) - 0.5f) * 0.45f;

        float hills = Fbm(warpU * 3.2f + o.cx, warpV * 3.2f + o.cz, 5, 0.5f + region.roughness * 0.12f);
        float ridges = Ridged(warpU * 2.4f + o.dx, warpV * 2.4f + o.dz, 4);
        float mountains = Mathf.Clamp01(region.mountains);
        float h;
        switch (region.relief)
        {
            case GroundRelief.Mesas:
            {
                float t = hills * 0.85f + ridges * 0.45f * mountains;
                h = Terrace(t, 4f, 0.82f) * 1.15f;
                break;
            }
            case GroundRelief.Dunes:
            {
                float along = warpU * Mathf.Cos(o.duneAngle) + warpV * Mathf.Sin(o.duneAngle);
                float wave = along * 26f + Fbm(warpU * 4f + o.ex, warpV * 4f + o.ez, 3, 0.5f) * 7f;
                float dune = Mathf.Pow(Mathf.Abs(Mathf.Sin(wave)), 1.6f);
                h = hills * 0.55f + dune * 0.28f + ridges * ridges * mountains * 0.35f;
                break;
            }
            case GroundRelief.Alpine:
                h = hills * 0.55f + Mathf.Pow(ridges, 2.2f) * (0.6f + mountains * 0.9f);
                break;
            case GroundRelief.Craters:
                h = hills * 0.6f + ridges * ridges * mountains * 0.55f + Craters(u, v, o) * 0.35f;
                break;
            case GroundRelief.Wetlands:
                h = hills * 0.7f + ridges * ridges * mountains * 0.25f;
                break;
            default:
                h = hills * 0.8f + ridges * ridges * mountains * 0.7f;
                break;
        }
        h *= region.heightScale;

        if (region.liquid)
        {
            float edge = Mathf.Abs(u) * 2f;
            float basin = Fbm(u * 2.2f + o.ex, v * 2.2f + o.ez, 3, 0.5f);
            float lake = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.95f, edge + (basin - 0.5f) * 0.6f));
            if (region.relief == GroundRelief.Wetlands)
                lake = Mathf.Max(lake, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.72f, basin)) * Mathf.InverseLerp(0.15f, 0.4f, edge));
            h -= lake * region.heightScale * 0.75f;
        }

        float playHalf = region.Half - 12f;
        float outside = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) - playHalf;
        if (outside > 0f)
        {
            float t = Mathf.SmoothStep(0f, 1f, outside / (region.apron * 0.55f));
            float peaks = Ridged(u * 3.1f + o.fx, v * 3.1f + o.fz, 4);
            h += t * region.rimHeight * (0.45f + peaks * 0.9f) + t * t * region.rimHeight * 0.35f;
        }
        return h;
    }

    private static float Craters(float u, float v, Offsets o)
    {
        float total = 0f;
        for (int layer = 0; layer < 2; layer++)
        {
            float frequency = layer == 0 ? 3f : 7f;
            float gx = u * frequency + o.ax * 0.01f, gz = v * frequency + o.az * 0.01f;
            int cx = Mathf.FloorToInt(gx), cz = Mathf.FloorToInt(gz);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ix = cx + dx, iz = cz + dz;
                    float hx = Hash(ix, iz, 11 + layer), hz = Hash(ix, iz, 23 + layer), hr = Hash(ix, iz, 37 + layer);
                    if (hr < 0.35f) continue;
                    float px = ix + hx, pz = iz + hz;
                    float radius = 0.18f + hr * 0.22f;
                    float d = Mathf.Sqrt((gx - px) * (gx - px) + (gz - pz) * (gz - pz)) / radius;
                    if (d > 1.6f) continue;
                    float bowl = d < 1f ? (d * d - 1f) : 0f;
                    float rim = Mathf.Exp(-(d - 1f) * (d - 1f) * 18f) * 0.45f;
                    total += (bowl + rim) * (layer == 0 ? 1f : 0.45f);
                }
            }
        }
        return total;
    }

    private static float Hash(int x, int z, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + salt * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    private static float Terrace(float t, float steps, float sharpness)
    {
        float scaled = t * steps;
        float floor = Mathf.Floor(scaled);
        float frac = scaled - floor;
        float shaped = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((frac - sharpness) / (1f - sharpness)));
        return (floor + Mathf.Lerp(frac * 0.15f, 1f, shaped)) / steps;
    }

    public static float Fbm(float x, float y, int octaves, float persistence)
    {
        float total = 0f, amplitude = 1f, norm = 0f, frequency = 1f;
        for (int i = 0; i < octaves; i++)
        {
            total += Mathf.PerlinNoise(x * frequency, y * frequency) * amplitude;
            norm += amplitude;
            amplitude *= persistence;
            frequency *= 2.03f;
        }
        return total / norm;
    }

    public static float Ridged(float x, float y, int octaves)
    {
        float total = 0f, amplitude = 1f, norm = 0f, frequency = 1f, weight = 1f;
        for (int i = 0; i < octaves; i++)
        {
            float n = 1f - Mathf.Abs(Mathf.PerlinNoise(x * frequency, y * frequency) * 2f - 1f);
            n *= n * weight;
            weight = Mathf.Clamp01(n * 1.6f);
            total += n * amplitude;
            norm += amplitude;
            amplitude *= 0.5f;
            frequency *= 2.1f;
        }
        return total / norm;
    }
}
