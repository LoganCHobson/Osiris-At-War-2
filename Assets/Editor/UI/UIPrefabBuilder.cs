using UnityEditor;

public static partial class UIPrefabBuilder
{
    [MenuItem("Osiris/UI/Build All UI Prefabs")]
    public static void BuildAll()
    {
        BuildCommon();
        BuildMenus();
        BuildMainMenuScreens();
        BuildMap();
        BuildMapMarkers();
        BuildBattle();
        AssetDatabase.SaveAssets();
    }

    public static void RunBatch() => BuildAll();
}
