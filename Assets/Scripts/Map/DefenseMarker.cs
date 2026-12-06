using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class DefenseMarker : MonoBehaviour, IPointerClickHandler, IDragHandler, IBeginDragHandler, IScrollHandler
{
    public Image background;
    public Image icon;
    public TMP_Text letter;
    public TMP_Text heightTag;

    [System.NonSerialized] public DefensePlanner planner;
    [System.NonSerialized] public DefenseFormation.Slot slot;

    public void OnScroll(PointerEventData eventData)
    {
        planner.RaiseSlot(slot, this, Mathf.Sign(eventData.scrollDelta.y) * 10f);
    }

    public void RefreshHeight()
    {
        if (heightTag == null) return;
        heightTag.text = Mathf.Abs(slot.y) < 1f ? "" : slot.y.ToString("+0;-0");
    }

    public void OnBeginDrag(PointerEventData eventData) { }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        planner.MoveSlot(slot, (RectTransform)transform, eventData.position, eventData.pressEventCamera);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Right) planner.RemoveSlot(slot);
    }
}
