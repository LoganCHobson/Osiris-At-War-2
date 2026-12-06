using UnityEngine;
using UnityEngine.EventSystems;

public class TransmissionClick : MonoBehaviour, IPointerClickHandler
{
    public TransmissionPanel owner;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner != null) owner.Dismiss();
    }
}
