using System;
using System.Collections.Generic;
using UnityEngine;

public static class StoryCards
{
    public const string Folder = "Story";
    public const float DuckLevel = 0.25f;

    [Serializable]
    public class Layer
    {
        public string image;
        public string color = "#0B1020";
        public Vector2 from;
        public Vector2 to;
        public float zoomFrom = 1.05f;
        public float zoomTo = 1.12f;
    }

    [Serializable]
    public class Card
    {
        public string id;
        public string title;
        public string caption;
        public float duration = 12f;
        public string voice;
        public int motes = 18;
        public List<Layer> layers = new List<Layer>();
    }

    private static readonly Queue<Card> queue = new Queue<Card>();
    private static StoryCard player;

    public static bool IsPlaying => player != null && player.Showing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Hook()
    {
        queue.Clear();
        player = null;
        Eras.PlayStory = Play;
    }

    public static Card Parse(string json)
    {
        Card card = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<Card>(json);
        if (card != null && card.layers == null) card.layers = new List<Layer>();
        return card;
    }

    public static Card Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        TextAsset asset = Resources.Load<TextAsset>($"{Folder}/{id}");
        if (asset == null)
        {
            Debug.LogWarning($"No story card at Resources/{Folder}/{id}.json");
            return null;
        }
        Card card = Parse(asset.text);
        if (card != null && string.IsNullOrEmpty(card.id)) card.id = id;
        return card;
    }

    public static void Play(string id)
    {
        if (Application.isBatchMode) return;
        Card card = Find(id);
        if (card == null) return;
        queue.Enqueue(card);
        Next();
    }

    public static void Next()
    {
        if (IsPlaying || queue.Count == 0) return;
        if (player == null)
        {
            player = UIPrefabs.Spawn<StoryCard>("StoryCard");
            if (player == null)
            {
                queue.Clear();
                return;
            }
            UnityEngine.Object.DontDestroyOnLoad(player.gameObject);
        }
        player.Show(queue.Dequeue());
    }

    public static Color ParseColor(string hex, Color fallback) =>
        !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color color) ? color : fallback;
}
