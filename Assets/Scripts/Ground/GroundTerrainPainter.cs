using UnityEngine;

public static class GroundTerrainPainter
{
    public static Texture2D Paint(RegionMap region, GroundPalette palette, Color[] tints, int size)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "GroundColors", anisoLevel = 4 };
        Color32[] pixels = new Color32[size * size];
        float seedX = (region.seed & 1023) * 0.37f, seedZ = ((region.seed >> 10) & 1023) * 0.41f;
        float step = region.size / size;
        float snowLine = region.heightScale * (1.35f - palette.frost * 1.2f);
        for (int pz = 0; pz < size; pz++)
        {
            for (int px = 0; px < size; px++)
            {
                float x = -region.Half + (px + 0.5f) * step;
                float z = -region.Half + (pz + 0.5f) * step;
                float h = region.Height(x, z);
                float dx = region.Height(x + step, z) - region.Height(x - step, z);
                float dz = region.Height(x, z + step) - region.Height(x, z - step);
                float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / (2f * step)) * Mathf.Rad2Deg;
                float noise = Mathf.PerlinNoise(x * 0.02f + seedX, z * 0.02f + seedZ);
                Color color = Color.Lerp(tints[0], tints[1], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.7f, noise)));
                color = Color.Lerp(color, tints[2], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(22f, 36f, slope)));
                color = Color.Lerp(color, tints[3], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(snowLine, snowLine + region.heightScale * 0.35f, h)));
                float light = Mathf.Clamp(1f + (-dx - dz) / (2f * step) * 0.9f, 0.65f, 1.25f);
                color *= light;
                if (region.liquid && h < region.liquidLevel) color = palette.hasLava ? palette.lava : Color.Lerp(palette.water, Color.black, Mathf.Clamp01((region.liquidLevel - h) * 0.1f));
                color.a = 1f;
                pixels[pz * size + px] = color;
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    public static Texture2D Clouds(GroundPalette palette, int size, int seed)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "GroundClouds" };
        Color32[] pixels = new Color32[size * size];
        float ox = (seed & 511) * 0.13f, oz = ((seed >> 9) & 511) * 0.17f;
        float threshold = 1f - palette.cloudCover;
        for (int py = 0; py < size; py++)
        {
            for (int px = 0; px < size; px++)
            {
                float u = px / (float)size, v = py / (float)size;
                float n = Tileable(u, v, 4f, ox, oz) * 0.65f + Tileable(u, v, 9f, oz, ox) * 0.35f;
                float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(threshold - 0.1f, threshold + 0.25f, n));
                pixels[py * size + px] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    private static float Tileable(float u, float v, float scale, float ox, float oz)
    {
        float a = Mathf.PerlinNoise(u * scale + ox, v * scale + oz);
        float b = Mathf.PerlinNoise((u - 1f) * scale + ox, v * scale + oz);
        float c = Mathf.PerlinNoise(u * scale + ox, (v - 1f) * scale + oz);
        float d = Mathf.PerlinNoise((u - 1f) * scale + ox, (v - 1f) * scale + oz);
        return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
    }
}
