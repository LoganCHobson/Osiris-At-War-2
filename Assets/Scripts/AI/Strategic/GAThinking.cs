using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class GAThinking
{
    public const int TopCandidates = 3;
    public const int MaxThoughts = 24;

    public class Thought
    {
        public string decision;
        public string subject;
        public readonly List<(string label, double probability, bool chosen)> top = new List<(string, double, bool)>();
        public Vector3 from;
        public Vector3 to;
        public bool arrow;
    }

    private static readonly Dictionary<Faction, List<Thought>> thoughts = new Dictionary<Faction, List<Thought>>();
    private static readonly Dictionary<Faction, float> thoughtAt = new Dictionary<Faction, float>();

    public static bool Enabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        thoughts.Clear();
        thoughtAt.Clear();
        Enabled = false;
    }

    public static IEnumerable<Faction> Thinkers => thoughts.Keys.Where(f => f != null);

    public static IReadOnlyList<Thought> Of(Faction faction) =>
        faction != null && thoughts.TryGetValue(faction, out List<Thought> list) ? list : (IReadOnlyList<Thought>)new List<Thought>();

    public static float LastAt(Faction faction) => faction != null && thoughtAt.TryGetValue(faction, out float at) ? at : 0f;

    public static void Begin(Faction faction, float now)
    {
        if (!Enabled || faction == null) return;
        if (!thoughts.TryGetValue(faction, out List<Thought> list)) thoughts[faction] = list = new List<Thought>();
        list.Clear();
        thoughtAt[faction] = now;
    }

    public static Thought Note(Faction faction, string decision, string subject, IList<string> labels, double[] distribution, int chosen)
    {
        if (!Enabled || faction == null || labels == null || !thoughts.TryGetValue(faction, out List<Thought> list) || list.Count >= MaxThoughts) return null;
        Thought thought = new Thought { decision = decision, subject = subject };
        int n = Mathf.Min(labels.Count, distribution != null ? distribution.Length : labels.Count);
        IEnumerable<int> order = Enumerable.Range(0, n).OrderByDescending(i => distribution != null ? distribution[i] : (i == chosen ? 1.0 : 0.0)).Take(TopCandidates);
        foreach (int i in order) thought.top.Add((labels[i], distribution != null ? distribution[i] : (i == chosen ? 1.0 : 0.0), i == chosen));
        if (chosen >= TopCandidates && chosen < n && !thought.top.Any(t => t.chosen))
            thought.top.Add((labels[chosen], distribution != null ? distribution[chosen] : 1.0, true));
        list.Add(thought);
        return thought;
    }
}
