using UnityEngine;

public enum GroundSurface { Grass, Dirt, Rock, Snow, Sand, Ash, Mud, Gravel, Moss, Cracked }

public static class GroundSurfaces
{
    public const int Size = 512;

    private static readonly float[] Cosines = Table(true);
    private static readonly float[] Sines = Table(false);

    private static float[] Table(bool cosine)
    {
        float[] table = new float[256];
        for (int i = 0; i < 256; i++) table[i] = cosine ? Mathf.Cos(i / 256f * Mathf.PI * 2f) : Mathf.Sin(i / 256f * Mathf.PI * 2f);
        return table;
    }

    public static void Build(GroundSurface kind, Color tint, int seed, out Texture2D albedo, out Texture2D normal)
    {
        float[] height = new float[Size * Size];
        float[] shade = new float[Size * Size];
        Pattern(kind, seed, height, shade);

        Color32[] colors = new Color32[Size * Size];
        Color warm = new Color(Mathf.Min(1f, tint.r * 1.12f), tint.g * 1.02f, tint.b * 0.9f);
        Color cool = new Color(tint.r * 0.88f, tint.g * 0.98f, Mathf.Min(1f, tint.b * 1.1f));
        bool living = kind == GroundSurface.Grass || kind == GroundSurface.Moss;
        Color dry = new Color(Mathf.Min(1f, tint.r * 1.45f + 0.06f), Mathf.Min(1f, tint.g * 1.18f + 0.03f), tint.b * 0.7f);
        Color lush = new Color(tint.r * 0.78f, Mathf.Min(1f, tint.g * 1.08f), tint.b * 0.85f);
        float gloss = kind == GroundSurface.Snow ? 0.45f : kind == GroundSurface.Mud ? 0.5f : kind == GroundSurface.Rock || kind == GroundSurface.Cracked ? 0.18f : 0.1f;
        for (int i = 0; i < colors.Length; i++)
        {
            float u = i % Size / (float)Size, v = i / Size / (float)Size;
            float hue = Fbm(u * 3f, v * 3f, 3, 3, seed + 991) * 0.5f + 0.5f;
            Color c = Color.Lerp(cool, warm, hue);
            if (living)
            {
                float patch = Mathf.SmoothStep(0f, 1f, Fbm(u * 2f, v * 2f, 4, 2, seed + 433) * 0.9f + 0.5f);
                c = Color.Lerp(lush, Color.Lerp(c, dry, 0.75f), patch);
            }
            c *= Mathf.Lerp(0.66f, 1.2f, shade[i]);
            colors[i] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), gloss * Mathf.Lerp(0.7f, 1.2f, shade[i]));
        }
        albedo = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = kind + "Albedo", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
        albedo.SetPixels32(colors);
        albedo.Apply(true, true);

        float strength = kind == GroundSurface.Rock || kind == GroundSurface.Cracked ? 5f : kind == GroundSurface.Snow || kind == GroundSurface.Sand ? 2.2f : 3.2f;
        Color32[] normals = new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float l = height[y * Size + (x + Size - 1) % Size], r = height[y * Size + (x + 1) % Size];
                float d = height[(y + Size - 1) % Size * Size + x], u = height[(y + 1) % Size * Size + x];
                Vector3 n = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                normals[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
        }
        normal = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = kind + "Normal", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
        normal.SetPixels32(normals);
        normal.Apply(true, true);
    }

    public static Texture2D FromPhoto(GroundFlora.SurfaceSet set, GroundSurface kind, Color tint)
    {
        Color32[] source = set.albedo.GetPixels32();
        double r = 0, g = 0, b = 0;
        for (int i = 0; i < source.Length; i++) { r += source[i].r; g += source[i].g; b += source[i].b; }
        float mr = Mathf.Max(1f, (float)(r / source.Length)), mg = Mathf.Max(1f, (float)(g / source.Length)), mb = Mathf.Max(1f, (float)(b / source.Length));
        float ml = mr * 0.3f + mg * 0.59f + mb * 0.11f;
        float gloss = kind == GroundSurface.Snow ? 0.45f : kind == GroundSurface.Mud ? 0.5f : kind == GroundSurface.Rock || kind == GroundSurface.Cracked ? 0.18f : 0.1f;
        Color32[] colors = new Color32[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            Color32 p = source[i];
            float l = (p.r * 0.3f + p.g * 0.59f + p.b * 0.11f) / ml;
            l = Mathf.Max(0f, 1f + (l - 1f) * set.contrast);
            float cr = Mathf.Lerp(l, p.r / mr, set.photoHue);
            float cg = Mathf.Lerp(l, p.g / mg, set.photoHue);
            float cb = Mathf.Lerp(l, p.b / mb, set.photoHue);
            colors[i] = new Color(Mathf.Clamp01(tint.r * cr), Mathf.Clamp01(tint.g * cg), Mathf.Clamp01(tint.b * cb), gloss * Mathf.Clamp(l, 0.5f, 1.4f));
        }
        Texture2D albedo = new Texture2D(set.albedo.width, set.albedo.height, TextureFormat.RGBA32, true) { name = kind + "Photo", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
        albedo.SetPixels32(colors);
        albedo.Apply(true, true);
        return albedo;
    }

    private static void Pattern(GroundSurface kind, int seed, float[] height, float[] shade)
    {
        System.Random rng = new System.Random(seed);
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                int i = y * Size + x;
                float broad = Fbm(u * 4f, v * 4f, 4, 4, seed) * 0.5f + 0.5f;
                float fine = Fbm(u * 32f, v * 32f, 3, 32, seed + 7) * 0.5f + 0.5f;
                float h, s;
                switch (kind)
                {
                    case GroundSurface.Grass:
                    {
                        float clumps = Fbm(u * 12f, v * 12f, 3, 12, seed + 3) * 0.5f + 0.5f;
                        h = clumps * 0.6f + fine * 0.4f;
                        s = 0.45f + clumps * 0.3f + fine * 0.2f + (broad - 0.5f) * 0.25f;
                        break;
                    }
                    case GroundSurface.Moss:
                    {
                        float clumps = Fbm(u * 16f, v * 16f, 4, 16, seed + 3) * 0.5f + 0.5f;
                        h = clumps;
                        s = 0.4f + clumps * 0.45f + fine * 0.15f;
                        break;
                    }
                    case GroundSurface.Rock:
                    {
                        float ridge = 1f - Mathf.Abs(Fbm(u * 6f, v * 6f, 5, 6, seed + 5));
                        float cells = Worley(u, v, 10, seed + 11, out float edge);
                        float strata = Mathf.Sin((v + Fbm(u * 3f, v * 3f, 3, 3, seed + 13) * 0.15f) * Mathf.PI * 2f * 14f) * 0.5f + 0.5f;
                        h = ridge * 0.55f + cells * 0.2f + strata * 0.15f + fine * 0.1f - (1f - Mathf.Clamp01(edge * 9f)) * 0.25f;
                        s = 0.35f + ridge * 0.35f + strata * 0.12f + fine * 0.18f - (1f - Mathf.Clamp01(edge * 9f)) * 0.3f;
                        break;
                    }
                    case GroundSurface.Snow:
                    {
                        float drift = Fbm(u * 5f, v * 5f, 4, 5, seed + 17) * 0.5f + 0.5f;
                        h = drift * 0.8f + fine * 0.2f;
                        s = 0.78f + drift * 0.18f + fine * 0.06f;
                        break;
                    }
                    case GroundSurface.Sand:
                    {
                        float warp = Fbm(u * 3f, v * 3f, 3, 3, seed + 19);
                        float ripple = Mathf.Sin((u * 0.8f + v * 0.6f + warp * 0.12f) * Mathf.PI * 2f * 24f) * 0.5f + 0.5f;
                        h = ripple * 0.6f + fine * 0.4f;
                        s = 0.6f + ripple * 0.18f + fine * 0.12f + (broad - 0.5f) * 0.2f;
                        break;
                    }
                    case GroundSurface.Ash:
                    {
                        float flakes = Fbm(u * 24f, v * 24f, 3, 24, seed + 23) * 0.5f + 0.5f;
                        h = flakes * 0.5f + broad * 0.5f;
                        s = 0.35f + flakes * 0.3f + broad * 0.25f;
                        break;
                    }
                    case GroundSurface.Mud:
                    {
                        float puddle = Fbm(u * 6f, v * 6f, 4, 6, seed + 29) * 0.5f + 0.5f;
                        h = puddle * 0.7f + fine * 0.3f;
                        s = 0.35f + puddle * 0.35f + fine * 0.15f;
                        break;
                    }
                    case GroundSurface.Cracked:
                    {
                        float cells = Worley(u, v, 14, seed + 31, out float edge);
                        float crack = Mathf.Clamp01(edge * 22f);
                        h = crack * 0.45f + cells * 0.1f + fine * 0.3f + broad * 0.15f;
                        s = 0.5f + crack * 0.3f + fine * 0.15f + (broad - 0.5f) * 0.25f;
                        break;
                    }
                    default:
                    {
                        float pebbles = Worley(u, v, kind == GroundSurface.Gravel ? 48 : 22, seed + 37, out float edge);
                        float stone = 1f - Mathf.Clamp01(pebbles * 2.2f);
                        h = stone * 0.6f + fine * 0.25f + broad * 0.15f;
                        s = 0.4f + stone * (kind == GroundSurface.Gravel ? 0.35f : 0.2f) + fine * 0.2f + (broad - 0.5f) * 0.2f;
                        break;
                    }
                }
                height[i] = h;
                shade[i] = Mathf.Clamp01(s);
            }
        }
        if (kind == GroundSurface.Grass || kind == GroundSurface.Moss) Blades(rng, height, shade, kind == GroundSurface.Grass ? 26000 : 12000);
    }

    private static void Blades(System.Random rng, float[] height, float[] shade, int count)
    {
        for (int b = 0; b < count; b++)
        {
            int x = rng.Next(Size), y = rng.Next(Size);
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            int length = 3 + rng.Next(7);
            float tone = (float)rng.NextDouble() < 0.5f ? 0.16f : -0.14f;
            for (int s = 0; s < length; s++)
            {
                int px = (x + Mathf.RoundToInt(Mathf.Cos(angle) * s) + Size) % Size;
                int py = (y + Mathf.RoundToInt(Mathf.Sin(angle) * s) + Size) % Size;
                int i = py * Size + px;
                shade[i] = Mathf.Clamp01(shade[i] + tone * (1f - s / (float)length));
                height[i] += 0.08f;
            }
        }
    }

    public static float Noise(float x, float y, int period, int seed)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        float u = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
        float v = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
        float a = Grad(x0, y0, period, seed, fx, fy);
        float b = Grad(x0 + 1, y0, period, seed, fx - 1f, fy);
        float c = Grad(x0, y0 + 1, period, seed, fx, fy - 1f);
        float d = Grad(x0 + 1, y0 + 1, period, seed, fx - 1f, fy - 1f);
        return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v) * 1.4f;
    }

    private static float Grad(int ix, int iy, int period, int seed, float dx, float dy)
    {
        ix = ((ix % period) + period) % period;
        iy = ((iy % period) + period) % period;
        int k = (int)(Hash(ix, iy, seed) * 255.99f);
        return dx * Cosines[k] + dy * Sines[k];
    }

    public static float Fbm(float x, float y, int octaves, int period, int seed)
    {
        float total = 0f, amplitude = 0.5f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            total += Noise(x, y, period, seed + o * 131) * amplitude;
            norm += amplitude;
            x *= 2f;
            y *= 2f;
            period *= 2;
            amplitude *= 0.5f;
        }
        return total / norm;
    }

    private static float Worley(float u, float v, int cells, int seed, out float edge)
    {
        float gx = u * cells, gy = v * cells;
        int cx = Mathf.FloorToInt(gx), cy = Mathf.FloorToInt(gy);
        float best = 9f, second = 9f;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int ix = cx + dx, iy = cy + dy;
                int wx = ((ix % cells) + cells) % cells, wy = ((iy % cells) + cells) % cells;
                float px = ix + Hash(wx, wy, seed), py = iy + Hash(wx, wy, seed + 1);
                float d = Mathf.Sqrt((gx - px) * (gx - px) + (gy - py) * (gy - py));
                if (d < best)
                {
                    second = best;
                    best = d;
                }
                else if (d < second) second = d;
            }
        }
        edge = second - best;
        return best;
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    public static Texture2D GrassBlades(int seed)
    {
        const int w = 128, h = 128;
        Color32[] pixels = new Color32[w * h];
        System.Random rng = new System.Random(seed);
        for (int b = 0; b < 26; b++)
        {
            float baseX = 6f + (float)rng.NextDouble() * (w - 12f);
            float lean = ((float)rng.NextDouble() - 0.5f) * 30f;
            float tall = h * (0.55f + (float)rng.NextDouble() * 0.45f);
            float width = 2f + (float)rng.NextDouble() * 2.5f;
            byte tone = (byte)(180 + rng.Next(75));
            for (int y = 0; y < tall; y++)
            {
                float t = y / tall;
                float cx = baseX + lean * t * t;
                float half = width * (1f - t);
                for (int x = Mathf.FloorToInt(cx - half - 1); x <= Mathf.CeilToInt(cx + half + 1); x++)
                {
                    if (x < 0 || x >= w) continue;
                    float coverage = Mathf.Clamp01(half + 0.5f - Mathf.Abs(x - cx));
                    if (coverage <= 0f) continue;
                    int i = y * w + x;
                    byte shade = (byte)(tone * (0.55f + 0.45f * t));
                    byte alpha = (byte)Mathf.Max(pixels[i].a, coverage * 255f);
                    pixels[i] = new Color32(shade, shade, shade, alpha);
                }
            }
        }
        Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "GrassBlades", wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        return texture;
    }
}
