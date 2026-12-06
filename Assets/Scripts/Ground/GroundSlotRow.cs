using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GroundSlotRow : MonoBehaviour
{
    public TMP_Text title;
    public TMP_Text status;
    public Button previous;
    public Button next;
    public Button action;
    public TMP_Text actionLabel;
    public Image actionBackground;
    public RectTransform progressTrack;
    public RectTransform progressFill;

    public void Set(string name, string state, bool chooser, string actionText, bool showAction, bool interactable, float progress)
    {
        title.text = name;
        status.text = state;
        previous.gameObject.SetActive(chooser);
        next.gameObject.SetActive(chooser);
        action.gameObject.SetActive(showAction);
        actionLabel.text = actionText;
        action.interactable = interactable;
        actionLabel.color = interactable ? UIKit.Accent : UIKit.MutedColor;
        actionBackground.color = interactable ? UIBits.ButtonIdle : UIBits.ButtonOff;
        bool building = progress >= 0f && progress < 1f;
        progressTrack.gameObject.SetActive(building);
        if (building) progressFill.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
    }
}
