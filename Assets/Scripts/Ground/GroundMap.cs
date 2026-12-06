using System;
using System.Collections.Generic;
using UnityEngine;

public enum GroundPropKind { Rock, Boulders, Spire, Ruin, Wreck, Tree, Crystal }

public enum GroundRelief { Rolling, Mesas, Dunes, Alpine, Craters, Wetlands }

public enum ObjectiveKind { Headquarters, Barracks, LandingPad, Crane, Factory, Gun, Camp, Airfield }

[Serializable]
public class GroundPalette
{
    public Color soilLow = new Color(0.2f, 0.35f, 0.12f);
    public Color soilMid = new Color(0.35f, 0.42f, 0.2f);
    public Color soilHigh = new Color(0.45f, 0.38f, 0.3f);
    public Color peaks = new Color(0.9f, 0.9f, 0.92f);
    public Color water = new Color(0.06f, 0.25f, 0.45f);
    public Color lava = new Color(1f, 0.35f, 0.05f);
    public Color ice = new Color(0.9f, 0.95f, 1f);
    public Color sky = new Color(0.35f, 0.6f, 1f);
    public Color horizon = new Color(0.7f, 0.8f, 0.95f);
    public Color fog = new Color(0.6f, 0.7f, 0.85f);
    public Color clouds = new Color(1f, 1f, 1f, 0.9f);
    [Range(0f, 1f)] public float cloudCover = 0.45f;
    [Range(0f, 0.05f)] public float fogDensity = 0.006f;
    public bool hasWater;
    public bool hasLava;
    [Range(0f, 1f)] public float frost;
    public Color propTint = new Color(0.4f, 0.38f, 0.35f);
}

[Serializable]
public struct GroundProp
{
    public Vector2 position;
    public float rotation;
    public float size;
    public GroundPropKind kind;
    public bool Heavy => size >= 3.2f;
}

[Serializable]
public struct GroundObjective
{
    public Vector2 position;
    public float rotation;
    public ObjectiveKind kind;
}

[Serializable]
public class RegionMap
{
    public int index;
    public int seed;
    public float size = 480f;
    public float apron = 220f;
    public float heightScale = 22f;
    public float rimHeight = 70f;
    public float mountains = 0.5f;
    public float roughness = 0.5f;
    public GroundRelief relief;
    public bool liquid;
    public float liquidLevel;
    public byte[] propData;
    [NonSerialized] public List<GroundProp> props;
    public List<Vector2> strategicPoints = new List<Vector2>();
    public List<GroundObjective> objectives = new List<GroundObjective>();
    public Vector2 attackerZone;
    public Vector2 defenderZone;
    public float zoneRadius = 22f;

    [NonSerialized] private float[] field;
    [NonSerialized] private int fieldRes;

    public float Half => size * 0.5f;
    public float Extent => size + apron * 2f;
    public float Floor => -24f;
    public float Ceiling => heightScale * 2.2f + rimHeight * 1.6f + 20f;

    private const int PropBytes = 7;
    private const float MaxPropSize = 8f;

    public List<GroundProp> Props
    {
        get
        {
            if (props != null) return props;
            props = new List<GroundProp>();
            if (propData == null) return props;
            for (int i = 0; i + PropBytes <= propData.Length; i += PropBytes)
            {
                float x = (propData[i] | (propData[i + 1] << 8)) / 65535f * size - Half;
                float z = (propData[i + 2] | (propData[i + 3] << 8)) / 65535f * size - Half;
                props.Add(new GroundProp
                {
                    position = new Vector2(x, z),
                    rotation = propData[i + 4] / 255f * 360f,
                    size = propData[i + 5] / 255f * MaxPropSize,
                    kind = (GroundPropKind)propData[i + 6]
                });
            }
            return props;
        }
    }

    public void PackProps()
    {
        List<GroundProp> list = props ?? new List<GroundProp>();
        propData = new byte[list.Count * PropBytes];
        for (int p = 0; p < list.Count; p++)
        {
            int i = p * PropBytes;
            ushort x = (ushort)Mathf.RoundToInt(Mathf.Clamp01((list[p].position.x + Half) / size) * 65535f);
            ushort z = (ushort)Mathf.RoundToInt(Mathf.Clamp01((list[p].position.y + Half) / size) * 65535f);
            propData[i] = (byte)(x & 0xFF);
            propData[i + 1] = (byte)(x >> 8);
            propData[i + 2] = (byte)(z & 0xFF);
            propData[i + 3] = (byte)(z >> 8);
            propData[i + 4] = (byte)Mathf.RoundToInt(Mathf.Repeat(list[p].rotation, 360f) / 360f * 255f);
            propData[i + 5] = (byte)Mathf.RoundToInt(Mathf.Clamp01(list[p].size / MaxPropSize) * 255f);
            propData[i + 6] = (byte)list[p].kind;
        }
    }

    public int FieldResolution => fieldRes;

    public float[] Field(int resolution)
    {
        if (field == null || fieldRes < resolution)
        {
            field = GroundHeightField.Build(this, resolution);
            fieldRes = resolution;
        }
        return field;
    }

    public void ResetField()
    {
        field = null;
        fieldRes = 0;
    }

    public float FieldSample(int x, int z)
    {
        float[] data = Field(129);
        x = Mathf.Clamp(x, 0, fieldRes - 1);
        z = Mathf.Clamp(z, 0, fieldRes - 1);
        return data[z * fieldRes + x];
    }

    public float Height(float worldX, float worldZ)
    {
        float[] data = Field(129);
        float extent = Extent;
        float gx = Mathf.Clamp01((worldX + extent * 0.5f) / extent) * (fieldRes - 1);
        float gz = Mathf.Clamp01((worldZ + extent * 0.5f) / extent) * (fieldRes - 1);
        int x0 = Mathf.Min(Mathf.FloorToInt(gx), fieldRes - 2), z0 = Mathf.Min(Mathf.FloorToInt(gz), fieldRes - 2);
        float tx = gx - x0, tz = gz - z0;
        int i = z0 * fieldRes + x0;
        float a = Mathf.Lerp(data[i], data[i + 1], tx);
        float b = Mathf.Lerp(data[i + fieldRes], data[i + fieldRes + 1], tx);
        return Mathf.Lerp(a, b, tz);
    }

    public Vector3 World(Vector2 flat) => new Vector3(flat.x, Height(flat.x, flat.y), flat.y);

    public bool Submerged(float worldX, float worldZ) => liquid && Height(worldX, worldZ) < liquidLevel;
}

public class GroundMap : ScriptableObject
{
    public const string ResourceFolder = "Ground/Maps";

    public string planetName;
    public PlanetArchetype archetype;
    public GroundPalette palette = new GroundPalette();
    public List<RegionMap> regions = new List<RegionMap>();

    public RegionMap Region(int index) => regions.Find(r => r.index == index) ?? (regions.Count > 0 ? regions[Mathf.Abs(index) % regions.Count] : null);

    public static string Key(Planet planet) => Key(planet != null ? planet.planetName : null);

    public static string Key(string planetName)
    {
        if (string.IsNullOrEmpty(planetName)) return "Unnamed";
        char[] chars = planetName.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '-' && chars[i] != '_') chars[i] = '_';
        return new string(chars);
    }

    public static GroundMap For(Planet planet)
    {
        if (planet == null) return null;
        GroundMap baked = Resources.Load<GroundMap>(ResourceFolder + "/" + Key(planet));
        return baked != null ? baked : GroundMapGenerator.Generate(planet);
    }
}
