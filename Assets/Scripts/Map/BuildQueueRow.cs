using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BuildQueueRow : MonoBehaviour
{
    public Image icon;
    public TMP_Text glyph;
    public TMP_Text title;
    public TMP_Text time;
    public RectTransform progressTrack;
    public RectTransform progressFill;
    public Button cancelButton;

    public void Bind(Sprite sprite, string glyphText, string name, bool cancellable, UnityEngine.Events.UnityAction onCancel)
    {
        icon.sprite = sprite;
        icon.enabled = sprite != null;
        glyph.text = sprite == null ? glyphText : "";
        title.text = name;
        cancelButton.gameObject.SetActive(cancellable);
        cancelButton.onClick.RemoveAllListeners();
        if (cancellable && onCancel != null) cancelButton.onClick.AddListener(onCancel);
    }

    public void Progress(bool building, float fraction, float remaining)
    {
        progressTrack.gameObject.SetActive(building);
        progressFill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
        time.text = building ? ShipInfo.Time(remaining) : "Queued";
        time.color = building ? UIKit.TextColor : UIKit.MutedColor;
    }
}
