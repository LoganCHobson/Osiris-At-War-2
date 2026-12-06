using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

public class SkirmishSetup : MonoBehaviour
{
    private static readonly (string name, int budget)[] Sizes =
    {
        ("Patrol  (1,500 cr)", 1500),
        ("Battle group  (2,500 cr)", 2500),
        ("Task force  (4,000 cr)", 4000),
        ("Armada  (6,000 cr)", 6000),
    };

    private static readonly DifficultyLevel[] Commanders =
        { DifficultyLevel.Cadet, DifficultyLevel.Captain, DifficultyLevel.Admiral, DifficultyLevel.GrandAdmiral };

    private static readonly string[] FleetModes = { "Rolled to the fleet size", "Built by hand" };
    private static readonly string[] Structures =
    {
        "None", "Battle station", "Light Frigate Yard", "Heavy Cruiser Yard", "Capital Shipyard",
        "Station + Light Frigate Yard", "Station + Heavy Cruiser Yard", "Station + Capital Shipyard",
    };
    private static readonly string[] AsteroidOptions = { "Random", "None", "A few", "Many" };
    private static readonly string[] NebulaOptions = { "Random", "None", "One", "Two" };
    private static readonly string[] StormOptions = { "Random", "None", "One" };
    private const int MaxOfOne = 20;

    private const string Prefix = "osiris.skirmish.";

    public static bool IsOpen => current != null;
    private static SkirmishSetup current;

    private List<Faction> factions;
    private Faction player, enemy;
    private int commander, size, role;
    private int playerMode, enemyMode;
    private int structures, asteroids, nebulae, storm;
    private List<Ship> playerFleet = new List<Ship>(), enemyFleet = new List<Ship>();
    private readonly Dictionary<Ship, int> playerCustom = new Dictionary<Ship, int>(), enemyCustom = new Dictionary<Ship, int>();

    public SelectorView playerNavy;
    public SelectorView enemyNavy;
    public SelectorView commanderChoice;
    public SelectorView roleChoice;
    public SelectorView sizeChoice;
    public SelectorView structuresChoice;
    public SelectorView asteroidsChoice;
    public SelectorView nebulaeChoice;
    public SelectorView stormChoice;
    public TMP_Text commanderNote;
    public SkirmishFleetColumn playerColumn;
    public SkirmishFleetColumn enemyColumn;
    public SkirmishShipRow shipRowPrefab;
    public MenuButtonFeel backButton;
    public MenuButtonFeel rerollButton;
    public MenuButtonFeel startButton;

    private UnityAction onClose;
    private UnityAction<string> leaveTo;

    public static void Open(Transform parent, UnityAction onClose, UnityAction<string> leaveTo)
    {
        if (current != null) return;
        current = UIPrefabs.Spawn<SkirmishSetup>("SkirmishSetup", parent);
        if (current == null) return;
        current.onClose = onClose;
        current.leaveTo = leaveTo;
        current.Setup();
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }

    private void Setup()
    {
        factions = SaveRegistry.Factions.Where(f => f != null && !f.isNeutral && f.roster != null && f.roster.Count > 0).ToList();
        player = Remembered("player", factions.FirstOrDefault(f => f.isPlayerFaction) ?? factions.FirstOrDefault());
        enemy = Remembered("enemy", null);
        if (enemy == null || enemy == player) enemy = EnemyOptions().FirstOrDefault();
        commander = Remembered("commander", 2, Commanders.Length);
        size = Remembered("size", 1, Sizes.Length);
        role = Remembered("role", 0, 2);
        playerMode = Remembered("playerMode", 0, 2);
        enemyMode = Remembered("enemyMode", 0, 2);
        structures = Remembered("structures", 0, Structures.Length);
        asteroids = Remembered("asteroids", 0, AsteroidOptions.Length);
        nebulae = Remembered("nebulae", 0, NebulaOptions.Length);
        storm = Remembered("storm", 0, StormOptions.Length);

        playerNavy.Bind(factions.Select(f => f.factionName).ToList(), factions.IndexOf(player), i =>
        {
            player = factions[i];
            playerCustom.Clear();
            if (enemy == player) { enemy = EnemyOptions().FirstOrDefault(); enemyCustom.Clear(); }
            BuildEnemySelector();
            Changed();
        });
        BuildEnemySelector();
        commanderChoice.Bind(Commanders.Select(Difficulty.DisplayName).ToList(), commander, i =>
        {
            commander = i;
            Changed(rebuildFleets: false);
        });
        roleChoice.Bind(new[] { "Attacking", "Defending" }, role, i =>
        {
            role = i;
            Changed(rebuildFleets: false);
        });
        sizeChoice.Bind(Sizes.Select(s => s.name).ToList(), size, i =>
        {
            size = i;
            Changed();
        });

        structuresChoice.Bind(Structures, structures, i => { structures = i; Changed(rebuildFleets: false); });
        asteroidsChoice.Bind(AsteroidOptions, asteroids, i => asteroids = i);
        nebulaeChoice.Bind(NebulaOptions, nebulae, i => nebulae = i);
        stormChoice.Bind(StormOptions, storm, i => storm = i);

        backButton.button.onClick.AddListener(Close);
        rerollButton.button.onClick.AddListener(() => Changed());
        startButton.button.onClick.AddListener(StartBattle);

        Changed();
    }

