using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "GroundRoster", menuName = "Osiris/Ground Roster")]
public class GroundRoster : ScriptableObject
{
    public const string ResourcePath = "Ground/GroundRoster";

    public List<RegimentType> regiments = new List<RegimentType>();
    public Ship humanTransport;
    public Ship avantiTransport;
    public RegimentType partisans;
    public RegimentType beasts;
    public RegimentType humanCivilians;

    private static GroundRoster instance;

    public static GroundRoster Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<GroundRoster>(ResourcePath);
            return instance;
        }
    }

    public static IEnumerable<RegimentType> All
    {
        get
        {
            if (Instance == null) yield break;
            foreach (RegimentType type in Instance.regiments)
            {
                if (type != null) yield return type;
            }
        }
    }

    public static List<RegimentType> Trainable(Faction faction)
    {
        List<RegimentType> list = new List<RegimentType>();
        if (faction == null) return list;
        bool avanti = faction.IsAvanti;
        foreach (RegimentType type in All)
        {
            if (!type.militia && type.trainable && type.avanti == avanti && Eras.Unlocked(type)) list.Add(type);
        }
        return list;
    }

    public static RegimentType Militia(Faction faction)
    {
        bool avanti = faction != null && faction.IsAvanti;
        RegimentType fallback = null;
        foreach (RegimentType type in All)
        {
            if (!type.militia) continue;
            if (type.avanti == avanti) return type;
            fallback ??= type;
        }
        return fallback;
    }

    public static RegimentType Partisans => Instance != null ? Instance.partisans : null;
    public static RegimentType Beasts => Instance != null ? Instance.beasts : null;
    public static RegimentType Civilians => Instance != null ? Instance.humanCivilians : null;

    public static RegimentType Commander(bool avanti)
    {
        foreach (RegimentType type in All)
        {
            if (type.commander && type.avanti == avanti) return type;
        }
        return null;
    }

    public static Ship Transport(Faction faction)
    {
        if (Instance == null || faction == null) return null;
        return faction.IsAvanti ? Instance.avantiTransport : Instance.humanTransport;
    }

    public static IEnumerable<Ship> Transports
    {
        get
        {
            if (Instance == null) yield break;
            if (Instance.humanTransport != null) yield return Instance.humanTransport;
            if (Instance.avantiTransport != null) yield return Instance.avantiTransport;
        }
    }

    public static RegimentType Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (RegimentType type in All)
        {
            if (type.name == id) return type;
        }
        if (Instance != null)
        {
            foreach (RegimentType type in new[] { Instance.partisans, Instance.beasts, Instance.humanCivilians })
                if (type != null && type.name == id) return type;
        }
        return null;
    }
}
