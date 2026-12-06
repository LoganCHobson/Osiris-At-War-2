using UnityEngine;

public static class UIPrefabs
{
    public static T Spawn<T>(string name, Transform parent = null) where T : Component
    {
        T prefab = Load<T>("UI/" + name);
        if (prefab == null) return null;
        UIKit.EnsureEventSystem();
        return Object.Instantiate(prefab, parent, false);
    }

    public static T SpawnWorld<T>(string name, Transform parent = null) where T : Component
    {
        T prefab = Load<T>("MapMarkers/" + name);
        return prefab != null ? Object.Instantiate(prefab, parent, false) : null;
    }

    public static T Load<T>(string path) where T : Component
    {
        T prefab = Resources.Load<T>(path);
        if (prefab == null) Debug.LogError($"Prefab missing: Resources/{path}");
        return prefab;
    }

    public static void SpawnEventSystem()
    {
        GameObject prefab = Resources.Load<GameObject>("UI/EventSystem");
        if (prefab != null) Object.Instantiate(prefab).name = "EventSystem";
    }
}
