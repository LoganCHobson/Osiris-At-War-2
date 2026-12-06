using UnityEngine;

public static class UIBits
{
    public static bool ModalOpen;
    public static int EscapeConsumedFrame = -1;
    public static bool EscapeTaken => ModalOpen || HelpOverlay.IsOpen || Time.frameCount == EscapeConsumedFrame;

    public static readonly Color ButtonIdle = new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.12f);
    public static readonly Color ButtonOff = new Color(1f, 1f, 1f, 0.04f);
    public static readonly Color Selected = new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.28f);

    public static void Clear(Transform content)
    {
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            Object.Destroy(content.GetChild(i).gameObject);
        }
    }
}
