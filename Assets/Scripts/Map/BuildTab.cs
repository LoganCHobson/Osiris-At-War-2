using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BuildTab : MonoBehaviour
{
    public const int All = -1;
    public const int Ground = -2;

    public int category = All;
    public Button button;
    public TMP_Text label;
    public GameObject underline;

    public bool IsGround => category == Ground;
    public ShipInfo.Category? Filter => category >= 0 ? (ShipInfo.Category?)category : null;

    public void SetActive(bool active)
    {
        label.color = active ? UIKit.TextColor : UIKit.MutedColor;
        underline.SetActive(active);
    }
}
