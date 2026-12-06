using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GroundAssaultPrompt : MonoBehaviour
{
    private class Pending
    {
        public Planet planet;
        public Sector target;
        public Faction attacker;
    }

    public static GroundAssaultPrompt Instance { get; private set; }

    public GameObject panel;
    public TMP_Text titleText;
    public TMP_Text detailText;
    public Button fightButton;
    public Button autoResolveButton;

    private readonly Queue<Pending> queue = new Queue<Pending>();
    private Pending current;

    public static bool Request(Planet planet, Sector target, Faction attacker)
    {
        if (Instance == null || !Application.CanStreamedLevelBeLoaded(GroundBattleContext.SceneName)) return false;
        Instance.Enqueue(planet, target, attacker);
        return true;
    }

    private void Awake()
    {
        Instance = this;
        if (panel != null) panel.SetActive(false);
        if (fightButton != null) fightButton.onClick.AddListener(Fight);
        if (autoResolveButton != null) autoResolveButton.onClick.AddListener(AutoResolve);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        if (current != null) GameSpeed.SetSuspended(false);
    }

    private void Enqueue(Planet planet, Sector target, Faction attacker)
    {
        if (current != null && current.planet == planet && current.target == target) return;
        foreach (Pending pending in queue) if (pending.planet == planet && pending.target == target) return;
        queue.Enqueue(new Pending { planet = planet, target = target, attacker = attacker });
        if (current == null) ShowNext();
    }

    private void ShowNext()
    {
        while (queue.Count > 0)
        {
            Pending next = queue.Dequeue();
            if (next.planet == null || next.target == null || !GroundWar.CanAssault(next.planet, next.target, next.attacker, out _)) continue;
            current = next;
            GameSpeed.SetSuspended(true);
            string enemy = next.attacker != null ? next.attacker.factionName : "Rebels";
            if (titleText != null) titleText.text = $"{enemy} is assaulting {next.target.Title} on {next.planet.planetName}!";
            if (detailText != null)
            {
                float ours = ArmyEntry.PowerOf(next.target.troops);
                float theirs = GroundWar.AvailablePower(next.planet, next.target, next.attacker);
                float odds = GroundWar.Odds(next.planet, next.target, next.attacker);
                string verdict = odds < 0.8f ? "Our defences should hold." : odds < 1.25f ? "It will be a close fight." : "We are badly outmatched.";
                if (theirs >= ours * GroundMissions.LastStandOdds && ours > 0f) verdict += $" A last stand: hold out for {GroundMissions.LastStandTime / 60f:0} minutes and the assault fails.";
                detailText.text = $"Our garrison: {ours:0}     Attackers: {theirs:0}\n<size=85%>{verdict}</size>";
            }
            if (panel != null) panel.SetActive(true);
            return;
        }
        current = null;
        if (panel != null) panel.SetActive(false);
        GameSpeed.SetSuspended(false);
    }

    private void Fight()
    {
        if (current == null) return;
        Pending battle = current;
        current = null;
        queue.Clear();
        if (panel != null) panel.SetActive(false);
        GameSpeed.SetSuspended(false);
        if (!GroundBattleLauncher.Launch(battle.planet, battle.target, battle.attacker, battle.target.owner))
            GroundWar.Assault(battle.planet, battle.target, battle.attacker);
    }

    private void AutoResolve()
    {
        if (current == null) return;
        Pending battle = current;
        current = null;
        GroundWar.Assault(battle.planet, battle.target, battle.attacker);
        ShowNext();
    }
}