    private IEnumerable<Faction> EnemyOptions() => factions.Where(f => f != player);

    private void BuildEnemySelector()
    {
        List<Faction> options = EnemyOptions().ToList();
        enemyNavy.Bind(options.Select(f => f.factionName).ToList(), Mathf.Max(0, options.IndexOf(enemy)), i =>
        {
            enemy = options[i];
            enemyCustom.Clear();
            Changed();
        });
    }

    private void Changed(bool rebuildFleets = true)
    {
        if (playerMode == 1 && playerCustom.Count == 0) Seed(playerCustom, player);
        if (enemyMode == 1 && enemyCustom.Count == 0) Seed(enemyCustom, enemy);
        if (rebuildFleets || playerFleet.Count == 0) playerFleet = playerMode == 0 ? FleetBuilder.EqualCost(player, Sizes[size].budget) : FromCounts(playerCustom);
        if (rebuildFleets || enemyFleet.Count == 0) enemyFleet = enemyMode == 0 ? FleetBuilder.EqualCost(enemy, Sizes[size].budget) : FromCounts(enemyCustom);
        DifficultyLevel level = Commanders[commander];
        commanderNote.text = level == DifficultyLevel.GrandAdmiral && enemy != null && !enemy.CanBeGrandAdmiral
            ? $"The Grand Admiral commands Avanti ships only: the {enemy.factionName} will fight as Admiral."
            : Difficulty.Describe(level);
        DrawColumn(playerColumn, true);
        DrawColumn(enemyColumn, false);
    }

    private void Seed(Dictionary<Ship, int> counts, Faction faction)
    {
        if (faction == null) return;
        foreach (IGrouping<Ship, Ship> group in FleetBuilder.EqualCost(faction, Sizes[size].budget).GroupBy(s => s)) counts[group.Key] = group.Count();
    }

    private static List<Ship> FromCounts(Dictionary<Ship, int> counts)
    {
        List<Ship> fleet = new List<Ship>();
        foreach (KeyValuePair<Ship, int> pair in counts) for (int i = 0; i < pair.Value; i++) fleet.Add(pair.Key);
        return fleet;
    }

    private string Summary(bool mine)
    {
        Faction faction = mine ? player : enemy;
        List<Ship> fleet = mine ? playerFleet : enemyFleet;
        bool attacking = mine ? role == 0 : role == 1;
        string defends = !attacking && structures > 0 ? $", with {Structures[structures].ToLower()}" : "";
        string colour = faction != null ? ColorUtility.ToHtmlStringRGB(faction.color) : "FFFFFF";
        return $"<b>{(mine ? "YOUR FLEET" : "ENEMY FLEET")}</b>  <color=#{colour}>{faction?.factionName}</color>\n"
               + $"<size=85%><color=#FFFFFF8C>{(attacking ? "attacking" : "defending")}{defends}  -  {FleetBuilder.Cost(fleet):N0} cr, "
               + $"{fleet.Sum(s => s.populationCost)} pop, {fleet.Count} ships</color></size>";
    }

