using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TextRowView : MonoBehaviour
{
    public TMP_Text label;
    public Image background;
    public LayoutElement layout;

    public void Set(string text, float size, Color color, float height, bool showBackground)
    {
        label.text = text;
        label.fontSize = size;
        label.color = color;
        layout.preferredHeight = height;
        if (background != null) background.enabled = showBackground;
    }
}
