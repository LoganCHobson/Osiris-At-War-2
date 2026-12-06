using System.Linq;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public class SelectionBar : MonoBehaviour
{
    public const float TileWidth = 58f;
    public const float TileHeight = 66f;
    public const float Spacing = 4f;
    public const int MaxColumns = 16;
    private const int MaxRows = 3;
    private const float RefreshInterval = 0.15f;

    private static readonly Color HullHigh = new Color(0.35f, 0.95f, 0.45f);
    private static readonly Color HullLow = new Color(1f, 0.3f, 0.25f);

    public RectTransform panel;
    public RectTransform grid;
    public TMP_Text header;
    public SelectionTile tilePrefab;

    private PlayerSpaceManager manager;
    private readonly List<SelectionTile> tiles = new List<SelectionTile>();
    private readonly List<SpaceUnit> shown = new List<SpaceUnit>();
    private readonly List<Squad> squads = new List<Squad>();
    private const int GroundColumns = 8;
    private float nextRefreshAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if ((scene.name != "BattleScene" && scene.name != "GroundBattle") || FindFirstObjectByType<SelectionBar>() != null) return;
        UIPrefabs.Spawn<SelectionBar>("SelectionBar");
    }

    private void Awake()
    {
        panel.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (GroundSelection.Instance != null)
        {
            if (Time.unscaledTime < nextRefreshAt) return;
            nextRefreshAt = Time.unscaledTime + RefreshInterval;
            RefreshGround(GroundSelection.Instance);
            return;
        }
        if (manager == null)
        {
            manager = PlayerSpaceManager.Instance != null ? PlayerSpaceManager.Instance : FindFirstObjectByType<PlayerSpaceManager>();
            if (manager == null) return;
        }

        if (Time.unscaledTime < nextRefreshAt) return;
        nextRefreshAt = Time.unscaledTime + RefreshInterval;
        Refresh();
    }

    private void Refresh()
    {
        shown.Clear();
        foreach (SpaceUnit unit in manager.selectedUnits)
        {
            UnitHealthManager health = unit != null ? unit.GetComponent<UnitHealthManager>() : null;
            if (health != null && !health.IsDead) shown.Add(unit);
        }

        bool visible = shown.Count > 0 && !PlayerSpaceManager.PlayerRetreating;
        if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
        if (!visible) return;

        shown.Sort((a, b) => string.CompareOrdinal(ClassName(a), ClassName(b)));

        int capacity = MaxColumns * MaxRows;
        bool overflow = shown.Count > capacity;
        int tileCount = overflow ? capacity : shown.Count;
        while (tiles.Count < tileCount) tiles.Add(CreateTile(tiles.Count));

        for (int i = 0; i < tiles.Count; i++)
        {
            SelectionTile tile = tiles[i];
            bool active = i < tileCount;
            if (tile.gameObject.activeSelf != active) tile.gameObject.SetActive(active);
            if (!active) continue;

            if (overflow && i == tileCount - 1)
            {
                ShowOverflow(tile, shown.Count - (capacity - 1));
                continue;
            }
            ShowUnit(tile, shown[i]);
        }

        int columns = Mathf.Min(MaxColumns, tileCount);
        int rows = Mathf.CeilToInt(tileCount / (float)MaxColumns);
        panel.sizeDelta = new Vector2(Mathf.Max(220f, columns * (TileWidth + Spacing) - Spacing + 16f), rows * (TileHeight + Spacing) - Spacing + 46f);
        int ready = shown.Count(u => u.TryGetComponent(out ShipAbility a) && a.Ready);
        string abilities = ready > 0 ? $"   <color=#8EE59A>B: {ready} abilit{(ready == 1 ? "y" : "ies")} ready</color>" : "";
        header.richText = true;
        header.text = (shown.Count == 1 ? DisplayName(shown[0]) : $"{shown.Count} SELECTED") + abilities;
    }

    private void RefreshGround(GroundSelection selection)
    {
        squads.Clear();
        squads.AddRange(selection.selected.Where(s => s != null && s.Alive));
        GroundBattleManager battle = GroundBattleManager.Instance;
        bool visible = squads.Count > 0 && battle != null && !battle.Over && !battle.Replaying;
        if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
        if (!visible) return;
        panel.anchoredPosition = new Vector2(0f, 18f);

        squads.Sort((a, b) => string.CompareOrdinal(a.type.DisplayName, b.type.DisplayName));
        int capacity = GroundColumns * MaxRows;
        bool overflow = squads.Count > capacity;
        int tileCount = overflow ? capacity : squads.Count;
        while (tiles.Count < tileCount) tiles.Add(CreateTile(tiles.Count));

        for (int i = 0; i < tiles.Count; i++)
        {
            SelectionTile tile = tiles[i];
            bool active = i < tileCount;
            if (tile.gameObject.activeSelf != active) tile.gameObject.SetActive(active);
            if (!active) continue;
            if (overflow && i == tileCount - 1)
            {
                ShowOverflow(tile, squads.Count - (capacity - 1));
                tile.squad = null;
                continue;
            }
            ShowSquad(tile, squads[i]);
        }

        int columns = Mathf.Min(GroundColumns, tileCount);
        int rows = Mathf.CeilToInt(tileCount / (float)GroundColumns);
        panel.sizeDelta = new Vector2(Mathf.Max(220f, columns * (TileWidth + Spacing) - Spacing + 16f), rows * (TileHeight + Spacing) - Spacing + 46f);
        int ready = squads.Count(s => s.AbilityReady(0));
        string abilities = ready > 0 ? $"   <color=#8EE59A>{Keybinds.KeyName(Keybinds.Get(KeyAction.Ability))}: {ready} abilit{(ready == 1 ? "y" : "ies")} ready</color>" : "";
        header.richText = true;
        header.text = (squads.Count == 1 ? squads[0].Label : $"{squads.Count} SQUADS SELECTED") + abilities;
    }

    private void ShowSquad(SelectionTile tile, Squad squad)
    {
        tile.unit = null;
        tile.squad = squad;
        tile.bar = this;
        tile.icon.gameObject.SetActive(false);
        tile.hullFill.parent.gameObject.SetActive(true);
        tile.overflow.gameObject.SetActive(true);
        tile.overflow.text = BuildCard.Glyph(squad.type);
        tile.height.gameObject.SetActive(squad.Garrisoned);
        if (squad.Garrisoned) tile.height.text = "IN";
        float strength = squad.Strength;
        tile.hullFill.anchorMax = new Vector2(strength, 1f);
        tile.hullImage.color = Color.Lerp(HullLow, HullHigh, strength);
    }

    public void Clicked(Squad squad, PointerEventData.InputButton button)
    {
        GroundSelection selection = GroundSelection.Instance;
        if (squad == null || selection == null) return;
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (button == PointerEventData.InputButton.Right || shift) selection.Deselect(squad);
        else if (ctrl) selection.SelectOnly(squads.Where(s => s.type == squad.type));
        else selection.SelectOnly(new[] { squad });
        nextRefreshAt = 0f;
    }

    private void ShowUnit(SelectionTile tile, SpaceUnit unit)
    {
        UnitHealthManager health = unit.GetComponent<UnitHealthManager>();
        Ship ship = health != null ? health.sourceShip : null;

        tile.overflow.gameObject.SetActive(false);
        tile.icon.gameObject.SetActive(true);
        tile.hullFill.parent.gameObject.SetActive(true);
        tile.unit = unit;
        tile.squad = null;
        tile.bar = this;

        Sprite sprite = ship != null && unit.GetComponent<Squadron>() == null ? ship.IconSprite : null;
        if (sprite == null && unit.GetComponent<Squadron>() != null) sprite = SquadronGlyphs.For(ship != null ? ship.fleetRole : FleetRole.Fighter);
        tile.icon.sprite = sprite;
        tile.icon.color = sprite != null ? Color.white : new Color(1f, 1f, 1f, 0.2f);

        ShipAltitude altitude = unit.GetComponent<ShipAltitude>();
        tile.height.gameObject.SetActive(altitude != null && Mathf.Abs(altitude.Altitude) >= 1f);
        if (altitude != null) tile.height.text = altitude.Altitude.ToString("+0;-0");

        float hull = health != null && health.maxHealth > 0f ? Mathf.Clamp01(health.currentHealth / health.maxHealth) : 1f;
        tile.hullFill.anchorMax = new Vector2(hull, 1f);
        tile.hullImage.color = Color.Lerp(HullLow, HullHigh, hull);
    }

    private static void ShowOverflow(SelectionTile tile, int hidden)
    {
        tile.icon.gameObject.SetActive(false);
        tile.hullFill.parent.gameObject.SetActive(false);
        tile.overflow.gameObject.SetActive(true);
        tile.height.gameObject.SetActive(false);
        tile.overflow.text = $"+{hidden}";
        tile.unit = null;
    }

    private SelectionTile CreateTile(int index)
    {
        SelectionTile tile = Instantiate(tilePrefab, grid, false);
        tile.name = $"Tile{index}";
        return tile;
    }

    private static string DisplayName(SpaceUnit unit)
    {
        UnitHealthManager health = unit != null ? unit.GetComponent<UnitHealthManager>() : null;
        ShipEntry entry = health != null ? health.entry : null;
        string rank = entry != null && entry.Rank > Veterancy.Rank.Green ? $"  ·  {Veterancy.Title(entry.Rank)}" : "";
        return entry != null && !string.IsNullOrEmpty(entry.shipName) ? $"{entry.shipName}  ·  {ClassName(unit)}{rank}" : ClassName(unit);
    }

    private static string ClassName(SpaceUnit unit)
    {
        UnitHealthManager health = unit != null ? unit.GetComponent<UnitHealthManager>() : null;
        return health != null && health.sourceShip != null ? ShipInfo.Name(health.sourceShip) : unit != null ? unit.shipType.ToString() : "";
    }

    public void Clicked(SpaceUnit unit, PointerEventData.InputButton button)
    {
        if (unit == null || manager == null) return;

        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

        if (button == PointerEventData.InputButton.Right || shift)
        {
            manager.DeselectUnit(unit);
        }
        else if (ctrl)
        {
            string wanted = ClassName(unit);
            manager.SelectOnly(new List<SpaceUnit>(shown).FindAll(u => ClassName(u) == wanted));
        }
        else
        {
            manager.SelectOnly(new[] { unit });
        }
        nextRefreshAt = 0f;
    }
}
