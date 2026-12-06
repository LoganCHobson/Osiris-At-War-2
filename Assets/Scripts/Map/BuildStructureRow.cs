using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BuildStructureRow : MonoBehaviour
{
    private static readonly Color Good = new Color(0.55f, 0.9f, 0.6f);

    public TMP_Text title;
    public TMP_Text status;
    public Button button;
    public TMP_Text buttonLabel;
    public Image buttonBackground;

    public void Set(bool showButton, string statusText, string action, bool interactable, bool built)
    {
        status.text = statusText;
        button.gameObject.SetActive(showButton);
        buttonLabel.text = action;
        button.interactable = interactable;
        buttonLabel.color = built ? Good : interactable ? UIKit.Accent : UIKit.MutedColor;
        buttonBackground.color = interactable ? new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.12f) : new Color(1f, 1f, 1f, 0.04f);
    }
}
