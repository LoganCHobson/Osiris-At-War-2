using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[System.Serializable]
public class ArmyDesign
{
    [System.Serializable]
    public class Entry
    {
        public string regiment;
        public int count;
    }

    public string name = "New Army";
    public List<Entry> entries = new List<Entry>();

    public int Count(RegimentType type)
    {
        Entry entry = type != null ? entries.Find(e => e.regiment == type.name) : null;
        return entry != null ? entry.count : 0;
    }

    public void SetCount(RegimentType type, int count)
    {
        if (type == null) return;
        Entry entry = entries.Find(e => e.regiment == type.name);
        if (count <= 0)
        {
            if (entry != null) entries.Remove(entry);
            return;
        }
        if (entry == null) entries.Add(entry = new Entry { regiment = type.name });
        entry.count = count;
    }

    public IEnumerable<(RegimentType type, int count)> Regiments()
    {
        foreach (Entry entry in entries)
        {
            RegimentType type = GroundRoster.Find(entry.regiment);
            if (type != null && entry.count > 0) yield return (type, entry.count);
        }
    }

    public int RegimentCount => Regiments().Sum(r => r.count);
    public int Cost => Regiments().Sum(r => r.type.cost * r.count);
    public float Power => Regiments().Sum(r => r.type.power * r.count);

    public ArmyDesign Clone() => new ArmyDesign { name = name, entries = entries.Select(e => new Entry { regiment = e.regiment, count = e.count }).ToList() };
}

public static class ArmyDesigns
{
    [System.Serializable]
    private class Store
    {
        public List<ArmyDesign> designs = new List<ArmyDesign>();
    }

    private static string Key(Faction faction) => $"osiris.armyDesigns.{SaveRegistry.Id(faction)}";

    public static List<ArmyDesign> Load(Faction faction)
    {
        if (faction == null) return new List<ArmyDesign>();
        string json = PlayerPrefs.GetString(Key(faction), "");
        Store store = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<Store>(json);
        return store != null ? store.designs : new List<ArmyDesign>();
    }

    public static void Save(Faction faction, List<ArmyDesign> designs)
    {
        if (faction == null) return;
        PlayerPrefs.SetString(Key(faction), JsonUtility.ToJson(new Store { designs = designs }));
        PlayerPrefs.Save();
    }
}

public static class ArmyOrders
{
    public struct Result
    {
        public int queued;
        public int requested;
        public string stoppedBecause;
    }

    public static List<Planet> TrainingWorlds(Faction faction) =>
        Planet.All.Where(p => p != null && p.owner == faction && GroundWar.CanTrainAt(p)).OrderBy(p => p.planetName).ToList();

    public static float QueueTime(Planet world) => world.regimentQueue.Sum(o => o.remainingTime);

    public static Result Order(Faction faction, ArmyDesign design, Planet destination, IList<Planet> worlds = null)
    {
        Result result = new Result();
        List<Planet> candidates = (worlds ?? TrainingWorlds(faction)).Where(p => p != null && p.owner == faction).ToList();
        Dictionary<Planet, float> load = candidates.ToDictionary(p => p, QueueTime);
        List<RegimentType> regiments = new List<RegimentType>();
        foreach ((RegimentType type, int count) in design.Regiments())
        {
            for (int i = 0; i < count; i++) regiments.Add(type);
        }
        regiments.Sort((a, b) => b.buildTime.CompareTo(a.buildTime));
        result.requested = regiments.Count;

        foreach (RegimentType type in regiments)
        {
            Planet world = candidates.Where(p => GroundWar.CanTrain(p, type)).OrderBy(p => load[p]).FirstOrDefault();
            if (world == null)
            {
                result.stoppedBecause = $"{type.DisplayName} needs a {GroundBuildings.Name(GroundBuildings.TrainedAt(type))}";
                continue;
            }
            if (!GroundWar.Train(world, type, out string reason))
            {
                result.stoppedBecause = reason;
                if (reason == "Not enough credits.") break;
                continue;
            }
            RegimentOrder order = world.regimentQueue[world.regimentQueue.Count - 1];
            if (destination != null && destination != world) order.deliverTo = destination.planetName;
            load[world] += order.remainingTime;
            result.queued++;
        }
        return result;
    }
}
