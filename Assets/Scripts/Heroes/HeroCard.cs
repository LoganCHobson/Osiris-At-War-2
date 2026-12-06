using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class HeroCard : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    public Image portrait;
    public TMP_Text label;
    public RectTransform hull;
    public Image frame;

    [System.NonSerialized] public UnitHealthManager unit;
    [System.NonSerialized] public bool mine;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!mine || unit == null || unit.IsDead || PlayerSpaceManager.Instance == null) return;
        SpaceUnit spaceUnit = unit.GetComponent<SpaceUnit>();
        if (spaceUnit != null) PlayerSpaceManager.Instance.SelectOnly(new[] { spaceUnit });
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (unit != null && unit.sourceShip != null) ShipBlade.Show(unit.sourceShip, unit);
    }

    public void OnPointerExit(PointerEventData eventData) => ShipBlade.Hide();
}
