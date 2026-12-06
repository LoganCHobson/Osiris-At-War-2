using UnityEngine;
using UnityEngine.EventSystems;

public class GroundGlobeSurface : MonoBehaviour, IPointerClickHandler, IDragHandler, IBeginDragHandler, IScrollHandler
{
    public GroundGlobeView view;

    private bool dragged;

    public void OnBeginDrag(PointerEventData eventData) => dragged = true;

    public void OnDrag(PointerEventData eventData) => view.Rotate(eventData.delta);

    public void OnPointerClick(PointerEventData eventData)
    {
        if (dragged) { dragged = false; return; }
        if (eventData.button == PointerEventData.InputButton.Left) view.Pick(eventData.position);
    }

    public void OnScroll(PointerEventData eventData) => view.Zoom(eventData.scrollDelta.y);
}
