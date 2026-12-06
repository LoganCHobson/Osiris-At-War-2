using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GroundMissionOptionView : MonoBehaviour
{
    public Button button;
    public Image background;
    public TMP_Text label;
    public TMP_Text odds;

    private static readonly Color Idle = new Color(1f, 1f, 1f, 0.05f);
    private static readonly Color Picked = new Color(0.35f, 0.6f, 1f, 0.35f);

    public void Set(string text, string oddsText, Color oddsColor, bool selected)
    {
        if (label.text != text) label.text = text;
        if (odds.text != oddsText) odds.text = oddsText;
        odds.color = oddsColor;
        background.color = selected ? Picked : Idle;
    }
}
