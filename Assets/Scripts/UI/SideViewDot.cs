using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class SideViewDot : MonoBehaviour, IPointerClickHandler
{
    public Image image;

    [System.NonSerialized] public SpaceUnit unit;

    public void OnPointerClick(PointerEventData eventData)
    {
        PlayerSpaceManager manager = PlayerSpaceManager.Instance;
        if (unit == null || manager == null) return;

        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (shift) manager.SelectUnit(unit);
        else manager.SelectOnly(new[] { unit });
        manager.NotifySelection();
    }
}
