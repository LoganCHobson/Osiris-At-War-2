using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlanetBuildPanel : MonoBehaviour
{
    public static PlanetBuildPanel Instance;

    [Header("Debug")]
    public bool debugBuildOnAnyPlanet = false;

    [Header("Layout")]
    public Canvas canvas;
    public RectTransform dock;
    public TMP_Text planetName;
    public TMP_Text ownerName;
    public TMP_Text structuresHeading;
    public GameObject structureList;
    public BuildStructureRow taxOfficeRow;
    public BuildStructureRow shipyardRow;
    public BuildStructureRow battleStationRow;
    public BuildStructureRow minefieldRow;
    public GameObject groundList;
    public BuildStructureRow regionsRow;
    public BuildStructureRow garrisonRow;
    public BuildStructureRow orbitRow;

    [Header("Centre")]
    public TMP_Text centreHeading;
    public TMP_Text centreHint;
    public RectTransform tabBar;
    public BuildTab[] tabs = new BuildTab[0];
    public RectTransform cardContent;
    public ScrollRect cardScroll;
    public TMP_Text centreNotice;
    public BuildCard cardPrefab;

    [Header("Queue")]
    public TMP_Text queueHeading;
    public TMP_Text queueSummary;
    public RectTransform queueContent;
    public TMP_Text queueNotice;
    public BuildQueueRow queueRowPrefab;

    [Header("Tooltip")]
    public RectTransform tooltip;
    public TMP_Text tooltipText;

    [Header("Actions")]
    public RectTransform actions;
    public PillButtonView defenseButton;
    public PillButtonView sendButton;
    public PillButtonView yardOrderButton;
    public PillButtonView probeButton;
    public PillButtonView groundButton;

    private const float RefreshInterval = 0.2f;

    public bool IsOpen => dock != null && dock.gameObject.activeSelf;

    private Planet currentPlanet;
    private Faction shownRoster;
    private BuildTab activeTab;
    private bool groundMode;
    private float nextRefreshAt;
    private int shownQueueCount = -1;
    private bool shownQueueGround;
    private bool spied;
    private readonly List<BuildCard> shipCards = new List<BuildCard>();
    private readonly List<BuildCard> regimentCards = new List<BuildCard>();
    private readonly List<BuildQueueRow> queueRows = new List<BuildQueueRow>();
    private BuildCard tooltipCard;

    private Faction Builder => currentPlanet != null ? currentPlanet.owner : null;
    private bool GroundHere => currentPlanet != null && currentPlanet.GroundBattlesEnabled && GroundWar.Enabled;
    private int QueueCount => currentPlanet == null ? 0 : groundMode ? currentPlanet.regimentQueue.Count : currentPlanet.shipBuildQueue.Count;

    private void Awake()
    {
        Instance = this;
        UIKit.EnsureEventSystem();

        taxOfficeRow.button.onClick.AddListener(BuildTaxOffice);
        shipyardRow.button.onClick.AddListener(BuildCapitalShipyard);
        battleStationRow.button.onClick.AddListener(() =>
        {
            if (currentPlanet != null && currentPlanet.hasBattleStation) DemolishBattleStation();
            else BuildBattleStation();
        });
        if (minefieldRow != null) minefieldRow.button.onClick.AddListener(LayMines);
        regionsRow.button.onClick.AddListener(ViewGround);
        garrisonRow.button.onClick.AddListener(LiftGarrison);
        orbitRow.button.onClick.AddListener(LandTransports);

        foreach (BuildTab tab in tabs)
        {
            BuildTab captured = tab;
            tab.button.onClick.AddListener(() => SelectTab(captured));
        }
        activeTab = tabs.FirstOrDefault(t => t.category == BuildTab.All);

        defenseButton.button.onClick.AddListener(() => DefensePlanner.Open(currentPlanet));
        sendButton.button.onClick.AddListener(() => ProductionWindow.Open(currentPlanet));
        yardOrderButton.button.onClick.AddListener(() => ProductionWindow.Open(currentPlanet, currentPlanet));
        probeButton.button.onClick.AddListener(() =>
        {
            if (SpyProbes.Queue(currentPlanet)) Refresh();
        });
        groundButton.button.onClick.AddListener(ViewGround);

        tooltip.gameObject.SetActive(false);
        dock.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!IsOpen || currentPlanet == null) return;
        if (Time.unscaledTime < nextRefreshAt && QueueCount == shownQueueCount) return;
        nextRefreshAt = Time.unscaledTime + RefreshInterval;
        Refresh();
    }

    public void Show(Planet planet)
    {
        currentPlanet = planet;
        dock.gameObject.SetActive(true);
        shownQueueCount = -1;
        if (shownRoster != Builder) RebuildCards();
        if (groundMode && !GroundHere) SelectTab(tabs.FirstOrDefault(t => t.category == BuildTab.All));
        Refresh();
    }

    public void ShowGround(Planet planet)
    {
        Show(planet);
        BuildTab ground = tabs.FirstOrDefault(t => t.IsGround);
        if (ground != null && GroundHere) SelectTab(ground);
    }

    public void Hide()
    {
        currentPlanet = null;
        HideTooltip(tooltipCard);
        if (dock != null) dock.gameObject.SetActive(false);
    }

    private bool CanBuildHere()
    {
        if (currentPlanet == null) return false;
        if (debugBuildOnAnyPlanet) return true;
        return currentPlanet.owner != null && currentPlanet.owner.isPlayerFaction;
    }

    private int Credits => !CanBuildHere() ? 0
        : debugBuildOnAnyPlanet ? int.MaxValue
        : GalacticState.Instance != null ? GalacticState.Instance.GetCurrency(currentPlanet.owner) : 0;

    private bool Blocked()
    {
        string reason = GroundCampaign.OrbitalBlockedReason(currentPlanet);
        if (reason == null || debugBuildOnAnyPlanet) return false;
        Toast.Show(reason + ".");
        return true;
    }

    public void BuildTaxOffice()
    {
        if (currentPlanet == null || currentPlanet.hasTaxOffice || Blocked() || !TrySpend(Planet.TaxOfficeCost)) return;
        currentPlanet.hasTaxOffice = true;
        Refresh();
    }

    private bool OrbitalBlocked()
    {
        string reason = GroundCampaign.StructureBlockedReason(currentPlanet);
        if (reason == null || debugBuildOnAnyPlanet) return false;
        Toast.Show(reason + ".");
        return true;
    }

    public void BuildCapitalShipyard()
    {
        if (currentPlanet == null || OrbitalBlocked()) return;
        int tier = currentPlanet.ShipyardTier;
        if (tier == 0)
        {
            if (!currentPlanet.canBuildCapitalShipyard || !TrySpend(Shipyards.BuildCost)) return;
            currentPlanet.StartShipyard(1);
        }
        else
        {
            if (tier >= Shipyards.MaxTier || !TrySpend(Shipyards.UpgradeCost(tier))) return;
            currentPlanet.StartShipyard(tier + 1);
        }
        shownRoster = null;
        Show(currentPlanet);
    }

    public void BuildBattleStation()
    {
        if (currentPlanet == null || currentPlanet.hasBattleStation || OrbitalBlocked()) return;
        if (currentPlanet.owner != null && Planet.BattleStationLimitReached(currentPlanet.owner)) return;
        if (!TrySpend(Planet.BattleStationCost)) return;
        currentPlanet.StartStation();
        Refresh();
    }

    public void DemolishBattleStation()
    {
        if (!CanBuildHere() || !currentPlanet.hasBattleStation) return;
        currentPlanet.DemolishBattleStation();
        Refresh();
    }

    private bool TrySpend(int amount)
    {
        if (!CanBuildHere()) return false;
        if (debugBuildOnAnyPlanet) return true;
        return GalacticState.Instance != null && GalacticState.Instance.TrySpend(currentPlanet.owner, amount);
    }

    public void Queue(Ship ship, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (WhyNot(ship) != null) break;
            if (!TrySpend(ship.cost)) break;
            currentPlanet.shipBuildQueue.Add(new ShipBuildOrder { ship = ship, remainingTime = BuildTime(ship) });
        }
        Refresh();
    }

    public void Train(RegimentType type, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (!GroundWar.Train(currentPlanet, type, out string reason))
            {
                if (i == 0 && reason != null) Toast.Show(reason);
                break;
            }
        }
        Refresh();
    }

    private void Cancel(int index)
    {
        if (!CanBuildHere() || index < 0 || index >= currentPlanet.shipBuildQueue.Count) return;
        ShipBuildOrder order = currentPlanet.shipBuildQueue[index];
        currentPlanet.shipBuildQueue.RemoveAt(index);
        if (!debugBuildOnAnyPlanet && order.ship != null) GalacticState.Instance?.AddCurrency(currentPlanet.owner, order.ship.cost);
        Refresh();
    }

    private void CancelTraining(int index)
    {
        if (!CanBuildHere()) return;
        GroundWar.Cancel(currentPlanet, index);
        Refresh();
    }

    private void ViewGround()
    {
        if (currentPlanet == null || !GroundHere) return;
        GroundGlobeView.Open(currentPlanet);
    }

    private void LiftGarrison()
    {
        if (!CanBuildHere()) return;
        Faction faction = currentPlanet.owner;
        if (!GroundWar.CanLaunch(currentPlanet, faction, true)) { Toast.Show("No regiments to lift."); return; }
        GalacticFleet fleet = GroundWar.LaunchAll(currentPlanet, faction);
        if (fleet == null) Toast.Show($"No free fleet slot at {currentPlanet.planetName}.");
        else Toast.Show($"Garrison of {currentPlanet.planetName} lifted into orbit.");
        Refresh();
    }

    private void LandTransports()
    {
        if (!CanBuildHere()) return;
        int landed = 0;
        foreach (GalacticFleet fleet in GroundWar.FleetsInOrbit(currentPlanet, currentPlanet.owner).ToList()) landed += GroundWar.Land(fleet);
        if (landed > 0) Toast.Show($"{landed} regiment{(landed == 1 ? "" : "s")} landed on {currentPlanet.planetName}.");
        Refresh();
    }

    private float BuildTime(Ship ship) => Builder != null ? Builder.BuildTime(ship) : ship.buildTime;

    private string WhyNot(Ship ship)
    {
        if (!CanBuildHere()) return "Not your planet";
        if (!currentPlanet.hasCapitalShipyard) return currentPlanet.canBuildCapitalShipyard ? "Needs a shipyard" : "No shipyard site";
        int needs = Shipyards.RequiredTier(ship);
        if (currentPlanet.ShipyardTier < needs) return "Needs a " + Shipyards.Name(needs);
        if (Credits < ship.cost) return "Not enough credits";
        if (!debugBuildOnAnyPlanet && ship.populationCost > Manpower.Free(currentPlanet.owner)) return "Manpower limit reached";
        return null;
    }

    private void Refresh()
    {
        if (currentPlanet == null) return;
        bool mine = CanBuildHere();
        bool known = mine || FogOfWar.CanSee(currentPlanet);

        planetName.text = currentPlanet.planetName;
        Faction owner = currentPlanet.owner;
        ownerName.text = owner == null ? "UNCLAIMED" : (string.IsNullOrEmpty(owner.factionName) ? owner.name : owner.factionName).ToUpperInvariant();
        ownerName.color = owner != null ? Color.Lerp(owner.color, Color.white, 0.25f) : UIKit.MutedColor;

        foreach (BuildTab tab in tabs)
        {
            if (tab.IsGround && tab.gameObject.activeSelf != GroundHere) tab.gameObject.SetActive(GroundHere);
        }

        defenseButton.Show(mine);
        sendButton.Show(mine);
        yardOrderButton.Show(mine && currentPlanet.hasCapitalShipyard);
        groundButton.Show(GroundHere);
        RefreshProbeButton(mine);

        structuresHeading.text = groundMode ? "GROUND" : "STRUCTURES";
        structureList.SetActive(!groundMode);
        groundList.SetActive(groundMode);
        if (groundMode) RefreshGroundRows(mine, known);
        else RefreshStructures(mine, known);
        RefreshCards(mine);
        RefreshQueue(mine);
    }

    private void RefreshProbeButton(bool mine)
    {
        bool yard = mine && currentPlanet.hasCapitalShipyard;
        probeButton.Show(yard);
        if (!yard) return;
        float building = SpyProbes.BuildingAt(currentPlanet);
        int queued = SpyProbes.QueuedAt(currentPlanet);
        string text = building >= 0f
            ? $"PROBE  {MapText.RealTime(building)}{(queued > 1 ? $"  (+{queued - 1})" : "")}"
            : $"SPY PROBE  ${SpyProbes.Cost}";
        probeButton.Set(text, SpyProbes.WhyNot(currentPlanet) == null);
    }

    private void RefreshStructures(bool mine, bool known)
    {
        int credits = Credits;
        Planet p = currentPlanet;

        string Seen(bool has, string detail) => !known ? "Unknown" : has ? detail : "Not built";

        taxOfficeRow.Set(mine,
            mine ? "+" + Planet.TaxOfficeIncome + " credits a cycle" : Seen(p.hasTaxOffice, "Built"),
            p.hasTaxOffice ? "BUILT" : $"BUILD ${Planet.TaxOfficeCost}",
            mine && !p.hasTaxOffice && credits >= Planet.TaxOfficeCost, p.hasTaxOffice);

        bool site = p.canBuildCapitalShipyard || p.hasCapitalShipyard;
        int tier = p.ShipyardTier;
        PlanetIntel seen = !mine && !FogOfWar.CanSee(p) ? FogOfWar.LastSeen(p) : null;
        int shownTier = mine || FogOfWar.CanSee(p) ? tier : seen != null && seen.hasCapitalShipyard ? Mathf.Max(1, seen.shipyardTier) : 0;
        shipyardRow.title.text = shownTier > 0 ? Shipyards.Name(shownTier) : "Shipyard";
        int upgrade = Shipyards.UpgradeCost(tier);
        shipyardRow.Set(mine,
            mine ? (!site ? "No shipyard site here"
                    : tier == 0 ? Shipyards.Builds(1)
                    : tier < Shipyards.MaxTier ? "Upgrade: " + Shipyards.Builds(tier + 1).TrimStart('+', ' ').ToLowerInvariant()
                    : "Builds every ship")
                 : Seen(p.hasCapitalShipyard, Shipyards.Name(Mathf.Max(1, shownTier))),
            p.pendingYardTier > 0 && mine ? $"BUILDING {MapText.RealTime(p.constructionRemaining)}" : !site ? "NO SITE" : tier == 0 ? $"BUILD ${Shipyards.BuildCost}" : tier < Shipyards.MaxTier ? $"UPGRADE ${upgrade}" : "MAX TIER",
            mine && site && !p.UnderConstruction && (tier == 0 ? credits >= Shipyards.BuildCost : tier < Shipyards.MaxTier && credits >= upgrade),
            tier >= Shipyards.MaxTier);

        bool limit = mine && p.owner != null && !p.hasBattleStation && Planet.BattleStationLimitReached(p.owner);
        battleStationRow.Set(mine,
            mine ? (limit ? $"Limit reached ({p.owner.maxBattleStations})" : "Defends in battle") : Seen(p.hasBattleStation, "Built"),
            p.hasBattleStation ? $"DEMOLISH +${Planet.BattleStationRefund}" : p.pendingStation && mine ? $"BUILDING {MapText.RealTime(p.constructionRemaining)}" : limit ? "LIMIT" : $"BUILD ${Planet.BattleStationCost}",
            mine && (p.hasBattleStation || (!limit && !p.UnderConstruction && credits >= Planet.BattleStationCost)), false);

        if (minefieldRow != null)
        {
            bool full = p.minefieldLevel >= Planet.MaxMinefield;
            minefieldRow.Set(mine,
                mine ? (p.minefieldLevel == 0 ? "Mines in orbit damage enemy ships" : $"Level {p.minefieldLevel} of {Planet.MaxMinefield}") : known ? (p.minefieldLevel > 0 ? $"Level {p.minefieldLevel}" : "None seen") : "Unknown",
                full ? "MAX" : $"{(p.minefieldLevel == 0 ? "LAY" : "ADD")} ${Planet.MinefieldCost}",
                mine && !full && credits >= Planet.MinefieldCost, full);
        }
    }

    private void LayMines()
    {
        Planet p = currentPlanet;
        if (p == null || p.minefieldLevel >= Planet.MaxMinefield || !TrySpend(Planet.MinefieldCost)) return;
        p.minefieldLevel++;
        Refresh();
    }

    private void RefreshGroundRows(bool mine, bool known)
    {
        Planet p = currentPlanet;
        Faction player = mine ? p.owner : SpyProbes.Player;
        int regions = p.Sectors.Count;
        int held = p.Sectors.Count(s => s.owner == player);
        int buildings = p.Sectors.Where(s => s.owner == player).Sum(s => s.slots.Count(b => b.Complete));
        int building = p.Sectors.Where(s => s.owner == player).Sum(s => s.slots.Count(b => b.UnderConstruction));
        string works = building > 0 ? $"{buildings} buildings, {building} rising" : $"{buildings} buildings";
        regionsRow.Set(true,
            known || held > 0 ? $"Hold {held} of {regions} regions  ·  {works}" : "Unknown",
            "VIEW GROUND", GroundHere, false);

        List<ArmyEntry> troops = GroundWar.LaunchableAt(p, player, true);
        int militia = troops.Count(a => a.IsMilitia);
        garrisonRow.Set(mine,
            troops.Count == 0 ? "No regiments" : militia > 0 ? $"{troops.Count} regiments ({militia} militia)" : $"{troops.Count} regiments",
            "LIFT ALL", mine && troops.Count > 0, false);

        int transports = player != null ? GroundWar.TransportsAt(p, player) : 0;
        orbitRow.Set(mine,
            transports == 0 ? "No transports in orbit" : $"{transports} transport{(transports == 1 ? "" : "s")} in orbit",
            "LAND", mine && transports > 0, false);
    }

    private void RefreshCards(bool mine)
    {
        int credits = Credits;
        if (groundMode)
        {
            foreach (BuildCard card in regimentCards)
            {
                RegimentType type = card.Regiment;
                string reason = !mine ? "Not your planet" : GroundWar.WhyNotTrain(currentPlanet, type);
                card.Refresh(reason, GroundWar.TrainTime(currentPlanet.owner, type), mine && credits < type.cost, false);
            }
            centreHeading.text = "GROUND FORCES";
            centreHint.text = GroundWar.ProductionHalted(currentPlanet) ? "Production halted: we hold too little ground" : "Click to train  ·  Shift-click for five";
            bool showCards = mine && regimentCards.Count > 0;
            centreNotice.gameObject.SetActive(!showCards);
            centreNotice.text = regimentCards.Count == 0 ? "No regiments to train" : currentPlanet.owner == null ? "Unclaimed world" : "Enemy territory";
            cardScroll.gameObject.SetActive(showCards);
        }
        else
        {
            int freeManpower = debugBuildOnAnyPlanet || !mine ? int.MaxValue : Manpower.Free(currentPlanet.owner);
            foreach (BuildCard card in shipCards)
            {
                card.Refresh(WhyNot(card.Ship), BuildTime(card.Ship) / GroundBuildings.ShipBuildSpeed(currentPlanet, card.Ship), mine && credits < card.Ship.cost, card.Ship.populationCost > freeManpower);
            }
            centreHeading.text = "SHIPYARD";
            centreHint.text = "Click to build  ·  Shift-click for five";
            bool showCards = mine && shipCards.Count > 0;
            centreNotice.gameObject.SetActive(!showCards);
            centreNotice.text = shipCards.Count == 0 ? "No ships to build" : currentPlanet.owner == null ? "Unclaimed world" : "Enemy territory";
            cardScroll.gameObject.SetActive(showCards);
        }
        if (!cardScroll.gameObject.activeSelf) cardScroll.horizontalScrollbar.gameObject.SetActive(false);
        tabBar.gameObject.SetActive(mine);
        centreHint.gameObject.SetActive(mine);
    }

    private void RefreshQueue(bool mine)
    {
        queueHeading.text = groundMode ? "TRAINING" : "BUILD QUEUE";
        bool watching = !mine && SpyProbes.Watching(SpyProbes.Player, currentPlanet);
        if (watching != spied) { spied = watching; shownQueueCount = -1; }
        if (shownQueueGround != groundMode) { shownQueueGround = groundMode; shownQueueCount = -1; }
        if (!mine && !spied)
        {
            if (shownQueueCount != 0) { ClearQueueRows(); shownQueueCount = 0; }
            queueSummary.text = "";
            queueNotice.gameObject.SetActive(true);
            queueNotice.text = "Not your planet";
            return;
        }
        if (QueueCount != shownQueueCount) RebuildQueueRows();

        float total = 0f;
        int count;
        if (groundMode)
        {
            List<RegimentOrder> queue = currentPlanet.regimentQueue;
            count = queue.Count;
            for (int i = 0; i < queue.Count && i < queueRows.Count; i++)
            {
                RegimentOrder order = queue[i];
                float full = Mathf.Max(0.01f, GroundWar.TrainTime(currentPlanet.owner, order.type));
                total += order.remainingTime;
                queueRows[i].Progress(i == 0, 1f - order.remainingTime / full, order.remainingTime);
            }
        }
        else
        {
            List<ShipBuildOrder> queue = currentPlanet.shipBuildQueue;
            count = queue.Count;
            for (int i = 0; i < queue.Count && i < queueRows.Count; i++)
            {
                ShipBuildOrder order = queue[i];
                float full = order.ship != null ? BuildTime(order.ship) : 1f;
                total += order.remainingTime;
                queueRows[i].Progress(i == 0, 1f - order.remainingTime / Mathf.Max(0.01f, full), order.remainingTime);
            }
        }

        queueSummary.text = count == 0 ? "" : $"{count}  ·  {ShipInfo.Time(total)}";
        queueNotice.gameObject.SetActive(count == 0);
        queueNotice.text = spied ? "Spy probe: nothing in production" : groundMode ? "Nobody in training" : "Nothing in production";
        if (spied && count > 0) queueSummary.text = "SPY PROBE  ·  " + queueSummary.text;
    }

    private void ClearQueueRows()
    {
        foreach (BuildQueueRow row in queueRows) Destroy(row.gameObject);
        queueRows.Clear();
    }

    private void RebuildQueueRows()
    {
        ClearQueueRows();
        shownQueueCount = QueueCount;
        bool cancellable = !spied;
        if (groundMode)
        {
            List<RegimentOrder> queue = currentPlanet.regimentQueue;
            for (int i = 0; i < queue.Count; i++)
            {
                if (queue[i].type == null) continue;
                int captured = i;
                BuildQueueRow row = Instantiate(queueRowPrefab, queueContent);
                string name = queue[i].type.DisplayName;
                Sector site = GroundWar.Region(currentPlanet, queue[i].region);
                if (site != null) name += $"  <size=70%><color=#{ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor)}>{site.name}</color></size>";
                row.Bind(null, BuildCard.Glyph(queue[i].type), name, cancellable, () => CancelTraining(captured));
                queueRows.Add(row);
            }
        }
        else
        {
            List<ShipBuildOrder> queue = currentPlanet.shipBuildQueue;
            for (int i = 0; i < queue.Count; i++)
            {
                if (queue[i].ship == null) continue;
                int captured = i;
                BuildQueueRow row = Instantiate(queueRowPrefab, queueContent);
                row.Bind(queue[i].ship.IconSprite, "", ShipInfo.Name(queue[i].ship), cancellable, () => Cancel(captured));
                queueRows.Add(row);
            }
        }
    }

    private void RebuildCards()
    {
        foreach (BuildCard card in shipCards) Destroy(card.gameObject);
        foreach (BuildCard card in regimentCards) Destroy(card.gameObject);
        shipCards.Clear();
        regimentCards.Clear();
        shownRoster = Builder;

        IEnumerable<Ship> roster = Builder != null ? Builder.Buildable : Enumerable.Empty<Ship>();
        List<Ship> ships = roster.OrderBy(s => (int)ShipInfo.CategoryOf(s)).ThenByDescending(s => s.cost).ToList();
        foreach (Ship ship in ships)
        {
            BuildCard card = Instantiate(cardPrefab, cardContent);
            card.Bind(ship, this);
            shipCards.Add(card);
        }

        List<RegimentType> regiments = Builder != null ? GroundRoster.Trainable(Builder) : new List<RegimentType>();
        foreach (RegimentType type in regiments.OrderBy(t => GroundBuildings.TrainedAt(t)).ThenBy(t => t.cost))
        {
            BuildCard card = Instantiate(cardPrefab, cardContent);
            card.Bind(type, this);
            regimentCards.Add(card);
        }

        foreach (BuildTab tab in tabs)
        {
            if (tab.IsGround) continue;
            bool has = tab.category == BuildTab.All || ships.Any(s => ShipInfo.CategoryOf(s) == tab.Filter);
            tab.gameObject.SetActive(has);
        }
        if (activeTab != null && !activeTab.IsGround && activeTab.Filter != null && !ships.Any(s => ShipInfo.CategoryOf(s) == activeTab.Filter))
            activeTab = tabs.FirstOrDefault(t => t.category == BuildTab.All);
        ApplyFilter();
    }

    private void SelectTab(BuildTab tab)
    {
        if (tab == null) return;
        activeTab = tab;
        bool wasGround = groundMode;
        groundMode = tab.IsGround;
        if (wasGround != groundMode) shownQueueCount = -1;
        ApplyFilter();
        Refresh();
    }

    private void ApplyFilter()
    {
        ShipInfo.Category? filter = activeTab != null ? activeTab.Filter : null;
        foreach (BuildCard card in shipCards) card.gameObject.SetActive(!groundMode && (filter == null || ShipInfo.CategoryOf(card.Ship) == filter));
        foreach (BuildCard card in regimentCards) card.gameObject.SetActive(groundMode);
        foreach (BuildTab tab in tabs) tab.SetActive(tab == activeTab);
        cardScroll.horizontalNormalizedPosition = 0f;
    }

    public void ShowTooltip(BuildCard card)
    {
        tooltipCard = card;
        tooltipText.text = card.Ship != null ? ShipSheet(card.Ship) : RegimentSheet(card.Regiment);

        RectTransform canvasRect = (RectTransform)canvas.transform;
        Vector3[] corners = new Vector3[4];
        ((RectTransform)card.transform).GetWorldCorners(corners);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, (corners[1] + corners[2]) / 2f, null, out Vector2 cardTop);
        dock.GetWorldCorners(corners);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, corners[1], null, out Vector2 dockTop);
        tooltip.gameObject.SetActive(true);
        LayoutRebuilder.ForceRebuildLayoutImmediate(tooltip);
        float halfWidth = tooltip.rect.width / 2f;
        float edge = canvasRect.rect.width / 2f - 12f;
        tooltip.anchoredPosition = new Vector2(Mathf.Clamp(cardTop.x, -edge + halfWidth, edge - halfWidth), dockTop.y + 10f);
    }

    private string ShipSheet(Ship ship)
    {
        ShipInfo.Sheet s = ShipInfo.Stats(ship);
        string muted = "#" + ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor);
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.AppendLine($"<size=26><b>{ShipInfo.Name(ship)}</b></size>");
        text.AppendLine($"<color={muted}>{ShipInfo.CategoryName(ShipInfo.CategoryOf(ship))}  ·  {ShipInfo.Role(ship)}</color>");
        text.AppendLine("<size=8> </size>");
        void Stat(string label, string value) => text.AppendLine($"<color={muted}>{label}</color><pos=48%>{value}");
        if (s.craft > 0) Stat("Craft", s.craft.ToString());
        Stat("Hull", s.hull.ToString("#,0"));
        if (s.shields > 0f) Stat("Shields", s.shields.ToString("#,0"));
        Stat("Firepower", s.firepower.ToString("#,0"));
        if (s.range > 0f) Stat("Range", s.range.ToString("0"));
        Stat("Speed", s.speed.ToString("0.#"));
        if (!string.IsNullOrEmpty(s.missiles)) Stat(s.missiles.Contains("torpedo") ? "Torpedoes" : "Missiles", s.missiles);
        if (s.pointDefence > 0) Stat("Point defence", s.pointDefence + (ship.GetComponent<ShieldGenerator>() != null ? " beams" : " CIWS"));
        if (s.squadrons > 0) Stat("Hangar", s.squadrons + " squadrons");
        text.AppendLine("<size=8> </size>");
        Stat("Cost", $"${ship.cost}");
        Stat("Manpower", ship.populationCost.ToString());
        Stat("Build time", ShipInfo.Time(BuildTime(ship)));
        return text.ToString().TrimEnd();
    }

    private string RegimentSheet(RegimentType type)
    {
        string muted = "#" + ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor);
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.AppendLine($"<size=26><b>{type.DisplayName}</b></size>");
        text.AppendLine($"<color={muted}>{BuildCard.RegimentRole(type)}  ·  {GroundBuildings.Name(GroundBuildings.TrainedAt(type))}</color>");
        if (!string.IsNullOrEmpty(type.description)) text.AppendLine($"<size=15>{type.description}</size>");
        text.AppendLine("<size=8> </size>");
        void Stat(string label, string value) => text.AppendLine($"<color={muted}>{label}</color><pos=48%>{value}");
        Stat("Strength", type.power.ToString("0"));
        Stat("Squad", $"{type.squadSize} x {type.modelHealth:0} health");
        Stat("Damage", $"{type.damage / Mathf.Max(0.1f, type.fireInterval):0.#} a second");
        Stat("Range", type.range.ToString("0"));
        Stat("Speed", type.speed.ToString("0.#"));
        if (type.armor > 0f) Stat("Armour", $"{type.armor * 100f:0}%");
        if (type.carryCapacity > 0) Stat("Carries", $"{type.carryCapacity} squads");
        if (type.abilities != null && type.abilities.Length > 0) Stat("Abilities", string.Join(", ", type.abilities.Where(a => a != GroundAbility.None)));
        text.AppendLine("<size=8> </size>");
        Stat("Cost", $"${type.cost}");
        Stat("Manpower", "None");
        Stat("Train time", ShipInfo.Time(GroundWar.TrainTime(Builder, type)));
        return text.ToString().TrimEnd();
    }

    public void HideTooltip(BuildCard card)
    {
        if (card != tooltipCard || tooltip == null) return;
        tooltipCard = null;
        tooltip.gameObject.SetActive(false);
    }
}
