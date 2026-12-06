using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GroundRegionMarker : MonoBehaviour
{
    public Button button;
    public Image background;
    public Image edge;
    public TMP_Text title;
    public TMP_Text info;
    public TMP_Text missions;
    public CanvasGroup group;

    public void Set(string name, string detail, string missionLine, Color owner, bool selected)
    {
        if (title.text != name) title.text = name;
        if (info.text != detail) info.text = detail;
        if (missions.text != missionLine) missions.text = missionLine;
        edge.color = owner;
        background.color = selected ? new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.32f) : new Color(0.03f, 0.05f, 0.08f, 0.82f);
    }
}
