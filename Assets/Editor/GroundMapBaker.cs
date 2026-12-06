using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class GroundMapBaker
{
    private const string Folder = "Assets/Resources/Ground/Maps";
    private const string GalacticScene = "Assets/Scenes/GalacticMap.unity";

    [MenuItem("Osiris/Ground War/Generate Ground Maps")]
    public static void BakeAll()
    {
        Scene opened = default;
        List<Planet> planets = Object.FindObjectsByType<Planet>(FindObjectsInactive.Include, FindObjectsSortMode.None).ToList();
        if (planets.Count == 0)
        {
            opened = EditorSceneManager.OpenScene(GalacticScene, OpenSceneMode.Additive);
            planets = opened.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Planet>(true)).ToList();
        }

        int baked = 0, removed = 0;
        HashSet<string> keep = new HashSet<string>();
        try
        {
            for (int i = 0; i < planets.Count; i++)
            {
                Planet planet = planets[i];
                EditorUtility.DisplayProgressBar("Ground maps", planet.planetName, i / (float)Mathf.Max(1, planets.Count));
                if (!planet.GroundBattlesEnabled) continue;
                Bake(planet);
                keep.Add(GroundMap.Key(planet));
                baked++;
            }
            removed = RemoveStale(keep);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (opened.IsValid()) EditorSceneManager.CloseScene(opened, true);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[GroundMapBaker] Baked {baked} ground maps, removed {removed} stale.");
    }

    [MenuItem("CONTEXT/Planet/Regenerate Ground Maps")]
    private static void BakeFromInspector(MenuCommand command)
    {
        Planet planet = command.context as Planet;
        if (planet == null) return;
        if (!planet.GroundBattlesEnabled)
        {
            Debug.LogWarning($"[GroundMapBaker] {planet.planetName} has no ground battles.");
            return;
        }
        Bake(planet);
        AssetDatabase.SaveAssets();
        Debug.Log($"[GroundMapBaker] Baked ground maps for {planet.planetName}.");
    }

    public static GroundMap Bake(Planet planet)
    {
        EnsureFolder();
        string path = $"{Folder}/{GroundMap.Key(planet)}.asset";
        GroundMap map = AssetDatabase.LoadAssetAtPath<GroundMap>(path);
        bool created = map == null;
        if (created) map = ScriptableObject.CreateInstance<GroundMap>();
        GroundMapGenerator.Fill(map, planet.planetName, planet.Appearance);
        if (created) AssetDatabase.CreateAsset(map, path);
        else EditorUtility.SetDirty(map);
        return map;
    }

    private static int RemoveStale(HashSet<string> keep)
    {
        int removed = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:GroundMap", new[] { Folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (keep.Contains(Path.GetFileNameWithoutExtension(path))) continue;
            AssetDatabase.DeleteAsset(path);
            removed++;
        }
        return removed;
    }

    private static void EnsureFolder()
    {
        if (AssetDatabase.IsValidFolder(Folder)) return;
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder("Assets/Resources/Ground")) AssetDatabase.CreateFolder("Assets/Resources", "Ground");
        AssetDatabase.CreateFolder("Assets/Resources/Ground", "Maps");
    }
}
