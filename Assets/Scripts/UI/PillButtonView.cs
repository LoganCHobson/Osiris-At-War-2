using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PillButtonView : MonoBehaviour
{
    public Button button;
    public Image background;
    public TMP_Text label;

    public void Set(string text, bool interactable)
    {
        label.text = text;
        button.interactable = interactable;
        label.color = interactable ? UIKit.Accent : UIKit.MutedColor;
        background.color = interactable ? UIBits.ButtonIdle : UIBits.ButtonOff;
    }

    public void Show(bool visible)
    {
        if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
    }
}
