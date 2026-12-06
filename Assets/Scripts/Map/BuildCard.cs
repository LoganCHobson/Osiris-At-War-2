using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class BuildCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    private static readonly Color Idle = new Color(1f, 1f, 1f, 0.05f);
    private static readonly Color Hover = new Color(1f, 1f, 1f, 0.11f);
    private static readonly Color Warning = new Color(1f, 0.45f, 0.4f);

    public Image background;
    public RectTransform hoverBar;
    public CanvasGroup body;
    public Image icon;
    public TMP_Text glyph;
    public TMP_Text title;
    public TMP_Text role;
    public TMP_Text price;

    public Ship Ship { get; private set; }
    public RegimentType Regiment { get; private set; }

    private PlanetBuildPanel panel;
    private string roleText;
    private bool buildable;
    private bool hovered;

    public void Bind(Ship ship, PlanetBuildPanel owner)
    {
        Ship = ship;
        Regiment = null;
        panel = owner;
        gameObject.name = ship.name;
        icon.sprite = ship.IconSprite;
        icon.enabled = icon.sprite != null;
        glyph.text = "";
        title.text = ShipInfo.Name(ship);
        roleText = ShipInfo.Role(ship);
        role.text = roleText;
    }

    public void Bind(RegimentType type, PlanetBuildPanel owner)
    {
        Ship = null;
        Regiment = type;
        panel = owner;
        gameObject.name = type.name;
        icon.sprite = null;
        icon.enabled = false;
        glyph.text = Glyph(type);
        title.text = type.DisplayName;
        roleText = RegimentRole(type);
        role.text = roleText;
    }

    public static string Glyph(RegimentType type)
    {
        if (type == null) return "";
        if (type.commander) return "CMD";
        if (type.hover) return "HOV";
        if (type.walker) return "TTN";
        if (type.mechanical) return "MCH";
        return type.role switch
        {
            GroundRole.Armor => "ARM",
            GroundRole.Artillery => "ART",
            _ => "INF"
        };
    }

    public static string RegimentRole(RegimentType type)
    {
        if (type.commander) return "Commander";
        string kind = type.role switch
        {
            GroundRole.Armor => type.hover ? "Hover armour" : type.walker ? "Titan" : "Armour",
            GroundRole.Artillery => type.hover ? "Hover artillery" : "Artillery",
            _ => type.mechanical ? "Mech infantry" : "Infantry"
        };
        return type.carryCapacity > 0 ? kind + " carrier" : kind;
    }

    public void Refresh(string reason, float buildTime, bool creditsShort, bool manpowerShort)
    {
        buildable = reason == null;
        body.alpha = buildable ? 1f : 0.55f;
        role.text = buildable ? roleText : reason;
        role.color = buildable ? UIKit.MutedColor : Warning;

        string accent = "#" + ColorUtility.ToHtmlStringRGB(UIKit.Accent);
        string warn = "#" + ColorUtility.ToHtmlStringRGB(Warning);
        int cost = Ship != null ? Ship.cost : Regiment != null ? Regiment.cost : 0;
        string costText = $"<color={(creditsShort ? warn : accent)}>${cost}</color>";
        if (Ship != null)
        {
            string manpower = manpowerShort ? $"<color={warn}>{Ship.populationCost} MP</color>" : $"{Ship.populationCost} MP";
            price.text = $"{costText}<pos=36%>{manpower}<pos=70%>{ShipInfo.Time(buildTime)}";
        }
        else
        {
            price.text = $"{costText}<pos=70%>{ShipInfo.Time(buildTime)}";
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovered = true;
        background.color = Hover;
        hoverBar.gameObject.SetActive(buildable);
        panel.ShowTooltip(this);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovered = false;
        background.color = Idle;
        hoverBar.gameObject.SetActive(false);
        panel.HideTooltip(this);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        bool batch = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (Ship != null) panel.Queue(Ship, batch ? 5 : 1);
        else if (Regiment != null) panel.Train(Regiment, batch ? 5 : 1);
    }

    private void OnDisable()
    {
        if (hovered && panel != null) panel.HideTooltip(this);
        hovered = false;
    }
}
