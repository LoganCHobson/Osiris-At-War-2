using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GroundHud : MonoBehaviour
{
    [Header("Battle")]
    public GameObject battlePanel;
    public TMP_Text titleText;
    public TMP_Text objectiveText;
    public TMP_Text requisitionText;
    public TMP_Text pointsText;
    public TMP_Text reservesText;
    public TMP_Text clockText;
    public TMP_Text conditionsText;
    public TMP_Text selectionHeader;
    public TMP_Text selectionText;
    public GameObject selectionBars;
    public Image selectionHealth;
    public Image selectionMorale;
    public Image reinforceFill;
    public Image strikeFill;
    public Image bombingFill;
    public Image strafeFill;
    public Image bombardFill;
    public Button reinforceButton;
    public TMP_Text reinforceLabel;
    public Button strikeButton;
    public TMP_Text strikeLabel;
    public Button bombingButton;
    public TMP_Text bombingLabel;
    public Button strafeButton;
    public TMP_Text strafeLabel;
    public Button bombardButton;
    public TMP_Text bombardLabel;
    public Button retreatButton;
    public TMP_Text retreatLabel;
    public Button evacuateButton;
    public TMP_Text evacuateLabel;
    public Button exitButton;
    public Button guardButton;
    public TMP_Text guardLabel;
    public Button priorityButton;
    public TMP_Text priorityLabel;
    public TMP_Text exitLabel;
    public Button[] abilityButtons = new Button[2];
    public TMP_Text[] abilityLabels = new TMP_Text[2];

    [Header("Result")]
    public GameObject resultPanel;
    public TMP_Text resultTitle;
    public TMP_Text resultDetail;
    public Button returnButton;
    public Button replayButton;

    [Header("Briefing")]
    public GameObject briefingPanel;
    public TMP_Text briefingTitle;
    public TMP_Text briefingText;
    public RawImage minimap;
    public RectTransform markerPrefab;
    public Button[] zoneButtons = new Button[3];
    public TMP_Text[] zoneLabels = new TMP_Text[3];
    public Button startButton;
    public TMP_Text startLabel;

    [Header("Replay")]
    public GameObject replayPanel;
    public TMP_Text replayTitle;
    public TMP_Text replayTime;
    public Slider replaySlider;
    public Button playButton;
    public TMP_Text playLabel;
    public Button speedButton;
    public TMP_Text speedLabel;
    public Button exitReplayButton;

    private int chosenZone;
    private bool briefingBuilt;
    private readonly List<RectTransform> zoneMarkers = new List<RectTransform>();
    private bool sliding;

    private static readonly Color AttackerMark = new Color(0.3f, 0.7f, 1f);
    private static readonly Color DefenderMark = new Color(1f, 0.35f, 0.25f);
    private static readonly Color PointMark = new Color(0.9f, 0.9f, 0.9f);
    private static readonly Color ObjectiveMark = new Color(1f, 0.8f, 0.2f);

    private void Start()
    {
        if (reinforceButton != null) reinforceButton.onClick.AddListener(() => Battle?.Reinforce(Battle.PlayerSide));
        if (strikeButton != null) strikeButton.onClick.AddListener(() => GroundSelection.Instance?.BeginStrike(GroundStrike.Lance));
        if (bombingButton != null) bombingButton.onClick.AddListener(() => GroundSelection.Instance?.BeginStrike(GroundStrike.BombingRun));
        if (strafeButton != null) strafeButton.onClick.AddListener(() => GroundSelection.Instance?.BeginStrike(GroundStrike.Strafe));
        if (bombardButton != null) bombardButton.onClick.AddListener(() => GroundSelection.Instance?.BeginStrike(GroundStrike.Bombardment));
        if (retreatButton != null) retreatButton.onClick.AddListener(() => Battle?.Retreat());
        if (evacuateButton != null) evacuateButton.onClick.AddListener(() => GroundSelection.Instance?.EvacuateSelected());
        if (exitButton != null) exitButton.onClick.AddListener(() => GroundSelection.Instance?.ExitSelected());
        if (guardButton != null) guardButton.onClick.AddListener(() => GroundSelection.Instance?.BeginGuard());
        if (priorityButton != null) priorityButton.onClick.AddListener(() => GroundSelection.Instance?.BeginPriorityMove());
        for (int i = 0; i < abilityButtons.Length; i++)
        {
            int slot = i;
            if (abilityButtons[i] != null) abilityButtons[i].onClick.AddListener(() => GroundSelection.Instance?.BeginAbility(slot));
        }
        if (returnButton != null) returnButton.onClick.AddListener(() => Battle?.ReturnToGalaxy());
        if (replayButton != null) replayButton.onClick.AddListener(() => Battle?.WatchReplay());
        for (int i = 0; i < zoneButtons.Length; i++)
        {
            int zone = i;
            if (zoneButtons[i] != null) zoneButtons[i].onClick.AddListener(() => chosenZone = zone);
        }
        if (startButton != null) startButton.onClick.AddListener(() => Battle?.BeginBattle(chosenZone));
        if (playButton != null) playButton.onClick.AddListener(() => { if (Player != null) Player.Paused = !Player.Paused; });
        if (speedButton != null) speedButton.onClick.AddListener(CycleSpeed);
        if (exitReplayButton != null) exitReplayButton.onClick.AddListener(() => Player?.Exit());
        if (replaySlider != null) replaySlider.onValueChanged.AddListener(v => { if (sliding && Player != null) Player.Seek(v * Player.Data.length); });
        if (resultPanel != null) resultPanel.SetActive(false);
        if (briefingPanel != null) briefingPanel.SetActive(false);
        if (replayPanel != null) replayPanel.SetActive(false);
    }

    private static GroundBattleManager Battle => GroundBattleManager.Instance;
    private static GroundReplayPlayer Player => GroundReplayPlayer.Instance;

    private void CycleSpeed()
    {
        if (Player == null) return;
        Player.Speed = Player.Speed >= 8f ? 1f : Player.Speed * 2f;
    }

    private void Update()
    {
        GroundBattleManager battle = Battle;
        if (battle == null) return;

        if (battle.Replaying)
        {
            ShowOnly(replayPanel);
            UpdateReplay();
            return;
        }
        if (battle.Context == null) return;
        if (battle.Briefing)
        {
            ShowOnly(briefingPanel);
            UpdateBriefing(battle);
            return;
        }
        if (battlePanel != null && !battlePanel.activeSelf) battlePanel.SetActive(true);
        if (briefingPanel != null && briefingPanel.activeSelf) briefingPanel.SetActive(false);
        if (replayPanel != null && replayPanel.activeSelf) replayPanel.SetActive(false);
        UpdateBattle(battle);
    }

    private void ShowOnly(GameObject panel)
    {
        if (battlePanel != null && battlePanel.activeSelf != (panel == battlePanel)) battlePanel.SetActive(panel == battlePanel);
        if (briefingPanel != null && briefingPanel.activeSelf != (panel == briefingPanel)) briefingPanel.SetActive(panel == briefingPanel);
        if (replayPanel != null && replayPanel.activeSelf != (panel == replayPanel)) replayPanel.SetActive(panel == replayPanel);
        if (resultPanel != null && resultPanel.activeSelf) resultPanel.SetActive(false);
    }

    private void UpdateBattle(GroundBattleManager battle)
    {
        int side = battle.PlayerSide;
        int shown = side >= 0 ? side : GroundBattleRules.Attacker;

        if (titleText != null) titleText.text = $"{battle.MissionName}  <color=#B4C0D0><size=75%>{battle.Context.planetName} - {battle.Context.regionName}</size></color>";
        if (objectiveText != null) objectiveText.text = battle.ObjectiveSummary();
        if (requisitionText != null) requisitionText.text = side >= 0 ? $"{Mathf.FloorToInt(battle.Requisition(side))}" : "-";
        if (pointsText != null) pointsText.text = $"{battle.PointsHeld(shown)}<size=65%> / {StrategicPoint.All.Count}</size>";
        if (reservesText != null) reservesText.text = $"{battle.ReservesLeft(shown)}";
        if (clockText != null) clockText.text = Clock(battle.Elapsed);
        else if (pointsText != null && reservesText == null) pointsText.text = $"Points {battle.PointsHeld(shown)} / {StrategicPoint.All.Count}   Reserves {battle.ReservesLeft(shown)}   {Clock(battle.Elapsed)}";
        if (conditionsText != null) conditionsText.text = GroundEnvironment.Describe(battle.Weather) + (battle.Hazards != null && battle.Hazards.Whiteout ? "  -  WHITEOUT" : "");

        GroundSelection selection = GroundSelection.Instance;
        List<Squad> picked = selection != null ? selection.selected.Where(s => s != null && s.Alive).ToList() : new List<Squad>();
        bool targeting = selection != null && selection.Targeting != GroundSelection.Mode.None;
        string header = "";
        string body = "";
        if (selection != null && selection.Targeting == GroundSelection.Mode.Strike)
        {
            header = GroundBattleRules.StrikeName(selection.PendingStrike);
            body = GroundBattleRules.IsAirRun(selection.PendingStrike)
                ? "Press where the run starts, drag the direction it flies, release to call it in. Right-click cancels."
                : "Click the target area. Right-click cancels.";
        }
        else if (selection != null && selection.Targeting == GroundSelection.Mode.Ability)
        {
            header = GroundBattleRules.AbilityName(selection.SelectedAbility(selection.PendingSlot));
            body = "Click the target. Right-click cancels.";
        }
        else if (selection != null && selection.Targeting == GroundSelection.Mode.Guard)
        {
            header = "Guard";
            body = "Click a friendly squad to escort it. Right-click / Esc to cancel.";
        }
        else if (selection != null && selection.Targeting == GroundSelection.Mode.PriorityMove)
        {
            header = "Priority move";
            body = "Click a destination. Squads move without stopping to fight. Right-click / Esc to cancel.";
        }
        else if (picked.Count > 0)
        {
            Squad lead = picked[0];
            string rank = lead.Rank > GroundRank.Green ? $"  <color=#FFBD52><size=75%>{lead.Rank}</size></color>" : "";
            header = picked.Count > 1 ? $"{lead.Label}{rank}  <color=#B4C0D0><size=75%>+{picked.Count - 1} more</size></color>" : lead.Label + rank;
            body = string.Join("\n", picked.Take(4).Select(Describe));
            if (selectionHealth != null) selectionHealth.fillAmount = Mathf.Clamp01(picked.Average(s => s.Strength));
            if (selectionMorale != null) selectionMorale.fillAmount = Mathf.Clamp01(picked.Average(s => s.morale));
        }
        else if (side >= 0)
        {
            header = "No squads selected";
            body = "Drag to select squads. Right-click to move, attack, or enter cover and vehicles. Ctrl+right-click attack-moves, Ctrl+number sets a group, double-click selects all of a type, H halts.";
        }
        if (selectionHeader != null) selectionHeader.text = header;
        if (selectionText != null) selectionText.text = selectionHeader != null ? body : (header.Length > 0 ? header + "\n" + body : body);
        if (selectionBars != null && selectionBars.activeSelf != (picked.Count > 0 && !targeting)) selectionBars.SetActive(picked.Count > 0 && !targeting);

        bool playing = side >= 0 && !battle.Over;
        GroundUnitToken next = side >= 0 ? battle.NextReserve(side) : null;
        SetButton(reinforceButton, reinforceLabel, playing && next != null,
            next != null ? $"{(side == GroundBattleRules.Attacker ? "Drop pod" : "Reinforce")}\n<size=70%><color=#B4C0D0>{next.armyName}</color>\n<color=#FFBD52>{Mathf.RoundToInt(battle.ReinforceCost(side, next))} req</color></size>" : "No reserves",
            playing && battle.CanReinforce(side));
        StrikeButton(battle, side, playing, GroundStrike.Lance, strikeButton, strikeLabel, strikeFill);
        StrikeButton(battle, side, playing, GroundStrike.BombingRun, bombingButton, bombingLabel, bombingFill);
        StrikeButton(battle, side, playing, GroundStrike.Strafe, strafeButton, strafeLabel, strafeFill);
        StrikeButton(battle, side, playing, GroundStrike.Bombardment, bombardButton, bombardLabel, bombardFill);
        SetButton(retreatButton, retreatLabel, playing && side == GroundBattleRules.Attacker, "Retreat to orbit", playing);
        bool evac = selection != null && selection.CanEvacuateSelected;
        SetButton(evacuateButton, evacuateLabel, playing && side == GroundBattleRules.Attacker && selection != null && selection.selected.Count > 0, "Evacuate (J)", evac);
        bool exit = selection != null && selection.selected.Any(s => s != null && (s.Garrisoned || (s.cargo != null && s.cargo.occupants.Count > 0)));
        SetButton(exitButton, exitLabel, playing && exit, "Leave cover / unload (U)", true);
        bool any = selection != null && selection.selected.Count > 0;
        SetButton(guardButton, guardLabel, playing && any, $"Guard ({Keybinds.KeyName(Keybinds.Get(KeyAction.Guard))})", true);
        SetButton(priorityButton, priorityLabel, playing && any, $"Priority move ({Keybinds.KeyName(Keybinds.Get(KeyAction.PriorityMove))})", true);
        if (guardButton != null) guardButton.image.color = selection != null && selection.Targeting == GroundSelection.Mode.Guard ? new Color(0.2f, 0.55f, 0.85f, 1f) : Color.white;
        if (priorityButton != null) priorityButton.image.color = selection != null && selection.Targeting == GroundSelection.Mode.PriorityMove ? new Color(0.2f, 0.55f, 0.85f, 1f) : Color.white;

        for (int slot = 0; slot < abilityButtons.Length; slot++)
        {
            GroundAbility ability = selection != null ? selection.SelectedAbility(slot) : GroundAbility.None;
            Squad caster = selection != null ? selection.selected.FirstOrDefault(s => s != null && s.Abilities.Length > slot && s.Abilities[slot] == ability) : null;
            float cooldown = caster != null ? caster.AbilityCooldownLeft(slot) : 0f;
            string key = slot == 0 ? Keybinds.KeyName(Keybinds.Get(KeyAction.Ability)) : "N";
            string label = ability == GroundAbility.None ? "" : cooldown > 0f ? $"{GroundBattleRules.AbilityName(ability)} ({Mathf.CeilToInt(cooldown)}s)" : $"{GroundBattleRules.AbilityName(ability)} ({key})";
            SetButton(abilityButtons[slot], slot < abilityLabels.Length ? abilityLabels[slot] : null, playing && ability != GroundAbility.None, label, selection != null && selection.Caster(slot) != null);
        }

        if (resultPanel != null && battle.Over != resultPanel.activeSelf) resultPanel.SetActive(battle.Over);
        if (battle.Over)
        {
            if (resultTitle != null) resultTitle.text = battle.ResultTitle();
            if (resultDetail != null) resultDetail.text = battle.ResultDetail();
            if (replayButton != null) replayButton.gameObject.SetActive(battle.HasReplay);
        }
    }

    private static string Describe(Squad squad)
    {
        string state = squad.Broken ? " BROKEN" : squad.Pinned ? " pinned" : squad.Garrisoned ? " in cover" : squad.entrenched ? " dug in" : "";
        string rank = squad.Rank > GroundRank.Green ? $" [{squad.Rank}]" : "";
        string cargo = squad.cargo != null ? $" carrying {squad.cargo.occupants.Count}/{squad.cargo.capacity}" : "";
        return $"{squad.Label}{rank}  {Mathf.RoundToInt(squad.Strength * 100f)}%  morale {Mathf.RoundToInt(squad.morale * 100f)}%{state}{cargo}";
    }

    private static void StrikeButton(GroundBattleManager battle, int side, bool playing, GroundStrike strike, Button button, TMP_Text label, Image fill)
    {
        bool available = side >= 0 && battle.StrikeAvailable(side, strike);
        float cooldown = available ? battle.StrikeCooldown(side, strike) : 0f;
        string name = GroundBattleRules.StrikeName(strike);
        SetButton(button, label, playing && available, cooldown > 0f ? $"{name}\n<size=80%><color=#B4C0D0>{Mathf.CeilToInt(cooldown)}s</color></size>" : $"{name}\n<size=70%><color=#FFBD52>READY</color></size>", playing && battle.StrikeReady(side, strike));
        if (fill != null) fill.fillAmount = Mathf.Clamp01(cooldown / Mathf.Max(1f, GroundBattleRules.StrikeCooldown(strike)));
    }

    private void UpdateBriefing(GroundBattleManager battle)
    {
        if (!briefingBuilt) BuildBriefing(battle);
        chosenZone = Mathf.Clamp(chosenZone, 0, Mathf.Max(0, battle.LandingZones.Count - 1));
        for (int i = 0; i < zoneButtons.Length; i++)
        {
            bool exists = battle.PlayerSide == GroundBattleRules.Attacker && i < battle.LandingZones.Count;
            if (zoneButtons[i] == null) continue;
            if (zoneButtons[i].gameObject.activeSelf != exists) zoneButtons[i].gameObject.SetActive(exists);
            if (exists && i < zoneLabels.Length && zoneLabels[i] != null) zoneLabels[i].text = (i == chosenZone ? "> " : "") + ZoneName(battle, i);
        }
        for (int i = 0; i < zoneMarkers.Count; i++)
        {
            Image image = zoneMarkers[i].GetComponent<Image>();
            if (image != null) image.color = i == chosenZone ? Color.white : AttackerMark;
            zoneMarkers[i].localScale = Vector3.one * (i == chosenZone ? 1.8f : 1.2f);
        }
        if (startLabel != null) startLabel.text = battle.PlayerSide == GroundBattleRules.Attacker ? "Land" : "Take positions";
    }

    private static string ZoneName(GroundBattleManager battle, int index)
    {
        Vector2 zone = battle.LandingZones[index];
        string ew = zone.x < -20f ? "west" : zone.x > 20f ? "east" : "";
        string ns = zone.y < -20f ? "south" : zone.y > 20f ? "north" : "";
        string where = (ns + (ns.Length > 0 && ew.Length > 0 ? "-" : "") + ew);
        return $"Landing zone {index + 1}: {(where.Length > 0 ? where : "centre")}";
    }

    private void BuildBriefing(GroundBattleManager battle)
    {
        briefingBuilt = true;
        GroundBattleContext context = battle.Context;
        if (briefingTitle != null) briefingTitle.text = $"{battle.MissionName}\n<size=70%>{context.planetName} - {context.regionName}</size>";
        if (briefingText != null)
        {
            bool attacking = battle.PlayerSide == GroundBattleRules.Attacker;
            List<GroundUnitToken> ours = battle.Units(battle.PlayerSide);
            List<GroundUnitToken> theirs = battle.Units(GroundBattleRules.Enemy(battle.PlayerSide));
            string brief = attacking ? GroundMissions.Brief(context.mission, context.capitalRegion)
                : context.lastStand ? $"The enemy outnumbers us badly. Hold out for {Clock(GroundMissions.LastStandTime)}."
                : $"Hold the {context.regionName}. Destroy the attackers or outlast them.";
            string forces = $"Our regiments: {ours.Count} ({Mathf.RoundToInt(ours.Sum(t => t.Power))} power)\nEnemy estimate: {theirs.Count} regiments ({Mathf.RoundToInt(theirs.Sum(t => t.Power) / 50f) * 50} power)";
            List<string> notes = new List<string>
            {
                GroundEnvironment.Describe(battle.Weather),
                battle.Hazards != null ? GroundEnvironment.Describe(battle.Hazards.Kind) : ""
            };
            int side = battle.PlayerSide;
            if (battle.StrikeAvailable(side, GroundStrike.Lance)) notes.Add("Orbital support: strike and bombardment available");
            if (battle.StrikeAvailable(side, GroundStrike.Strafe)) notes.Add("Air wing: bombing and strafing runs available");
            else if (battle.StrikeAvailable(side, GroundStrike.BombingRun)) notes.Add("Fleet bombers: bombing runs available");
            if (context.antiAir != null && context.antiAir[side] > 0f) notes.Add($"Enemy anti-air: {Mathf.RoundToInt(context.antiAir[side] * 100f)}% chance to shoot down air runs");
            if (context.munitions[side]) notes.Add("Munitions plant held: reinforcements cost less");
            if (context.spaceport[side]) notes.Add("Spaceport held: faster drop pods");
            if (context.capital[side]) notes.Add("Capital held: more requisition");
            if (!context.supplied[side]) notes.Add("CUT OFF: reinforcements cost more");
            if (context.bombardment > 0.05f && !attacking) notes.Add($"Our defences are shaken by bombardment (-{Mathf.RoundToInt(context.bombardment * GroundCampaign.BombardFortification * 100f)}% fortification)");
            if (context.bombardment > 0.05f && attacking) notes.Add($"Bombardment has weakened their defences (-{Mathf.RoundToInt(context.bombardment * GroundCampaign.BombardFortification * 100f)}% fortification)");
            int ruined = 0;
            for (int m = context.startRuinedMask; m != 0; m >>= 1) ruined += m & 1;
            if (ruined > 0) notes.Add($"{ruined} structure(s) already in ruins from earlier fighting");
            briefingText.text = $"{brief}\n\n{forces}\n\n{string.Join("\n", notes.Where(n => !string.IsNullOrEmpty(n)))}";
        }

        if (minimap != null)
        {
            minimap.texture = battle.TerrainTexture;
            if (markerPrefab != null)
            {
                foreach (Vector2 point in battle.Region.strategicPoints) Marker(battle, point, PointMark, 1f);
                foreach (ObjectiveStructure structure in ObjectiveStructure.All) Marker(battle, new Vector2(structure.Position.x, structure.Position.z), ObjectiveMark, structure.Ruined ? 0.8f : 1.4f);
                Marker(battle, battle.Region.defenderZone, DefenderMark, 1.6f);
                if (battle.PlayerSide == GroundBattleRules.Attacker)
                    foreach (Vector2 zone in battle.LandingZones) zoneMarkers.Add(Marker(battle, zone, AttackerMark, 1.2f));
            }
        }
    }

    private RectTransform Marker(GroundBattleManager battle, Vector2 world, Color color, float scale)
    {
        RectTransform marker = Instantiate(markerPrefab, minimap.rectTransform);
        Rect rect = minimap.rectTransform.rect;
        float u = (world.x + battle.Region.Half) / battle.Region.size;
        float v = (world.y + battle.Region.Half) / battle.Region.size;
        marker.anchorMin = marker.anchorMax = new Vector2(u, v);
        marker.anchoredPosition = Vector2.zero;
        marker.localScale = Vector3.one * scale;
        Image image = marker.GetComponent<Image>();
        if (image != null) image.color = color;
        marker.gameObject.SetActive(true);
        return marker;
    }

    private void UpdateReplay()
    {
        GroundReplayPlayer player = Player;
        if (player == null || player.Data == null) return;
        if (replayTitle != null) replayTitle.text = $"Replay: {player.Data.planetName} - {GroundMissions.Name(player.Data.mission, player.Data.capital)} ({(player.Data.attackerWon ? "attackers won" : "defenders held")})";
        if (replayTime != null) replayTime.text = $"{Clock(player.Time)} / {Clock(player.Data.length)}";
        if (playLabel != null) playLabel.text = player.Paused ? "Play" : "Pause";
        if (speedLabel != null) speedLabel.text = $"x{player.Speed:0}";
        if (replaySlider != null)
        {
            sliding = false;
            replaySlider.value = player.Data.length > 0f ? player.Time / player.Data.length : 0f;
            sliding = true;
        }
    }

    private static void SetButton(Button button, TMP_Text label, bool visible, string text, bool interactable)
    {
        if (button == null) return;
        if (button.gameObject.activeSelf != visible) button.gameObject.SetActive(visible);
        button.interactable = interactable;
        if (label != null) label.text = text;
    }

    private static string Clock(float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        return $"{s / 60}:{s % 60:00}";
    }
}
