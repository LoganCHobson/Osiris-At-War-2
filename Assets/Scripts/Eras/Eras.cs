using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Eras
{
    public const string DataPath = "Eras/Eras";
    public const float CheckInterval = 2f;

    [Serializable]
    public class Flashpoint
    {
        public string id;
        public string title;
        public string kind;
        public string faction = "player";
        public string planet;
        public string hero;
        public int count;
        public float minutes;
    }

    [Serializable]
    public class Era
    {
        public string name;
        public float advanceAfterMinutes = 120f;
        public bool requireAll;
        public string storyCard;
        public List<Flashpoint> flashpoints = new List<Flashpoint>();
    }

    [Serializable]
    private class EraFile
    {
        public List<Era> eras = new List<Era>();
    }

    [Serializable]
    public class State
    {
        public int index;
        public float startedAt;
        public List<string> completed = new List<string>();
    }

    public static int Index { get; private set; }
    public static float StartedAt { get; private set; }
    public static bool IntroPlayed { get; set; }
    public static event Action<int> Advanced;
    public static Action<string> PlayStory;

    private static readonly HashSet<string> completed = new HashSet<string>();
    private static List<Era> table;

    public static IReadOnlyList<Era> Table => table ??= Load();

    public static Era Current => Index >= 0 && Index < Table.Count ? Table[Index] : null;

    public static string Name(int index) => index >= 0 && index < Table.Count && !string.IsNullOrEmpty(Table[index].name) ? Table[index].name : $"Era {index}";

    public static bool Unlocked(int eraFrom) => eraFrom <= Index;

    public static bool Unlocked(Ship ship) => ship != null && Unlocked(ship.eraFrom);

    public static bool Unlocked(RegimentType type) => type != null && Unlocked(type.eraFrom);

    public static bool Unlocked(HeroDefinition hero) => hero != null && Unlocked(hero.era);

    public static float Now => AIDirector.Instance != null ? AIDirector.Instance.GalacticTime : 0f;

    public static float Elapsed => Mathf.Max(0f, Now - StartedAt);

    public static bool IsDone(Flashpoint flashpoint) => flashpoint != null && completed.Contains(Key(flashpoint));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Index = 0;
        StartedAt = 0f;
        IntroPlayed = false;
        completed.Clear();
        table = null;
        Advanced = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "GalacticMap" || UnityEngine.Object.FindFirstObjectByType<EraWatch>() != null) return;
        new GameObject("EraWatch").AddComponent<EraWatch>();
    }

    public static List<Era> Parse(string json)
    {
        EraFile file = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<EraFile>(json);
        return file?.eras ?? new List<Era>();
    }

    private static List<Era> Load()
    {
        TextAsset asset = Resources.Load<TextAsset>(DataPath);
        if (asset == null) Debug.LogWarning($"No era data at Resources/{DataPath}.json");
        return Parse(asset != null ? asset.text : null);
    }

    public static void Clear()
    {
        Index = 0;
        StartedAt = 0f;
        IntroPlayed = false;
        completed.Clear();
    }

    public static State Capture() => new State { index = Index, startedAt = StartedAt, completed = completed.ToList() };

    public static void Restore(State state)
    {
        Clear();
        IntroPlayed = true;
        if (state == null) return;
        Index = Mathf.Max(0, state.index);
        StartedAt = state.startedAt;
        if (state.completed != null) completed.UnionWith(state.completed);
    }

    private static string Key(Flashpoint flashpoint) => $"{Index}:{(string.IsNullOrEmpty(flashpoint.id) ? flashpoint.title : flashpoint.id)}";

    public static void Check()
    {
        Era era = Current;
        if (era == null || Index >= Table.Count - 1) return;

        foreach (Flashpoint flashpoint in era.flashpoints)
        {
            if (flashpoint == null || IsDone(flashpoint) || !Met(flashpoint)) continue;
            completed.Add(Key(flashpoint));
            if (Strength.IsPlayer(FactionOf(flashpoint.faction)) && !string.IsNullOrEmpty(flashpoint.title))
                Toast.Show($"Flashpoint complete: {flashpoint.title}");
        }

        int done = era.flashpoints.Count(IsDone);
        bool byGoal = era.flashpoints.Count > 0 && (era.requireAll ? done == era.flashpoints.Count : done > 0);
        bool byTime = era.advanceAfterMinutes > 0f && Elapsed >= era.advanceAfterMinutes * 60f;
        if (byGoal || byTime) Advance();
    }

    public static void Advance()
    {
        if (Index >= Table.Count - 1) return;
        Index++;
        StartedAt = Now;
        Toast.Show($"A new era begins: {Name(Index)}");
        Era era = Current;
        if (era != null && !string.IsNullOrEmpty(era.storyCard)) PlayStory?.Invoke(era.storyCard);
        Advanced?.Invoke(Index);
    }

    public static Faction FactionOf(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Equals("player", StringComparison.OrdinalIgnoreCase))
            return SaveRegistry.Factions.FirstOrDefault(f => f != null && Strength.IsPlayer(f));
        return HeroProgress.FactionNamed(name);
    }

    private static bool AnyFaction(string name) => string.Equals(name, "any", StringComparison.OrdinalIgnoreCase);

    private static bool Owns(string factionName, Planet planet)
    {
        if (planet == null || planet.owner == null || planet.owner.isNeutral) return false;
        return AnyFaction(factionName) || planet.owner == FactionOf(factionName);
    }

    public static Planet PlanetNamed(string name) =>
        string.IsNullOrEmpty(name) ? null : Planet.All.FirstOrDefault(p => p != null && string.Equals(p.planetName, name, StringComparison.OrdinalIgnoreCase));

    public static bool Met(Flashpoint flashpoint)
    {
        switch ((flashpoint.kind ?? "").ToLowerInvariant())
        {
            case "ownplanets":
                if (AnyFaction(flashpoint.faction))
                    return Planet.All.Where(p => p != null && p.owner != null && !p.owner.isNeutral).GroupBy(p => p.owner).Any(g => g.Count() >= flashpoint.count);
                return Planet.All.Count(p => Owns(flashpoint.faction, p)) >= flashpoint.count;
            case "holdplanet":
            case "captureplanet":
                return Owns(flashpoint.faction, PlanetNamed(flashpoint.planet));
            case "killhero":
                return HeroRoster.fallen.Contains(flashpoint.hero);
            case "destroyfaction":
                Faction target = FactionOf(flashpoint.faction);
                return target != null && !Planet.All.Any(p => p != null && p.owner == target);
            case "survive":
                return Elapsed >= flashpoint.minutes * 60f;
            default:
                return false;
        }
    }
}

public class EraWatch : MonoBehaviour
{
    private float nextCheckAt;

    private void Update()
    {
        if (!Eras.IntroPlayed && Time.timeSinceLevelLoad >= 1f)
        {
            Eras.IntroPlayed = true;
            if (Eras.Index == 0 && Eras.Current != null && !string.IsNullOrEmpty(Eras.Current.storyCard)) Eras.PlayStory?.Invoke(Eras.Current.storyCard);
        }
        if (Time.time < nextCheckAt || Time.timeSinceLevelLoad < 1f) return;
        nextCheckAt = Time.time + Eras.CheckInterval;
        if (BattleContext.Instance != null && BattleContext.Instance.hasPendingBattle) return;
        Eras.Check();
        EraEvents.Check();
    }
}
