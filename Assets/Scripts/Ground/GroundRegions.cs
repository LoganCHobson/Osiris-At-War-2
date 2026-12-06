using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class GroundRegions
{
    private const int AdjacencySamples = 4000;
    private const float AdjacencyGap = 0.03f;

    private class Layout
    {
        public int count;
        public Vector3[] centers;
        public List<int>[] neighbours;
    }

    private static readonly Dictionary<Planet, Layout> layouts = new Dictionary<Planet, Layout>();

    public static Vector3[] Centers(Planet planet) => Get(planet)?.centers ?? new Vector3[0];

    public static IReadOnlyList<int> Neighbours(Planet planet, int region)
    {
        Layout layout = Get(planet);
        return layout != null && region >= 0 && region < layout.count ? layout.neighbours[region] : (IReadOnlyList<int>)System.Array.Empty<int>();
    }

    public static bool Borders(Planet planet, int a, int b) => Neighbours(planet, a).Contains(b);

    public static List<(int from, int to)> SupplyChain(Planet planet, Faction owner)
    {
        List<(int, int)> edges = new List<(int, int)>();
        if (planet == null || owner == null) return edges;
        List<Sector> sectors = planet.Sectors;
        bool[] reached = new bool[sectors.Count];
        Queue<int> open = new Queue<int>();
        for (int i = 0; i < sectors.Count; i++)
        {
            if (sectors[i].owner != owner || !GroundCampaign.IsCity(sectors[i])) continue;
            reached[i] = true;
            open.Enqueue(i);
        }
        while (open.Count > 0)
        {
            int at = open.Dequeue();
            foreach (int next in Neighbours(planet, at))
            {
                if (next >= sectors.Count || reached[next] || sectors[next].owner != owner) continue;
                reached[next] = true;
                edges.Add((at, next));
                open.Enqueue(next);
            }
        }
        return edges;
    }

    public static bool Connected(Planet planet, Sector sector)
    {
        if (planet == null || sector == null || sector.owner == null) return false;
        if (GroundCampaign.IsCity(sector)) return true;
        int start = planet.Sectors.IndexOf(sector);
        if (start < 0) return false;
        bool[] seen = new bool[planet.Sectors.Count];
        Stack<int> open = new Stack<int>();
        open.Push(start);
        seen[start] = true;
        while (open.Count > 0)
        {
            int at = open.Pop();
            foreach (int next in Neighbours(planet, at))
            {
                if (next >= seen.Length || seen[next]) continue;
                Sector other = planet.Sectors[next];
                if (other.owner != sector.owner) continue;
                if (GroundCampaign.IsCity(other)) return true;
                seen[next] = true;
                open.Push(next);
            }
        }
        return false;
    }

    private static Layout Get(Planet planet)
    {
        if (planet == null) return null;
        int count = planet.Sectors.Count;
        if (count == 0) return null;
        if (layouts.TryGetValue(planet, out Layout layout) && layout.count == count) return layout;
        layout = Build(planet, count);
        layouts[planet] = layout;
        return layout;
    }

    private static Layout Build(Planet planet, int count)
    {
        System.Random random = new System.Random(planet.planetName.GetHashCode());
        Quaternion spin = Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, 0f);
        Vector3[] points = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            float y = 1f - (i + 0.5f) / count * 2f;
            float r = Mathf.Sqrt(1f - y * y);
            float a = i * Mathf.PI * (3f - Mathf.Sqrt(5f));
            Vector3 jitter = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 0.35f;
            points[i] = (spin * new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r) + jitter).normalized;
        }
        int capital = Mathf.Max(0, planet.Sectors.FindIndex(s => s.capital));
        Quaternion face = Quaternion.FromToRotation(points[capital], Quaternion.Euler(-18f, 0f, 0f) * Vector3.back);
        Layout layout = new Layout
        {
            count = count,
            centers = points.Select(p => face * p).ToArray(),
            neighbours = new List<int>[count]
        };
        for (int i = 0; i < count; i++) layout.neighbours[i] = new List<int>();

        for (int s = 0; s < AdjacencySamples; s++)
        {
            float y = 1f - (s + 0.5f) / AdjacencySamples * 2f;
            float r = Mathf.Sqrt(1f - y * y);
            float a = s * Mathf.PI * (3f - Mathf.Sqrt(5f));
            Nearest(layout.centers, new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), out int first, out int second, out float gap);
            if (first != second && gap < AdjacencyGap) Link(layout, first, second);
        }
        for (int i = 0; i < count; i++)
        {
            if (count < 2 || layout.neighbours[i].Count > 0) continue;
            int closest = Enumerable.Range(0, count).Where(j => j != i).OrderByDescending(j => Vector3.Dot(layout.centers[i], layout.centers[j])).First();
            Link(layout, i, closest);
        }
        return layout;
    }

    private static void Link(Layout layout, int a, int b)
    {
        if (!layout.neighbours[a].Contains(b)) layout.neighbours[a].Add(b);
        if (!layout.neighbours[b].Contains(a)) layout.neighbours[b].Add(a);
    }

    public static void Nearest(Vector3[] centers, Vector3 v, out int first, out int second, out float gap)
    {
        float warp = Fbm(v * 3.1f + new Vector3(7.3f, 1.1f, 4.2f), 3) * 0.32f;
        first = 0;
        second = 0;
        float best = float.MaxValue, runner = float.MaxValue;
        for (int r = 0; r < centers.Length; r++)
        {
            float d = Mathf.Acos(Mathf.Clamp(Vector3.Dot(v, centers[r]), -1f, 1f)) + warp * Mathf.Sin(r * 2.39f + 0.7f);
            if (d < best) { runner = best; second = first; best = d; first = r; }
            else if (d < runner) { runner = d; second = r; }
        }
        gap = centers.Length > 1 ? runner - best : 10f;
    }

    public static float Fbm(Vector3 p, int octaves)
    {
        float sum = 0f, amplitude = 0.5f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amplitude * Noise(p);
            p = p * 2.03f + new Vector3(1.7f, 9.2f, 3.4f);
            amplitude *= 0.5f;
        }
        return sum * 1.6f;
    }

    private static float Noise(Vector3 p)
    {
        Vector3Int i = new Vector3Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), Mathf.FloorToInt(p.z));
        Vector3 f = p - i;
        Vector3 u = new Vector3(f.x * f.x * (3f - 2f * f.x), f.y * f.y * (3f - 2f * f.y), f.z * f.z * (3f - 2f * f.z));
        float Corner(int x, int y, int z)
        {
            int h = (i.x + x) * 374761393 + (i.y + y) * 668265263 + (i.z + z) * 1274126177;
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xffff) / 32767.5f - 1f;
        }
        float x00 = Mathf.Lerp(Corner(0, 0, 0), Corner(1, 0, 0), u.x);
        float x10 = Mathf.Lerp(Corner(0, 1, 0), Corner(1, 1, 0), u.x);
        float x01 = Mathf.Lerp(Corner(0, 0, 1), Corner(1, 0, 1), u.x);
        float x11 = Mathf.Lerp(Corner(0, 1, 1), Corner(1, 1, 1), u.x);
        return Mathf.Lerp(Mathf.Lerp(x00, x10, u.y), Mathf.Lerp(x01, x11, u.y), u.z);
    }
}
