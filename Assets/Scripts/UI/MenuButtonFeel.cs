using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class MenuButtonFeel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public Button button;
    public TMP_Text label;
    public RectTransform bar;
    public bool active = true;
    public Color baseColor = UIKit.TextColor;
    public Color accent = UIKit.Accent;

    private bool hovered;
    private float blend;

    public void Bind(Button target, TMP_Text text, RectTransform accentBar, bool enabled, Color textColor, Color accentColor)
    {
        button = target;
        label = text;
        bar = accentBar;
        active = enabled;
        baseColor = textColor;
        accent = accentColor;
        bar.localScale = new Vector3(1f, 0f, 1f);
    }

    public void SetEnabled(bool enabled)
    {
        active = enabled;
        if (button != null) button.interactable = enabled;
        if (label != null) label.color = enabled ? UIKit.TextColor : UIKit.MutedColor;
        baseColor = label != null ? label.color : baseColor;
    }

    public void SetText(string text)
    {
        if (label != null) label.text = text;
    }

    public void OnPointerEnter(PointerEventData eventData) => hovered = active;
    public void OnPointerExit(PointerEventData eventData) => hovered = false;

    private void Update()
    {
        if (label == null) return;

        blend = Mathf.MoveTowards(blend, hovered ? 1f : 0f, Time.unscaledDeltaTime * 7f);
        float eased = blend * blend * (3f - 2f * blend);
        if (active) label.color = Color.Lerp(baseColor, Color.white, eased);
        label.rectTransform.offsetMin = new Vector2(24f + 14f * eased, 0f);
        bar.localScale = new Vector3(1f, eased, 1f);
    }
}
