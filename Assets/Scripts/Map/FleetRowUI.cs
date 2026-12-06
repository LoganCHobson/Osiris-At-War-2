using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class FleetRowUI : MonoBehaviour, IDropHandler
{
    public GalacticFleet Fleet { get; private set; }

    public TMP_Text heading;
    public TMP_Text empty;
    public TMP_Text owner;
    public TMP_Text summary;
    public TMP_Text status;
    public GameObject ships;
    public RectTransform tiles;

    private FleetPanel panel;
    private Planet planet;
    private int slot;
    private float nextStatusAt;

    public static FleetRowUI Create(FleetRowUI prefab, Transform parent, GalacticFleet fleet, Planet forPlanet, int forSlot, FleetPanel owningPanel, bool canSplitInto)
    {
        FleetRowUI row = Instantiate(prefab, parent, false);
        row.name = $"Lane {forSlot + 1}";
        row.Fleet = fleet;
        row.planet = forPlanet;
        row.slot = forSlot;
        row.panel = owningPanel;
        row.Build(canSplitInto);
        return row;
    }

    private void Build(bool canSplitInto)
    {
        heading.text = $"FLEET {slot + 1}";
        bool none = Fleet == null || Fleet.ships.Count == 0;
        empty.gameObject.SetActive(none);
        owner.gameObject.SetActive(!none);
        summary.gameObject.SetActive(!none);
        status.gameObject.SetActive(!none);
        ships.SetActive(!none);
        if (none)
        {
            empty.text = canSplitInto ? "Empty lane\n<size=15><color=#FFFFFF66>Drag ships here to form a new fleet</color></size>" : "Empty lane";
            return;
        }

        Faction faction = Fleet.faction;
        owner.text = faction == null ? "" : (string.IsNullOrEmpty(faction.factionName) ? faction.name : faction.factionName).ToUpperInvariant();
        owner.color = faction != null ? Color.Lerp(faction.color, Color.white, 0.25f) : UIKit.MutedColor;

        int count = Fleet.ships.Count(s => s != null);
        float strength = Fleet.ships.Where(s => s != null).Sum(s => s.combatPower);
        summary.text = $"{count} ship{(count == 1 ? "" : "s")}  <color=#FFFFFF59>·</color>  {strength:0} strength";
        status.text = Status();

        Spawn(Fleet.ships[0], new List<int> { 0 }, true);

        List<ShipEntry> stackShips = new List<ShipEntry>();
        List<List<int>> stackIndices = new List<List<int>>();
        for (int i = 1; i < Fleet.ships.Count; i++)
        {
            ShipEntry ship = Fleet.ships[i];
            int stack = ship == null || ship.IsHero ? -1 : stackShips.FindIndex(s => !s.IsHero && s.type == ship.type);
            if (stack < 0)
            {
                stackShips.Add(Fleet.ships[i]);
                stackIndices.Add(new List<int>());
                stack = stackShips.Count - 1;
            }
            stackIndices[stack].Add(i);
        }

        for (int s = 0; s < stackShips.Count; s++)
        {
            Spawn(stackShips[s], stackIndices[s], false);
        }
    }

    private void Update()
    {
        if (status == null || Fleet == null || Fleet.ships.Count == 0 || Time.unscaledTime < nextStatusAt) return;
        nextStatusAt = Time.unscaledTime + 0.5f;
        status.text = Status();
    }

    private string Status()
    {
        if (Fleet.IsTraveling) return Fleet.Destination != null ? $"Under way to {Fleet.Destination.planetName}" : "Under way";
        if (Fleet.AwaitingBattle) return "Battle pending";
        if (Fleet.IsHolding) return $"Regrouping  {ShipInfo.Time(Fleet.HoldTimeRemaining)}";
        return "In orbit";
    }

    private void Spawn(ShipEntry ship, List<int> indices, bool isLead)
    {
        if (ship == null) return;
        ShipIconDragHandler.Create(panel.TilePrefab, tiles, ship, this, indices, isLead);
    }

    public void OnDrop(PointerEventData eventData)
    {
        if (eventData.pointerDrag == null) return;

        ShipIconDragHandler dragged = eventData.pointerDrag.GetComponent<ShipIconDragHandler>();
        if (dragged != null)
        {
            PlaceShips(dragged, null);
        }
    }

    public void PlaceShips(ShipIconDragHandler dragged, ShipIconDragHandler target)
    {
        if (dragged == null || dragged.SourceRow == null || dragged.SourceRow.Fleet == null) return;

        GalacticFleet sourceFleet = dragged.SourceRow.Fleet;
        bool wholeStack = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        List<int> moving = dragged.TakeIndices(wholeStack && (target == null || !target.IsLead));
        int index = target == null ? -1 : target.FirstIndex;

        GalacticFleet targetFleet = Fleet;
        bool newFleet = targetFleet == null;
        if (newFleet)
        {
            targetFleet = panel.CreateFleetInSlot(planet, slot);
            if (targetFleet == null) return;
            targetFleet.faction = sourceFleet.faction;
        }

        if (sourceFleet.MoveShips(moving, targetFleet, index))
        {
            panel.Refresh();
        }
        else if (newFleet)
        {
            planet.ReleaseSlot(targetFleet);
            Destroy(targetFleet.gameObject);
        }
    }
}
