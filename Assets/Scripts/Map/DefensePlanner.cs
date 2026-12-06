using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class DefensePlanner : MonoBehaviour
{
    public const float FieldWidth = 720f;
    public static float FieldHeight => FieldWidth * DefenseFormation.Area.height / DefenseFormation.Area.width;

    private static DefensePlanner instance;
    public static bool IsOpen => instance != null && instance.shade != null && instance.shade.gameObject.activeSelf;

    private Planet planet;
    private Faction faction;
    private List<DefenseFormation> custom = new List<DefenseFormation>();
    private DefenseFormation draft = new DefenseFormation();
    private string selectedName = DefenseFormation.StandardName;
    private bool draftIsCustom;

    private ShipInfo.Category? toolCategory = ShipInfo.Category.Capital;
    private Ship toolShip;

    public RectTransform shade;
    public TMP_Text title;
    public PillButtonView closeButton;
    public RectTransform layoutList;
    public TMP_InputField nameField;
    public PillButtonView saveButton;
    public PillButtonView deleteButton;
    public RectTransform field;
    public RectTransform markers;
    public TMP_Text status;
    public RectTransform palette;
    public PillButtonView clearButton;
    public PillButtonView useHereButton;
    public PillButtonView useEverywhereButton;
    public PillButtonView layoutRowPrefab;
    public PillButtonView toolPrefab;
    public TextRowView headingPrefab;
    public DefenseMarker markerPrefab;

    private readonly List<(PillButtonView button, ShipInfo.Category? category, Ship ship)> tools = new List<(PillButtonView, ShipInfo.Category?, Ship)>();

    public static void Open(Planet planet)
    {
        if (planet == null || planet.owner == null) return;
        if (instance == null) instance = UIPrefabs.Spawn<DefensePlanner>("DefensePlanner");
        if (instance != null) instance.Show(planet);
    }

    public static void Close()
    {
        if (instance == null || instance.shade == null) return;
        instance.shade.gameObject.SetActive(false);
        UIBits.ModalOpen = ProductionWindow.IsOpen || ArmyWindow.IsOpen;
    }

    private void Awake()
    {
        instance = this;
        closeButton.button.onClick.AddListener(Close);
        nameField.onEndEdit.AddListener(value =>
        {
            if (!draftIsCustom) Touch();
            if (!string.IsNullOrWhiteSpace(value)) draft.name = value.Trim();
        });
        saveButton.button.onClick.AddListener(() => SaveDraft());
        deleteButton.button.onClick.AddListener(DeleteLayout);
        field.GetComponent<DefenseFieldClick>().planner = this;
        clearButton.button.onClick.AddListener(ClearSlots);
        useHereButton.button.onClick.AddListener(() => UseHere(false));
        useEverywhereButton.button.onClick.AddListener(() => UseHere(true));
        shade.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        UIBits.ModalOpen = false;
    }

    private void Update()
    {
        if (IsOpen && Input.GetKeyDown(KeyCode.Escape) && !TypingInField())
        {
            UIBits.EscapeConsumedFrame = Time.frameCount;
            Close();
        }
    }

    private static bool TypingInField()
    {
        GameObject focused = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return focused != null && focused.GetComponent<TMP_InputField>() != null && focused.GetComponent<TMP_InputField>().isFocused;
    }

    private void Show(Planet target)
    {
        planet = target;
        faction = target.owner;
        custom = DefensePlans.LoadCustom(faction);

        shade.gameObject.SetActive(true);
        UIBits.ModalOpen = true;
        title.text = $"DEFENSE LAYOUT  ·  {planet.planetName.ToUpperInvariant()}";

        Select(DefensePlans.AssignedName(planet.planetName));
        RebuildPalette();
    }

    private IEnumerable<string> AllNames()
    {
        yield return DefenseFormation.StandardName;
        foreach (DefenseFormation preset in DefenseFormation.Presets()) yield return preset.name;
        foreach (DefenseFormation mine in custom) yield return mine.name;
    }

    private void Select(string name)
    {
        selectedName = name;
        DefenseFormation mine = custom.Find(f => f.name == name);
        draftIsCustom = mine != null;
        draft = mine != null ? mine.Clone()
            : name == DefenseFormation.StandardName ? new DefenseFormation { name = DefenseFormation.StandardName }
            : (DefenseFormation.Preset(name) ?? new DefenseFormation { name = DefenseFormation.StandardName });

        nameField.SetTextWithoutNotify(draft.name);
        RebuildLayoutList();
        RebuildMarkers();
        status.text = draftIsCustom || name == DefenseFormation.StandardName ? "" : "Built-in layout - edits are saved as your own copy.";
    }

    private void RebuildLayoutList()
    {
        UIBits.Clear(layoutList);
        string assignedHere = DefensePlans.AssignedName(planet.planetName);
        foreach (string name in AllNames())
        {
            string captured = name;
            string tag = name == assignedHere ? "   <color=#8EE59A>IN USE</color>" : "";
            PillButtonView button = Instantiate(layoutRowPrefab, layoutList, false);
            button.label.text = name + tag;
            button.button.onClick.AddListener(() => Select(captured));
            button.background.color = name == selectedName ? UIBits.Selected : UIKit.RowColor;
        }
    }

    private void Touch()
    {
        if (draftIsCustom) return;
        if (selectedName != DefenseFormation.StandardName || draft.slots.Count > 0)
        {
            string baseName = selectedName == DefenseFormation.StandardName ? "My Layout" : selectedName + " (mine)";
            string name = baseName;
            for (int n = 2; AllNames().Contains(name); n++) name = $"{baseName} {n}";
            draft.name = name;
            nameField.SetTextWithoutNotify(name);
            draftIsCustom = true;
            selectedName = name;
            status.text = "Unsaved - press SAVE LAYOUT.";
        }
    }

    private bool SaveDraft()
    {
        if (!draftIsCustom) return true;
        if (draft.slots.Count == 0)
        {
            status.text = "Place some ships first.";
            return false;
        }

        string wanted = string.IsNullOrWhiteSpace(nameField.text) ? draft.name : nameField.text.Trim();
        if (wanted == DefenseFormation.StandardName || DefenseFormation.Preset(wanted) != null) wanted += " (mine)";
        int existing = custom.FindIndex(f => f.name == selectedName);
        draft.name = wanted;
        if (existing >= 0) custom[existing] = draft.Clone();
        else custom.Add(draft.Clone());

        DefensePlans.SaveCustom(faction, custom);
        selectedName = wanted;
        nameField.SetTextWithoutNotify(wanted);
        status.text = $"Saved \"{wanted}\".";
        RebuildLayoutList();
        return true;
    }

    private void DeleteLayout()
    {
        int index = custom.FindIndex(f => f.name == selectedName);
        if (index < 0)
        {
            status.text = "Built-in layouts can't be deleted.";
            return;
        }
        custom.RemoveAt(index);
        DefensePlans.SaveCustom(faction, custom);
        Select(DefenseFormation.StandardName);
    }

    private void UseHere(bool everywhere)
    {
        if (!SaveDraft()) return;
        DefensePlans.Assign(everywhere ? DefensePlans.AllPlanets : planet.planetName, selectedName);
        status.text = everywhere ? $"\"{selectedName}\" now defends every planet." : $"\"{selectedName}\" now defends {planet.planetName}.";
        RebuildLayoutList();
    }

    private void RebuildPalette()
    {
        UIBits.Clear(palette);
        tools.Clear();

        foreach (ShipInfo.Category category in ShipInfo.Categories)
        {
            ShipInfo.Category captured = category;
            PillButtonView button = Tool(ShipInfo.CategoryName(category).ToUpperInvariant(), 36f);
            button.button.onClick.AddListener(() => SetTool(captured, null));
            tools.Add((button, category, null));
        }

        List<Ship> stationed = new List<Ship>();
        for (int slot = 0; slot < Planet.FleetSlotCount; slot++)
        {
            GalacticFleet fleet = planet.GetFleetInSlot(slot);
            if (fleet == null || fleet.faction != faction) continue;
            foreach (Ship ship in fleet.ships)
            {
                if (ship != null && !stationed.Exists(s => s.prefab == ship.prefab)) stationed.Add(ship);
            }
        }

        if (stationed.Count > 0)
        {
            Instantiate(headingPrefab, palette, false).label.text = "STATIONED HERE";
            foreach (Ship ship in stationed)
            {
                Ship captured = ship;
                PillButtonView button = Tool(ShipInfo.Name(ship), 34f);
                button.button.onClick.AddListener(() => SetTool(null, captured));
                tools.Add((button, null, ship));
            }
        }
        SetTool(toolCategory ?? ShipInfo.Category.Capital, toolShip != null && stationed.Contains(toolShip) ? toolShip : null);
    }

    private PillButtonView Tool(string text, float height)
    {
        PillButtonView button = Instantiate(toolPrefab, palette, false);
        button.label.text = text;
        button.GetComponent<UnityEngine.UI.LayoutElement>().preferredHeight = height;
        return button;
    }

    private void SetTool(ShipInfo.Category? category, Ship ship)
    {
        toolShip = ship;
        toolCategory = ship != null ? (ShipInfo.Category?)null : category;
        foreach ((PillButtonView button, ShipInfo.Category? c, Ship s) in tools)
        {
            bool on = ship != null ? s == ship : s == null && c == category;
            button.background.color = on ? UIBits.Selected : UIBits.ButtonIdle;
        }
    }

    public static Vector2 ToField(float x, float z)
    {
        Rect area = DefenseFormation.Area;
        return new Vector2((x - area.center.x) / area.width * FieldWidth, (z - area.center.y) / area.height * FieldHeight);
    }

    private static Vector2 FromField(Vector2 local)
    {
        Rect area = DefenseFormation.Area;
        float x = Mathf.Clamp(local.x / FieldWidth * area.width + area.center.x, area.xMin, area.xMax);
        float z = Mathf.Clamp(local.y / FieldHeight * area.height + area.center.y, area.yMin, area.yMax);
        return new Vector2(x, z);
    }

    public void PlaceAt(Vector2 screen, Camera eventCamera)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(field, screen, eventCamera, out Vector2 local)) return;
        Touch();

        Vector2 world = FromField(local);
        DefenseFormation.Slot slot = new DefenseFormation.Slot
        {
            ship = toolShip != null ? SaveRegistry.Id(toolShip) : null,
            category = toolShip != null ? ShipInfo.CategoryOf(toolShip).ToString() : (toolCategory ?? ShipInfo.Category.Capital).ToString(),
            x = world.x,
            z = world.y
        };
        draft.slots.Add(slot);
        RebuildMarkers();
    }

    private void RebuildMarkers()
    {
        UIBits.Clear(markers);
        foreach (DefenseFormation.Slot slot in draft.slots)
        {
            CreateMarker(slot);
        }
        if (draft.slots.Count == 0 && selectedName == DefenseFormation.StandardName)
        {
            status.text = "Standard: the usual block - escorts in front, the line behind, carriers at the back.";
        }
    }

    private void CreateMarker(DefenseFormation.Slot slot)
    {
        DefenseMarker marker = Instantiate(markerPrefab, markers, false);
        ((RectTransform)marker.transform).anchoredPosition = ToField(slot.x, slot.z);
        Ship ship = string.IsNullOrEmpty(slot.ship) ? null : SaveRegistry.FindShip(slot.ship);
        ShipInfo.Category category = System.Enum.TryParse(slot.category, out ShipInfo.Category parsed) ? parsed : ShipInfo.Category.Capital;

        marker.background.color = CategoryColor(category);
        bool hasIcon = ship != null && ship.IconSprite != null;
        marker.icon.gameObject.SetActive(hasIcon);
        marker.letter.gameObject.SetActive(!hasIcon);
        if (hasIcon) marker.icon.sprite = ship.IconSprite;
        else marker.letter.text = CategoryLetter(category);

        marker.planner = this;
        marker.slot = slot;
        marker.RefreshHeight();
    }

    private static Color CategoryColor(ShipInfo.Category category)
    {
        switch (category)
        {
            case ShipInfo.Category.Escort: return new Color(0.45f, 0.8f, 1f);
            case ShipInfo.Category.Carrier: return new Color(0.75f, 0.55f, 1f);
            case ShipInfo.Category.StrikeCraft: return new Color(0.55f, 1f, 0.65f);
            default: return UIKit.Accent;
        }
    }

    private static string CategoryLetter(ShipInfo.Category category)
    {
        switch (category)
        {
            case ShipInfo.Category.Escort: return "E";
            case ShipInfo.Category.Carrier: return "V";
            case ShipInfo.Category.StrikeCraft: return "S";
            default: return "C";
        }
    }

    public void MoveSlot(DefenseFormation.Slot slot, RectTransform marker, Vector2 screen, Camera eventCamera)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(field, screen, eventCamera, out Vector2 local)) return;
        if (!draftIsCustom)
        {
            int index = draft.slots.IndexOf(slot);
            Touch();
            if (index >= 0 && index < draft.slots.Count) slot = draft.slots[index];
        }

        Vector2 world = FromField(local);
        slot.x = world.x;
        slot.z = world.y;
        marker.anchoredPosition = ToField(slot.x, slot.z);
    }

    public void RaiseSlot(DefenseFormation.Slot slot, DefenseMarker handle, float delta)
    {
        if (!draftIsCustom)
        {
            int index = draft.slots.IndexOf(slot);
            Touch();
            if (index >= 0 && index < draft.slots.Count) slot = draft.slots[index];
            handle.slot = slot;
        }
        slot.y = Mathf.Clamp(Mathf.Round((slot.y + delta) / 5f) * 5f, -ShipAltitude.MaxAltitude, ShipAltitude.MaxAltitude);
        handle.RefreshHeight();
    }

    public void RemoveSlot(DefenseFormation.Slot slot)
    {
        int index = draft.slots.IndexOf(slot);
        Touch();
        if (index >= 0 && index < draft.slots.Count) draft.slots.RemoveAt(index);
        RebuildMarkers();
    }

    private void ClearSlots()
    {
        Touch();
        draft.slots.Clear();
        RebuildMarkers();
    }
}
