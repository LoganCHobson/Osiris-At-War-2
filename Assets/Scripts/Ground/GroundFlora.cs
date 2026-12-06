using System;
using UnityEngine;

[CreateAssetMenu(fileName = "Flora", menuName = "Osiris/Ground Flora")]
public class GroundFlora : ScriptableObject
{
    [Serializable]
    public class Biome
    {
        public string name;
        public PlanetArchetype[] archetypes = new PlanetArchetype[0];
        public GameObject[] trees = new GameObject[0];
        public GameObject[] shrubs = new GameObject[0];
        [Range(0f, 1f)] public float forest = 0.5f;
        [Range(0f, 1f)] public float grass = 0.5f;
        public GroundSurface baseSurface = GroundSurface.Grass;
        public GroundSurface patchSurface = GroundSurface.Dirt;
        public GroundSurface highSurface = GroundSurface.Snow;
        public Color leaves = new Color(0.25f, 0.42f, 0.14f);
        [Range(0f, 1f)] public float leavesFromSoil = 0.45f;
        public Color bark = new Color(0.28f, 0.2f, 0.14f);
    }

    [Serializable]
    public class SurfaceSet
    {
        public GroundSurface surface;
        public Texture2D albedo;
        public Texture2D normal;
        public float tile = 8f;
        [Range(0f, 1f)] public float photoHue = 0.3f;
        [Range(0f, 1.5f)] public float contrast = 1f;
    }

    public Biome[] biomes = new Biome[0];
    public SurfaceSet[] surfaces = new SurfaceSet[0];
    public GameObject[] pebbles = new GameObject[0];
    public Material terrainMaterial;

    public static GroundFlora Load() => Resources.Load<GroundFlora>("Ground/Flora");

    public SurfaceSet Surface(GroundSurface surface)
    {
        foreach (SurfaceSet set in surfaces)
            if (set != null && set.surface == surface && set.albedo != null && set.albedo.isReadable) return set;
        return null;
    }

    public Biome For(PlanetArchetype archetype)
    {
        foreach (Biome biome in biomes)
            if (Array.IndexOf(biome.archetypes, archetype) >= 0) return biome;
        return biomes.Length > 0 ? biomes[0] : new Biome();
    }
}
