using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ArmyWindow : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;

    private static ArmyWindow instance;

    public static bool IsOpen => instance != null && instance.window != null && instance.window.gameObject.activeSelf;

    private Faction faction;
    private List<ArmyDesign> designs = new List<ArmyDesign>();
    private int selected = -1;
    private ArmyDesign draft = new ArmyDesign();
    private List<Planet> worlds = new List<Planet>();
    private Planet destination;
    private Planet onlyWorld;

    public RectTransform window;
    public PillButtonView hudButton;
    public PillButtonView closeButton;
    public RectTransform designList;
    public PillButtonView newDesignButton;
    public PillButtonView deleteDesignButton;
    public TMP_InputField nameField;
    public RectTransform regimentList;
    public TMP_Text totals;
    public PillButtonView saveDesignButton;
    public PillButtonView destinationButton;
    public SelectorView worldCycler;
    public PillButtonView orderButton;
    public TMP_Text orderResult;
    public RectTransform worldList;
    public PillButtonView designRowPrefab;
    public ProductionShipRow regimentRowPrefab;
    public TextRowView worldRowPrefab;

    private static bool PickingDestination => GalacticMapManager.Instance != null && GalacticMapManager.Instance.IsPickingPlanet;
    private readonly List<(RegimentType type, TMP_Text count)> rows = new List<(RegimentType, TMP_Text)>();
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
        instance = UIPrefabs.Spawn<ArmyWindow>("ArmyWindow");
    }

    public static void Open(Planet destination = null, Planet world = null)
    {
        if (instance == null) instance = UIPrefabs.Spawn<ArmyWindow>("ArmyWindow");
        if (instance != null) instance.Show(destination, world);
    }

    public static void Close()
    {
        if (instance != null && instance.window != null) instance.window.gameObject.SetActive(false);
        UIBits.ModalOpen = ProductionWindow.IsOpen || DefensePlanner.IsOpen;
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
        nameField.onEndEdit.AddListener(value => draft.name = string.IsNullOrWhiteSpace(value) ? "Unnamed Army" : value.Trim());
        saveDesignButton.button.onClick.AddListener(SaveDesign);
        destinationButton.button.onClick.AddListener(PickDestinationOnMap);
        worldCycler.onChange = i =>
        {
            onlyWorld = i > 0 && i - 1 < worlds.Count ? worlds[i - 1] : null;
            RefreshWorlds();
            RefreshTotals();
        };
        orderButton.button.onClick.AddListener(Order);
        window.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (Keybinds.Down(KeyAction.Armies) && !TypingInField() && !ProductionWindow.IsOpen)
        {
            if (IsOpen) Close();
            else Show(null, null);
        }
        if (IsOpen && Input.GetKeyDown(KeyCode.Escape))
        {
            UIBits.EscapeConsumedFrame = Time.frameCount;
            Close();
        }
        if (IsOpen) UIBits.ModalOpen = true;

        if (!IsOpen || Time.unscaledTime < nextRefreshAt) return;
        nextRefreshAt = Time.unscaledTime + RefreshInterval;
        RefreshWorlds();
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

    private void Show(Planet preferredDestination, Planet preferredWorld)
    {
        if (PickingDestination) return;
        faction = PlayerFaction();
        if (faction == null) return;
        if (ProductionWindow.IsOpen) ProductionWindow.Close();

        designs = ArmyDesigns.Load(faction);
        if (selected >= designs.Count) selected = -1;
        if (selected < 0) draft = designs.Count > 0 ? designs[0].Clone() : new ArmyDesign();
        if (selected < 0 && designs.Count > 0) selected = 0;

        worlds = ArmyOrders.TrainingWorlds(faction);
        List<Planet> owned = Planet.All.Where(p => p != null && p.owner == faction).ToList();
        destination = preferredDestination != null && owned.Contains(preferredDestination) ? preferredDestination
            : destination != null && owned.Contains(destination) ? destination
            : worlds.FirstOrDefault() ?? owned.FirstOrDefault();
        onlyWorld = preferredWorld != null && worlds.Contains(preferredWorld) ? preferredWorld : null;

        window.gameObject.SetActive(true);
        UIBits.ModalOpen = true;
        orderResult.text = "";
        RebuildDesignList();
        RebuildRegimentList();
        RefreshOrderControls();
        RefreshWorlds();
        RefreshTotals();
    }

    private void RebuildDesignList()
    {
        UIBits.Clear(designList);
        for (int i = 0; i < designs.Count; i++)
        {
            int index = i;
            ArmyDesign design = designs[i];
            PillButtonView button = Instantiate(designRowPrefab, designList, false);
            button.label.text = $"{design.name}  ({design.RegimentCount})";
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
        RebuildRegimentList();
        RefreshTotals();
    }

    private void NewDesign()
    {
        selected = -1;
        draft = new ArmyDesign { name = $"Army {designs.Count + 1}" };
        RebuildDesignList();
        RebuildRegimentList();
        RefreshTotals();
    }

    private void SaveDesign()
    {
        if (draft.RegimentCount == 0)
        {
            orderResult.text = "Add some regiments to the design first.";
            return;
        }
        if (selected >= 0 && selected < designs.Count) designs[selected] = draft.Clone();
        else
        {
            designs.Add(draft.Clone());
            selected = designs.Count - 1;
        }
        ArmyDesigns.Save(faction, designs);
        orderResult.text = $"Saved \"{draft.name}\".";
        RebuildDesignList();
    }

    private void DeleteDesign()
    {
        if (selected < 0 || selected >= designs.Count) return;
        designs.RemoveAt(selected);
        ArmyDesigns.Save(faction, designs);
        selected = designs.Count > 0 ? 0 : -1;
        draft = selected >= 0 ? designs[0].Clone() : new ArmyDesign();
        RebuildDesignList();
        RebuildRegimentList();
        RefreshTotals();
    }

    private void RebuildRegimentList()
    {
        nameField.SetTextWithoutNotify(draft.name);
        UIBits.Clear(regimentList);
        rows.Clear();
        if (faction == null) return;

        string muted = ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor);
        foreach (RegimentType type in GroundRoster.Trainable(faction).Where(t => !t.commander))
        {
            ProductionShipRow row = Instantiate(regimentRowPrefab, regimentList, false);
            row.name = type.name;
            row.icon.enabled = false;
            row.title.text = $"{type.DisplayName}\n<size=13><color=#{muted}>${type.cost}  ·  {type.role}  ·  {ShipInfo.Time(GroundWar.TrainTime(faction, type))}  ·  {GroundBuildings.Name(GroundBuildings.TrainedAt(type))}</color></size>";
            RegimentType captured = type;
            row.minus.button.onClick.AddListener(() => Adjust(captured, -1));
            row.plus.button.onClick.AddListener(() => Adjust(captured, 1));
            rows.Add((type, row.count));
        }
        RefreshCounts();
    }

    private void Adjust(RegimentType type, int delta)
    {
        int step = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 5 : 1;
        draft.SetCount(type, Mathf.Max(0, draft.Count(type) + delta * step));
        RefreshCounts();
        RefreshTotals();
    }

    private void RefreshCounts()
    {
        foreach ((RegimentType type, TMP_Text count) in rows)
        {
            int n = draft.Count(type);
            count.text = n.ToString();
            count.color = n > 0 ? UIKit.Accent : UIKit.MutedColor;
        }
    }

    private void RefreshTotals()
    {
        if (faction == null) return;
        int credits = GalacticState.Instance != null ? GalacticState.Instance.GetCurrency(faction) : 0;
        string cost = draft.Cost > credits ? $"<color=#FF7766>${draft.Cost:#,0}</color>" : $"${draft.Cost:#,0}";
        totals.text = $"{draft.RegimentCount} regiments   ·   {cost} of ${credits:#,0}   ·   power {draft.Power:0}";
        bool canOrder = draft.RegimentCount > 0 && destination != null && (onlyWorld != null || worlds.Count > 0);
        orderButton.Set(onlyWorld != null ? $"TRAIN AT {onlyWorld.planetName.ToUpperInvariant()}" : "ORDER ARMY", canOrder);
    }

    private void RefreshOrderControls()
    {
        string where = destination != null ? destination.planetName : "none";
        destinationButton.Set($"DELIVER TO:  {where}   -   PICK ON MAP", true);
        List<string> options = new List<string> { $"All training worlds ({worlds.Count})" };
        options.AddRange(worlds.Select(w => w.planetName));
        worldCycler.SetOptions(options, onlyWorld != null ? worlds.IndexOf(onlyWorld) + 1 : 0);
    }

    private void PickDestinationOnMap()
    {
        GalacticMapManager map = GalacticMapManager.Instance;
        if (map == null) return;
        window.gameObject.SetActive(false);
        map.BeginPlanetPick("Click a world to send the army to:", p => p.owner == faction, picked =>
        {
            destination = picked;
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
        if (faction == null || destination == null || draft.RegimentCount == 0) return;
        List<Planet> training = onlyWorld != null ? new List<Planet> { onlyWorld } : null;
        ArmyOrders.Result result = ArmyOrders.Order(faction, draft, destination, training);
        orderResult.text = result.queued == result.requested
            ? $"Training {result.queued} regiments, shipping to {destination.planetName} by transport."
            : $"Training {result.queued} of {result.requested} regiments - {result.stoppedBecause}.";
        RefreshWorlds();
        RefreshTotals();
    }

    private void RefreshWorlds()
    {
        if (faction == null) return;
        UIBits.Clear(worldList);
        string muted = "#" + ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor);
        foreach (Planet world in ArmyOrders.TrainingWorlds(faction))
        {
            TextRowView row = Instantiate(worldRowPrefab, worldList, false);
            row.name = world.planetName;
            row.background.color = world == onlyWorld ? UIBits.Selected : UIKit.RowColor;
            List<RegimentOrder> queue = world.regimentQueue;
            string now = queue.Count == 0 ? $"<color={muted}>Idle</color>" : $"{queue[0].type.DisplayName}  {ShipInfo.Time(queue[0].remainingTime)}";
            string deliveries = string.Join(", ", queue.Where(o => !string.IsNullOrEmpty(o.deliverTo)).GroupBy(o => o.deliverTo).Select(g => $"{g.Count()} to {g.Key}"));
            string detail = queue.Count <= 1 ? "" : $"+{queue.Count - 1} queued, {ShipInfo.Time(ArmyOrders.QueueTime(world))} total";
            if (deliveries.Length > 0) detail += (detail.Length > 0 ? "  ·  " : "") + deliveries;
            row.label.text = $"<b>{world.planetName}</b>   {now}\n<size=13><color={muted}>{detail}</color></size>";
        }
        if (worlds.Count == 0)
        {
            TextRowView none = Instantiate(worldRowPrefab, worldList, false);
            none.Set("NO TRAINING WORLDS - BUILD BARRACKS OR A FACTORY FIRST", 15f, new Color(1f, 0.45f, 0.4f), 26f, false);
        }
    }
}
