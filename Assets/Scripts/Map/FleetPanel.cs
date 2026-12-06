using System.Collections.Generic;
using UnityEngine;

public class FleetPanel : MonoBehaviour
{
    public static FleetPanel Instance;

    public GameObject panelRoot;
    public GameObject newFleetPrefab;

    public ShipIconDragHandler TilePrefab => view.tilePrefab;

    public bool IsOpen => band != null && band.gameObject.activeSelf;

    private readonly List<FleetRowUI> spawnedRows = new List<FleetRowUI>();
    private Planet currentPlanet;
    private FleetPanelView view;
    private RectTransform band;
    private RectTransform lanes;

    private void Awake()
    {
        Instance = this;
        if (panelRoot != null) panelRoot.SetActive(false);
        view = UIPrefabs.Spawn<FleetPanelView>("FleetPanel");
        band = view.band;
        lanes = view.lanes;
        band.gameObject.SetActive(false);
    }

    public void Show(Planet planet)
    {
        currentPlanet = planet;
        Refresh();
    }

    public void Hide()
    {
        currentPlanet = null;
        Clear();
        band.gameObject.SetActive(false);
    }

    public void Refresh()
    {
        Clear();
        if (currentPlanet == null)
        {
            band.gameObject.SetActive(false);
            return;
        }

        bool mine = currentPlanet.owner != null && currentPlanet.owner.isPlayerFaction;
        bool anyFleet = false;
        for (int slot = 0; slot < Planet.FleetSlotCount; slot++)
        {
            GalacticFleet fleet = currentPlanet.GetFleetInSlot(slot);
            if (fleet != null && !fleet.IsRevealed) fleet = null;
            anyFleet |= fleet != null && fleet.ships.Count > 0;

            if (slot > 0) Instantiate(view.dividerPrefab, lanes, false);
            spawnedRows.Add(FleetRowUI.Create(view.lanePrefab, lanes, fleet, currentPlanet, slot, this, mine));
        }

        band.gameObject.SetActive(mine || anyFleet);
    }

    private void Clear()
    {
        foreach (Transform child in lanes) Destroy(child.gameObject);
        spawnedRows.Clear();
    }

    public GalacticFleet CreateFleetInSlot(Planet planet, int slot)
    {
        if (newFleetPrefab == null)
        {
            Debug.LogWarning("FleetPanel.newFleetPrefab is not assigned - can't create a new fleet from an empty lane.");
            return null;
        }

        GameObject obj = Instantiate(newFleetPrefab, planet.GetSlotPosition(slot), Quaternion.identity);
        obj.name = $"Fleet_{planet.planetName}_{System.Guid.NewGuid().ToString("N").Substring(0, 8)}";
        GalacticFleet fleet = obj.GetComponent<GalacticFleet>();
        if (fleet == null)
        {
            Destroy(obj);
            return null;
        }

        fleet.ships.Clear();
        fleet.currentPlanet = planet;
        planet.ForceClaimSlot(fleet, slot);
        return fleet;
    }
}
