using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BattlePrompt : MonoBehaviour
{
    private class PendingBattle
    {
        public GalacticFleet attacker;
        public Planet planet;
    }

    public static BattlePrompt Instance { get; private set; }
    public static bool IsOpen => (Instance != null && Instance.current != null) || BattleReportPanel.IsOpen;

    [Header("Prompt")]
    public GameObject promptPanel;
    public TMP_Text titleText;
    public TMP_Text detailText;
    public Button battleNowButton;

    private readonly Queue<PendingBattle> queue = new Queue<PendingBattle>();
    private PendingBattle current;

    public static void Request(GalacticFleet attacker, Planet planet)
    {
        if (Instance == null)
        {
            Debug.LogWarning("No BattlePrompt in scene - launching the battle directly.");
            attacker.LaunchBattle(planet);
            return;
        }

        Instance.Enqueue(attacker, planet);
    }

    private void Awake()
    {
        Instance = this;
        promptPanel.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;

        Instance = null;
        GameSpeed.SetSuspended(false);
    }

    private void Enqueue(GalacticFleet attacker, Planet planet)
    {
        if (current != null && current.attacker == attacker) return;
        foreach (PendingBattle pending in queue)
        {
            if (pending.attacker == attacker) return;
        }

        queue.Enqueue(new PendingBattle { attacker = attacker, planet = planet });

        if (current == null && !BattleReportPanel.IsOpen)
        {
            ShowNext();
        }
    }

    private void ShowNext()
    {
        while (queue.Count > 0)
        {
            PendingBattle next = queue.Dequeue();
            if (next.attacker == null || next.planet == null || next.attacker.ships.Count == 0) continue;

            if (!next.attacker.HasBattleAt(next.planet))
            {
                next.attacker.FinishArrival(next.planet);
                continue;
            }

            current = next;
            GameSpeed.SetSuspended(true);

            FleetPanel.Instance?.Hide();
            PlanetBuildPanel.Instance?.Hide();

            Describe(next);
            if (battleNowButton != null)
            {
                battleNowButton.interactable = BattleContext.Instance != null;
            }
            promptPanel.SetActive(true);
            return;
        }

        current = null;
        promptPanel.SetActive(false);
        GameSpeed.SetSuspended(false);
    }

    private void Describe(PendingBattle battle)
    {
        GalacticFleet attacker = battle.attacker;
        Planet planet = battle.planet;
        bool playerAttacking = Strength.IsPlayer(attacker.faction);

        float attackerPower = Strength.Of(attacker);
        float defenderPower = OpposingPower(attacker, planet);

        string odds = AutoresolveOdds(attacker, planet, playerAttacking);

        if (playerAttacking)
        {
            GalacticFleet defender = attacker.FindOpposingFleet(planet);
            Faction enemy = defender != null ? defender.faction : planet.owner;
            titleText.text = $"Your fleet engages {Colored(enemy)} at {planet.planetName}";
            detailText.text = $"Your strength: {attackerPower:0}     Enemy strength: {defenderPower:0}{odds}{RivalNote(enemy)}";
        }
        else
        {
            titleText.text = $"{Colored(attacker.faction)} is attacking {planet.planetName}!";
            detailText.text = $"Your strength: {defenderPower:0}     Enemy strength: {attackerPower:0}{odds}{RivalNote(attacker.faction)}";
        }
    }

    // "Commanded by Fleet Commander Varis Dral - 2 wins, 1 loss against you."
    private static string RivalNote(Faction enemy)
    {
        RivalAdmiral rival = RivalAdmiral.For(enemy);
        if (rival == null) return "";
        return $"\n<size=85%>Commanded by <b>{rival.FullName}</b> - {Rivals.Record(Rivals.Of(rival)).ToLowerInvariant()}</size>";
    }

    // "If you autoresolve: 82% to win, you'd likely lose 3 Corvettes, 1 Cruiser."
    private static string AutoresolveOdds(GalacticFleet attacker, Planet planet, bool playerAttacking)
    {
        List<ShipEntry> attackerShips = new List<ShipEntry>(attacker.ships);
        List<ShipEntry> defenderShips = new List<ShipEntry>();
        bool defendersCanRetreat = true;
        foreach (GalacticFleet fleet in FleetsAt(planet))
        {
            if (fleet == attacker || fleet.faction == attacker.faction) continue;
            defenderShips.AddRange(fleet.ships);
            defendersCanRetreat &= fleet.CanRetreat;
        }
        float defenses = planet.owner != attacker.faction ? Strength.Defenses(planet) : 0f;

        AutoResolver.Forecast forecast = AutoResolver.Predict(attackerShips, defenderShips, defenses,
            attackerCanRetreat: attacker.CanRetreat, defenderCanRetreat: defendersCanRetreat);
        float winChance = playerAttacking ? forecast.attackerWinChance : 1f - forecast.attackerWinChance;
        Dictionary<string, float> ours = playerAttacking ? forecast.attackerLosses : forecast.defenderLosses;

        List<string> parts = new List<string>();
        foreach (KeyValuePair<string, float> loss in ours)
        {
            if (loss.Value < 0.5f) continue;
            int count = Mathf.RoundToInt(loss.Value);
            parts.Add($"{count} {loss.Key}{(count == 1 ? "" : "s")}");
        }
        parts.Sort((a, b) => int.Parse(b.Split(' ')[0]).CompareTo(int.Parse(a.Split(' ')[0])));
        if (parts.Count > 4) parts = parts.GetRange(0, 4);

        string chanceColor = winChance >= 0.7f ? "#8EE59A" : winChance >= 0.4f ? "#FFD27A" : "#FF7766";
        string losses = parts.Count == 0 ? "with next to no losses" : "losing about " + string.Join(", ", parts);
        float wipeout = playerAttacking ? forecast.attackerWipeout : forecast.defenderWipeout;
        string risk = wipeout >= 0.05f ? $"\n<color=#FF7766>{wipeout * 100f:0}% chance the fleet is wiped out</color>" : "";
        return $"\n<size=85%>Autoresolve: <color={chanceColor}>{winChance * 100f:0}% to win</color>, {losses}{risk}</size>";
    }

    public void BattleNow()
    {
        if (current == null) return;

        PendingBattle battle = current;
        current = null;
        queue.Clear();
        promptPanel.SetActive(false);
        GameSpeed.SetSuspended(false);

        battle.attacker.LaunchBattle(battle.planet);
    }

    public void AutoResolve()
    {
        if (current == null) return;

        PendingBattle battle = current;
        current = null;
        promptPanel.SetActive(false);

        List<GalacticFleet> involved = FleetsAt(battle.planet);
        if (!involved.Contains(battle.attacker))
        {
            involved.Add(battle.attacker);
        }

        Planet planet = battle.planet;
        bool playerAttacking = Strength.IsPlayer(battle.attacker.faction);
        GalacticFleet defender = battle.attacker.FindOpposingFleet(planet);
        Faction enemy = playerAttacking ? (defender != null ? defender.faction : planet.owner) : battle.attacker.faction;

        List<Ship> playerBefore = ShipsOf(involved, true);
        List<Ship> enemyBefore = ShipsOf(involved, false);
        Faction ownerBefore = planet.owner;
        bool ownerIsPlayer = Strength.IsPlayer(ownerBefore);
        bool hadShipyard = planet.hasCapitalShipyard;
        bool hadBattleStation = planet.hasBattleStation;

        bool attackerWon = battle.attacker.ResolveAutomatically(planet);
        bool playerWon = playerAttacking == attackerWon;
        (RivalAdmiral rival, string parting) = Rivals.RecordAutoresolve(enemy, playerWon, playerAttacking, battle.attacker.launchedFrom);
        TransmissionPanel.Show(rival, parting, delay: 0.5f);

        BattleResult result = new BattleResult
        {
            planetName = planet.planetName,
            enemy = enemy,
            playerWon = playerWon,
            planetCaptured = playerAttacking && attackerWon && planet.owner != ownerBefore,
            planetLost = !playerAttacking && attackerWon && ownerIsPlayer && planet.owner != ownerBefore,
            autoResolved = true,
            playerLosses = BattleResult.Missing(playerBefore, ShipsOf(involved, true)),
            enemyLosses = BattleResult.Missing(enemyBefore, ShipsOf(involved, false))
        };

        // Auto-resolve lets the beaten side pull out (AutoResolver retreats): report where it went.
        foreach (GalacticFleet fleet in involved)
        {
            if (fleet == null || fleet.ships.Count == 0 || !fleet.IsTraveling) continue;
            bool ours = Strength.IsPlayer(fleet.faction);
            if (ours == playerWon) continue; // Only the losing side retreats.
            if (ours) result.playerRetreated = true;
            else result.enemyRetreated = true;
            result.retreatedTo = fleet.Destination != null ? fleet.Destination.planetName : null;
            foreach (ShipEntry ship in fleet.ships) if (ship != null && ship.type != null) result.retreatedShips.Add(ship.type);
        }

        if (hadShipyard && !planet.hasCapitalShipyard)
        {
            result.AddStructureLoss(ownerIsPlayer, BattleResult.ShipyardName);
        }

        if (hadBattleStation && !planet.hasBattleStation)
        {
            result.AddStructureLoss(ownerIsPlayer, BattleResult.BattleStationName);
        }

        BattleReportPanel.Show(result, ShowNext);
    }

    private static float OpposingPower(GalacticFleet attacker, Planet planet)
    {
        float power = planet.owner != attacker.faction ? Strength.Defenses(planet) : 0f;
        foreach (GalacticFleet fleet in FleetsAt(planet))
        {
            if (fleet.faction != attacker.faction)
            {
                power += Strength.Of(fleet);
            }
        }
        return power;
    }

    private static List<GalacticFleet> FleetsAt(Planet planet) => planet.FleetsPresent();

    private static List<Ship> ShipsOf(List<GalacticFleet> fleets, bool player)
    {
        List<Ship> ships = new List<Ship>();
        foreach (GalacticFleet fleet in fleets)
        {
            if (fleet != null && Strength.IsPlayer(fleet.faction) == player)
            {
                foreach (ShipEntry ship in fleet.ships) if (ship != null) ships.Add(ship.type);
            }
        }
        return ships;
    }

    private static string Colored(Faction faction)
    {
        if (faction == null) return "Unclaimed forces";
        return $"<color=#{ColorUtility.ToHtmlStringRGB(faction.color)}>{faction.factionName}</color>";
    }
}