    private void DrawColumn(SkirmishFleetColumn column, bool mine)
    {
        Faction faction = mine ? player : enemy;
        List<Ship> fleet = mine ? playerFleet : enemyFleet;
        int mode = mine ? playerMode : enemyMode;

        column.mode.Bind(FleetModes, mode, i =>
        {
            if (mine) playerMode = i; else enemyMode = i;
            Dictionary<Ship, int> modeCounts = mine ? playerCustom : enemyCustom;
            if (i == 1 && modeCounts.Count == 0)
                foreach (IGrouping<Ship, Ship> group in (mine ? playerFleet : enemyFleet).GroupBy(s => s)) modeCounts[group.Key] = group.Count();
            if (mine) playerFleet = i == 0 ? FleetBuilder.EqualCost(player, Sizes[size].budget) : FromCounts(playerCustom);
            else enemyFleet = i == 0 ? FleetBuilder.EqualCost(enemy, Sizes[size].budget) : FromCounts(enemyCustom);
            DrawColumn(column, mine);
        });

        column.title.text = Summary(mine);
        for (int i = column.handList.childCount - 1; i >= 0; i--) Destroy(column.handList.GetChild(i).gameObject);
        column.rolled.gameObject.SetActive(mode == 0);
        column.handList.gameObject.SetActive(mode == 1);

        if (mode == 0)
        {
            column.rolled.text = string.Join("\n", fleet.GroupBy(s => s).OrderByDescending(g => g.Key.cost)
                .Select(g => $"{g.Count()} x {ShipName(g.Key)}"));
            return;
        }

        Dictionary<Ship, int> counts = mine ? playerCustom : enemyCustom;
        foreach (Ship ship in Roster(faction))
        {
            SkirmishShipRow row = Instantiate(shipRowPrefab, column.handList, false);
            row.name = ShipName(ship);
            row.label.text = $"{ShipName(ship)}  <size=80%><color=#FFFFFF73>{ship.cost:N0} cr, {ship.populationCost} pop</color></size>";
            counts.TryGetValue(ship, out int have);
            row.count.Bind(Enumerable.Range(0, MaxOfOne + 1).Select(n => n.ToString()).ToList(), have, n =>
            {
                counts[ship] = n;
                if (mine) playerFleet = FromCounts(counts); else enemyFleet = FromCounts(counts);
                column.title.text = Summary(mine);
            });
        }
    }

    private static IEnumerable<Ship> Roster(Faction faction) =>
        faction == null ? Enumerable.Empty<Ship>() : faction.roster.Where(s => s != null).Distinct().OrderByDescending(s => s.cost);

    private static string ShipName(Ship ship)
    {
        if (!string.IsNullOrEmpty(ship.displayName)) return ship.displayName;
        string name = ship.name;
        int underscore = name.IndexOf('_');
        if (underscore >= 0) name = name.Substring(underscore + 1);
        return System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
    }

    private Faction Remembered(string key, Faction fallback)
    {
        string id = PlayerPrefs.GetString(Prefix + key, "");
        return factions.FirstOrDefault(f => SaveRegistry.Id(f) == id) ?? fallback;
    }

    private static int Remembered(string key, int fallback, int count) =>
        Mathf.Clamp(PlayerPrefs.GetInt(Prefix + key, fallback), 0, count - 1);

    private void StartBattle()
    {
        if (player == null || enemy == null || playerFleet.Count == 0 || enemyFleet.Count == 0)
        {
            Toast.Show("Both sides need a fleet.");
            return;
        }
        PlayerPrefs.SetString(Prefix + "player", SaveRegistry.Id(player));
        PlayerPrefs.SetString(Prefix + "enemy", SaveRegistry.Id(enemy));
        foreach ((string key, int value) in new[] { ("commander", commander), ("size", size), ("role", role), ("playerMode", playerMode),
                     ("enemyMode", enemyMode), ("structures", structures), ("asteroids", asteroids), ("nebulae", nebulae), ("storm", storm) })
            PlayerPrefs.SetInt(Prefix + key, value);
        PlayerPrefs.Save();

        BattleContext context = BattleContext.Instance;
        if (context == null) context = new GameObject("BattleContext").AddComponent<BattleContext>();
        context.BeginSkirmish(player, enemy, role == 0, Commanders[commander], playerFleet, enemyFleet);

        bool station = structures == 1 || structures >= 5;
        int yard = structures >= 5 ? structures - 4 : structures >= 2 ? structures - 1 : 0;
        context.defenderHasBattleStation = station;
        context.defenderHasShipyard = yard > 0;
        context.defenderShipyardTier = yard;
        context.skirmishAsteroids = asteroids - 1;
        context.skirmishNebulae = nebulae - 1;
        context.skirmishIonStorm = storm - 1;

        gameObject.SetActive(false);
        leaveTo?.Invoke("BattleScene");
    }

    private void Close()
    {
        UnityAction closed = onClose;
        Destroy(gameObject);
        current = null;
        closed?.Invoke();
    }
}
