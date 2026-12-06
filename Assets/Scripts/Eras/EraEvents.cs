using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class EraEvents
{
    public const string DataPath = "Eras/Events";

    [Serializable]
    public class Trigger
    {
        public string kind;
        public string planet;
        public string faction = "any";
        public string hero;
        public int era;
    }

    [Serializable]
    public class Effect
    {
        public string kind;
        public string hero;
        public string faction;
        public string planet;
        public List<string> ships = new List<string>();
        public int credits;
        public string story;
        public string message;
    }

    [Serializable]
    public class GameEvent
    {
        public string id;
        public int minEra;
        public int maxEra = -1;
        public Trigger trigger = new Trigger();
        public List<Effect> effects = new List<Effect>();
    }

    [Serializable]
    private class EventFile
    {
        public List<GameEvent> events = new List<GameEvent>();
    }

    private struct Happening
    {
        public string kind;
        public Planet planet;
        public Faction faction;
        public string hero;
        public int era;
    }

    private static readonly HashSet<string> fired = new HashSet<string>();
    private static readonly List<Happening> pending = new List<Happening>();
    private static List<GameEvent> table;

    public static IReadOnlyList<GameEvent> Table => table ??= Load();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Hook()
    {
        fired.Clear();
        pending.Clear();
        table = null;
        GalacticEvents.PlanetCaptured -= OnCaptured;
        GalacticEvents.PlanetCaptured += OnCaptured;
        Eras.Advanced += era => pending.Add(new Happening { kind = "erareached", era = era });
    }

    public static List<GameEvent> Parse(string json)
    {
        EventFile file = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<EventFile>(json);
        return file?.events ?? new List<GameEvent>();
    }

    private static List<GameEvent> Load()
    {
        TextAsset asset = Resources.Load<TextAsset>(DataPath);
        return Parse(asset != null ? asset.text : null);
    }

    public static void Clear()
    {
        fired.Clear();
        pending.Clear();
    }

    public static List<string> Capture() => fired.ToList();

    public static void Restore(List<string> saved)
    {
        Clear();
        if (saved != null) fired.UnionWith(saved);
    }

    private static void OnCaptured(Planet planet, Faction previous, Faction owner) =>
        pending.Add(new Happening { kind = "planetcaptured", planet = planet, faction = owner });

    public static void HeroFell(HeroDefinition hero) =>
        pending.Add(new Happening { kind = "herofell", hero = hero?.id, faction = HeroProgress.FactionNamed(hero?.factionName) });

    public static void Check()
    {
        if (pending.Count == 0) return;
        List<Happening> batch = new List<Happening>(pending);
        pending.Clear();
        foreach (Happening happening in batch)
        {
            foreach (GameEvent gameEvent in Table)
            {
                if (gameEvent == null || string.IsNullOrEmpty(gameEvent.id) || fired.Contains(gameEvent.id)) continue;
                if (Eras.Index < gameEvent.minEra || (gameEvent.maxEra >= 0 && Eras.Index > gameEvent.maxEra)) continue;
                if (!Matches(gameEvent.trigger, happening)) continue;
                fired.Add(gameEvent.id);
                foreach (Effect effect in gameEvent.effects) Apply(effect, happening);
            }
        }
    }

    private static bool Matches(Trigger trigger, Happening happening)
    {
        if (trigger == null || !string.Equals(trigger.kind, happening.kind, StringComparison.OrdinalIgnoreCase)) return false;
        switch (happening.kind)
        {
            case "planetcaptured":
                return happening.planet != null && string.Equals(trigger.planet, happening.planet.planetName, StringComparison.OrdinalIgnoreCase)
                    && FactionMatches(trigger.faction, happening.faction);
            case "herofell":
                return trigger.hero == happening.hero;
            case "erareached":
                return trigger.era == happening.era;
            default:
                return false;
        }
    }

    private static bool FactionMatches(string name, Faction faction) =>
        string.IsNullOrEmpty(name) || string.Equals(name, "any", StringComparison.OrdinalIgnoreCase) || faction == Eras.FactionOf(name);

    private static void Apply(Effect effect, Happening happening)
    {
        if (effect == null) return;
        Faction faction = !string.IsNullOrEmpty(effect.faction) ? Eras.FactionOf(effect.faction) : happening.faction;
        Planet planet = Eras.PlanetNamed(effect.planet) ?? happening.planet;
        switch ((effect.kind ?? "").ToLowerInvariant())
        {
            case "herojoins":
                HeroRoster.Join(HeroDefinition.Find(effect.hero), planet, effect.ships);
                break;
            case "fleet":
                HeroRoster.Reinforce(faction, planet, effect.ships);
                break;
            case "credits":
                if (faction != null && GalacticState.Instance != null) GalacticState.Instance.AddCurrency(faction, effect.credits);
                break;
            case "story":
                if (!string.IsNullOrEmpty(effect.story)) Eras.PlayStory?.Invoke(effect.story);
                break;
        }
        if (!string.IsNullOrEmpty(effect.message) && (Strength.IsPlayer(faction) || string.IsNullOrEmpty(effect.faction))) Toast.Show(effect.message);
    }
}
