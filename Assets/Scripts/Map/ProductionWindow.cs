using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ProductionWindow : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;

    private static ProductionWindow instance;

    public static bool IsOpen => instance != null && instance.window != null && instance.window.gameObject.activeSelf;

    private Faction faction;
    private List<FleetDesign> designs = new List<FleetDesign>();
    private int selected = -1;
    private FleetDesign draft = new FleetDesign();

    private List<Planet> destinations = new List<Planet>();
    private List<Planet> yards = new List<Planet>();
    private Planet destination;
    private Planet onlyYard;

    public RectTransform window;
    public PillButtonView hudButton;
    public PillButtonView closeButton;
    public RectTransform designList;
    public PillButtonView newDesignButton;
    public PillButtonView deleteDesignButton;
    public TMP_InputField nameField;
    public RectTransform shipList;
    public TMP_Text totals;
    public PillButtonView saveDesignButton;
    public PillButtonView destinationButton;
    public SelectorView yardCycler;
    public PillButtonView orderButton;
    public PillButtonView keepToppedButton;
    public PillButtonView clearStandingButton;
    public TMP_Text orderResult;
    public TMP_Text standingLabel;
    public RectTransform yardList;
    public PillButtonView designRowPrefab;
    public ProductionShipRow shipRowPrefab;
    public TextRowView yardRowPrefab;

    private static bool PickingDestination => GalacticMapManager.Instance != null && GalacticMapManager.Instance.IsPickingPlanet;
    private readonly List<(Ship ship, TMP_Text count)> shipRows = new List<(Ship, TMP_Text)>();
    private float nextRefreshAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "GalacticMap" || instance != null) return;
        instance = UIPrefabs.Spawn<ProductionWindow>("ProductionWindow");
    }

    public static void Open(Planet destination = null, Planet yard = null)
    {
        if (instance == null) instance = UIPrefabs.Spawn<ProductionWindow>("ProductionWindow");
        if (instance != null) instance.Show(destination, yard);
    }

    public static void Close()
    {
        if (instance != null && instance.window != null) instance.window.gameObject.SetActive(false);
        UIBits.ModalOpen = DefensePlanner.IsOpen;
    }

    private void Awake()
    {
        instance = this;
        hudButton.button.onClick.AddListener(() =>
        {
            if (IsOpen) Close();
            else Show(null, null);
        });
        closeButton.button.onClick.AddListener(Close);
        newDesignButton.button.onClick.AddListener(NewDesign);
        deleteDesignButton.button.onClick.AddListener(DeleteDesign);
        nameField.onEndEdit.AddListener(value =>
        {
            draft.name = string.IsNullOrWhiteSpace(value) ? "Unnamed Fleet" : value.Trim();
        });
        saveDesignButton.button.onClick.AddListener(SaveDesign);
        destinationButton.button.onClick.AddListener(PickDestinationOnMap);
        yardCycler.onChange = i =>
        {
            onlyYard = i > 0 && i - 1 < yards.Count ? yards[i - 1] : null;
            RefreshYards();
            RefreshTotals();
        };
        orderButton.button.onClick.AddListener(Order);
        keepToppedButton.button.onClick.AddListener(SetStandingOrder);
        clearStandingButton.button.onClick.AddListener(ClearStandingOrder);
        window.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        UIBits.ModalOpen = false;
    }

    private void Update()
    {
        if (Keybinds.Down(KeyAction.Production) && !TypingInField())
        {
            if (IsOpen) Close();
            else Show(null, null);
        }
        if (IsOpen && Input.GetKeyDown(KeyCode.Escape))
        {
            UIBits.EscapeConsumedFrame = Time.frameCount;
            Close();
        }
        UIBits.ModalOpen = IsOpen || DefensePlanner.IsOpen || ArmyWindow.IsOpen || PickingDestination;

        if (!IsOpen || Time.unscaledTime < nextRefreshAt) return;
        nextRefreshAt = Time.unscaledTime + RefreshInterval;
        RefreshYards();
        RefreshTotals();
    }

    private static bool TypingInField()
    {
        GameObject focused = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
        return focused != null && focused.GetComponent<TMP_InputField>() != null;
    }

    private static Faction PlayerFaction()
    {
        Planet owned = Planet.All.Find(p => p != null && p.owner != null && p.owner.isPlayerFaction);
        if (owned != null) return owned.owner;
        GalacticFleet fleet = GalacticFleet.All.Find(f => f != null && f.faction != null && f.faction.isPlayerFaction);
        return fleet != null ? fleet.faction : null;
    }

    private void Show(Planet preferredDestination, Planet preferredYard)
    {
        faction = PlayerFaction();
        if (faction == null) return;

        designs = FleetDesigns.Load(faction);
        if (selected >= designs.Count) selected = -1;
        if (selected < 0) draft = designs.Count > 0 ? designs[0].Clone() : new FleetDesign();
        if (selected < 0 && designs.Count > 0) selected = 0;

        destinations = Planet.All.Where(p => p != null && p.owner == faction).OrderBy(p => p.planetName).ToList();
        yards = ProductionOrders.Shipyards(faction);

        destination = preferredDestination != null && destinations.Contains(preferredDestination) ? preferredDestination
            : destination != null && destinations.Contains(destination) ? destination
            : destinations.FirstOrDefault(p => p.hasCapitalShipyard) ?? destinations.FirstOrDefault();
        onlyYard = preferredYard != null && yards.Contains(preferredYard) ? preferredYard : null;

        window.gameObject.SetActive(true);
        UIBits.ModalOpen = true;
        orderResult.text = "";
        RebuildDesignList();
        RebuildShipList();
        RefreshOrderControls();
        RefreshYards();
        RefreshTotals();
    }

    private void RebuildDesignList()
    {
        UIBits.Clear(designList);
        for (int i = 0; i < designs.Count; i++)
        {
            int index = i;
            FleetDesign design = designs[i];
            PillButtonView button = Instantiate(designRowPrefab, designList, false);
            button.label.text = $"{design.name}  ({design.ShipCount})";
            button.button.onClick.AddListener(() => SelectDesign(index));
            button.background.color = index == selected ? UIBits.Selected : UIKit.RowColor;
        }
    }

    private void SelectDesign(int index)
    {
        selected = index;
        draft = designs[index].Clone();
        orderResult.text = "";
        RebuildDesignList();
        RebuildShipList();
        RefreshTotals();
    }

    private void NewDesign()
    {
        selected = -1;
        draft = new FleetDesign { name = $"Fleet {designs.Count + 1}" };
        RebuildDesignList();
        RebuildShipList();
        RefreshTotals();
    }

    private void SaveDesign()
    {
        if (draft.ShipCount == 0)
        {
            orderResult.text = "Add some ships to the design first.";
            return;
        }

        if (selected >= 0 && selected < designs.Count) designs[selected] = draft.Clone();
        else
        {
            designs.Add(draft.Clone());
            selected = designs.Count - 1;
        }
        FleetDesigns.Save(faction, designs);
        orderResult.text = $"Saved \"{draft.name}\".";
        RebuildDesignList();
    }

    private void DeleteDesign()
    {
        if (selected < 0 || selected >= designs.Count) return;
        designs.RemoveAt(selected);
        FleetDesigns.Save(faction, designs);
        selected = designs.Count > 0 ? 0 : -1;
        draft = selected >= 0 ? designs[0].Clone() : new FleetDesign();
        RebuildDesignList();
        RebuildShipList();
        RefreshTotals();
    }

    private void RebuildShipList()
    {
        nameField.SetTextWithoutNotify(draft.name);
        UIBits.Clear(shipList);
        shipRows.Clear();
        if (faction == null) return;

        foreach (Ship ship in faction.Buildable)
        {
            ProductionShipRow row = Instantiate(shipRowPrefab, shipList, false);
            row.name = ship.name;
            row.icon.sprite = ship.IconSprite;
            row.icon.enabled = row.icon.sprite != null;
            row.title.text = $"{ShipInfo.Name(ship)}\n<size=13><color=#{ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor)}>${ship.cost}  ·  {ship.populationCost} MP  ·  {ShipInfo.Time(faction.BuildTime(ship))}</color></size>";
            Ship captured = ship;
            row.minus.button.onClick.AddListener(() => Adjust(captured, -1));
            row.plus.button.onClick.AddListener(() => Adjust(captured, 1));
            TMP_Text count = row.count;
            shipRows.Add((ship, count));
        }
        RefreshCounts();
    }

    private void Adjust(Ship ship, int delta)
    {
        int step = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 5 : 1;
        draft.SetCount(ship, Mathf.Max(0, draft.Count(ship) + delta * step));
        RefreshCounts();
        RefreshTotals();
    }

    private void RefreshCounts()
    {
        foreach ((Ship ship, TMP_Text count) in shipRows)
        {
            int n = draft.Count(ship);
            count.text = n.ToString();
            count.color = n > 0 ? UIKit.Accent : UIKit.MutedColor;
        }
    }

    private void RefreshTotals()
    {
        if (faction == null) return;
        int credits = GalacticState.Instance != null ? GalacticState.Instance.GetCurrency(faction) : 0;
        int freeManpower = Manpower.Free(faction);
        string Warn(bool bad, string text) => bad ? $"<color=#FF7766>{text}</color>" : text;
        totals.text = $"{draft.ShipCount} ships   ·   {Warn(draft.Cost > credits, $"${draft.Cost:#,0}")} of ${credits:#,0}   ·   {Warn(draft.Manpower > freeManpower, $"{draft.Manpower} MP")} of {freeManpower} free";

        bool canOrder = draft.ShipCount > 0 && destination != null && (onlyYard != null || yards.Count > 0);
        orderButton.Set(onlyYard != null ? $"BUILD AT {onlyYard.planetName.ToUpperInvariant()}" : "ORDER FLEET", canOrder);
    }

    private void RefreshOrderControls()
    {
        string where = destination != null ? destination.planetName + (destination.hasCapitalShipyard ? "  (shipyard)" : "") : "none";
        destinationButton.Set($"DELIVER TO:  {where}   -   PICK ON MAP", true);

        List<string> yardOptions = new List<string> { $"All shipyards ({yards.Count})" };
        yardOptions.AddRange(yards.Select(y => y.planetName));
        yardCycler.SetOptions(yardOptions, onlyYard != null ? yards.IndexOf(onlyYard) + 1 : 0);
    }

    private void PickDestinationOnMap()
    {
        GalacticMapManager map = GalacticMapManager.Instance;
        if (map == null) return;
        window.gameObject.SetActive(false);
        map.BeginPlanetPick("Click a planet to deliver to:", p => p.owner == faction, picked =>
        {
            destination = picked;
            if (!destinations.Contains(picked)) destinations.Add(picked);
            ReopenAfterPick();
        }, ReopenAfterPick);
    }

    private void ReopenAfterPick()
    {
        window.gameObject.SetActive(true);
        UIBits.ModalOpen = true;
        RefreshOrderControls();
        RefreshTotals();
    }

    private void Order()
    {
        if (faction == null || destination == null || draft.ShipCount == 0) return;

        List<Planet> building = onlyYard != null ? new List<Planet> { onlyYard } : null;
        ProductionOrders.Result result = ProductionOrders.Order(faction, draft, destination, building);

        string where = onlyYard != null ? onlyYard.planetName : $"{yards.Count} shipyard{(yards.Count == 1 ? "" : "s")}";
        orderResult.text = result.queued == result.requested
            ? $"Ordered {result.queued} ships across {where}, delivering to {destination.planetName}."
            : $"Ordered {result.queued} of {result.requested} ships - {result.stoppedBecause}.";
        RefreshYards();
        RefreshTotals();
    }

    private void SetStandingOrder()
    {
        if (destination == null || draft.ShipCount == 0)
        {
            orderResult.text = "Pick a destination and put some ships in the design first.";
            return;
        }
        StandingOrders.Set(destination, draft);
        orderResult.text = $"{destination.planetName} will be kept topped up to '{draft.name}' from every shipyard.";
        RefreshStanding();
    }

    private void ClearStandingOrder()
    {
        if (destination == null) return;
        StandingOrders.Clear(destination);
        orderResult.text = $"Standing order for {destination.planetName} cleared.";
        RefreshStanding();
    }

    private void RefreshStanding()
    {
        if (standingLabel == null) return;
        FleetDesign standing = StandingOrders.For(destination);
        standingLabel.text = standing == null ? "No standing order here"
            : $"Standing order: <color=#8EE59A>{standing.name}</color> ({standing.ShipCount} ships)";
    }

    private void RefreshYards()
    {
        RefreshStanding();
        if (faction == null) return;
        UIBits.Clear(yardList);

        foreach (Planet yard in ProductionOrders.Shipyards(faction))
        {
            TextRowView row = Instantiate(yardRowPrefab, yardList, false);
            row.name = yard.planetName;
            row.background.color = yard == onlyYard ? UIBits.Selected : UIKit.RowColor;

            List<ShipBuildOrder> queue = yard.shipBuildQueue;
            string muted = "#" + ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor);
            string now = queue.Count == 0 ? $"<color={muted}>Idle</color>" : $"{ShipInfo.Name(queue[0].ship)}  {ShipInfo.Time(queue[0].remainingTime)}";
            string deliveries = string.Join(", ", queue.Where(o => !string.IsNullOrEmpty(o.deliverTo)).GroupBy(o => o.deliverTo).Select(g => $"{g.Count()} to {g.Key}"));
            string detail = queue.Count <= 1 ? "" : $"  ·  +{queue.Count - 1} queued, {ShipInfo.Time(ProductionOrders.QueueTime(yard))} total";
            if (deliveries.Length > 0) detail += $"  ·  {deliveries}";

            row.label.text = $"<b>{yard.planetName}</b>   {now}\n<size=13><color={muted}>{detail.TrimStart(' ', '·')}</color></size>";
        }

        if (ProductionOrders.Shipyards(faction).Count == 0)
        {
            TextRowView none = Instantiate(yardRowPrefab, yardList, false);
            none.Set("NO SHIPYARDS - BUILD A CAPITAL SHIPYARD FIRST", 15f, new Color(1f, 0.45f, 0.4f), 26f, false);
        }
    }
}
