using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MenuTabFeel : MonoBehaviour
{
    public Button button;
    public Image background;
    public TMP_Text label;

    public void Bind(Button target, Image image, TMP_Text text)
    {
        button = target;
        background = image;
        label = text;
    }

    public void SetActive(bool active)
    {
        if (background != null) background.color = active ? new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.18f) : new Color(1f, 1f, 1f, 0.05f);
        if (label != null) label.color = active ? UIKit.Accent : UIKit.MutedColor;
    }
}
