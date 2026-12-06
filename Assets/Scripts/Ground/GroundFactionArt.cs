using UnityEngine;

[CreateAssetMenu(fileName = "FactionArt", menuName = "Osiris/Ground Faction Art")]
public class GroundFactionArt : ScriptableObject
{
    public ObjectiveStructure[] avantiObjectives = new ObjectiveStructure[0];
    public GameObject avantiBunker;

    private static GroundFactionArt cached;

    public static GroundFactionArt Load()
    {
        if (cached == null) cached = Resources.Load<GroundFactionArt>("Ground/FactionArt");
        return cached;
    }

    public static readonly Color AvantiPaint = new Color(0.2f, 0.5f, 0.92f);
    public static readonly Color TitanPaint = new Color(0.6f, 0.61f, 0.63f);

    public static Color Paint(Faction faction, Color fallback, bool infantry)
    {
        if (infantry || faction == null) return fallback;
        return faction.IsAvanti ? AvantiPaint : TitanPaint;
    }

    public ObjectiveStructure Objective(int index) => avantiObjectives != null && index >= 0 && index < avantiObjectives.Length ? avantiObjectives[index] : null;
}
