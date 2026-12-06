using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class SelectionTile : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    public Image icon;
    public RectTransform hullFill;
    public Image hullImage;
    public TMP_Text overflow;
    public TMP_Text height;

    [System.NonSerialized] public SpaceUnit unit;
    [System.NonSerialized] public Squad squad;
    [System.NonSerialized] public SelectionBar bar;
    private bool hovering;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (bar == null) return;
        if (squad != null) bar.Clicked(squad, eventData.button);
        else bar.Clicked(unit, eventData.button);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        UnitHealthManager health = unit != null ? unit.GetComponent<UnitHealthManager>() : null;
        if (health == null || health.sourceShip == null) return;
        hovering = true;
        ShipBlade.Show(health.sourceShip, health);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!hovering) return;
        hovering = false;
        ShipBlade.Hide();
    }
}
