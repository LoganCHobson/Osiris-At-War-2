using UnityEngine;
using UnityEngine.EventSystems;

public class DefenseFieldClick : MonoBehaviour, IPointerClickHandler
{
    public DefensePlanner planner;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && !eventData.dragging)
        {
            planner.PlaceAt(eventData.position, eventData.pressEventCamera);
        }
    }
}
