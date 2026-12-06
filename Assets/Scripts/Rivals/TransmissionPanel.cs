using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class TransmissionPanel : MonoBehaviour
{
    private const float FadeTime = 0.35f;
    private const float Hold = 7f;

    private static TransmissionPanel instance;

    private struct Message { public RivalAdmiral rival; public string line; public float notBefore; }
    private readonly Queue<Message> queue = new Queue<Message>();

    public CanvasGroup group;
    public TMP_Text speaker;
    public TMP_Text quote;
    private float shownAt = float.NegativeInfinity;
    private bool showing;

    public static void Show(RivalAdmiral rival, string line, float delay = 0f)
    {
        if (rival == null || string.IsNullOrEmpty(line)) return;
        if (instance == null)
        {
            instance = UIPrefabs.Spawn<TransmissionPanel>("TransmissionPanel");
            if (instance == null) return;
            DontDestroyOnLoad(instance.gameObject);
        }
        instance.queue.Enqueue(new Message { rival = rival, line = line, notBefore = Time.unscaledTime + delay });
    }

    private void Update()
    {
        if (!showing && queue.Count > 0 && Time.unscaledTime >= queue.Peek().notBefore) Present(queue.Dequeue());

        float age = Time.unscaledTime - shownAt;
        float alpha = !showing ? 0f : age < FadeTime ? age / FadeTime : age < Hold ? 1f : 1f - (age - Hold) / FadeTime;
        group.alpha = Mathf.Clamp01(alpha);
        group.blocksRaycasts = showing;
        if (showing && age > Hold + FadeTime) showing = false;
    }

    private void Present(Message message)
    {
        Faction faction = FindFaction(message.rival.faction);
        string colour = faction != null ? ColorUtility.ToHtmlStringRGB(Color.Lerp(faction.color, Color.white, 0.25f)) : "FFFFFF";
        speaker.text = $"{message.rival.FullName}  <size=75%><color=#{colour}>{message.rival.faction.ToUpperInvariant()}</color></size>";
        quote.text = $"\"{message.line}\"";
        shownAt = Time.unscaledTime;
        showing = true;
    }

    private static Faction FindFaction(string name)
    {
        foreach (Faction faction in SaveRegistry.Factions)
        {
            if (faction != null && faction.factionName == name) return faction;
        }
        return null;
    }

    public void Dismiss()
    {
        if (!showing) return;
        shownAt = Mathf.Min(shownAt, Time.unscaledTime - Hold);
    }
}
