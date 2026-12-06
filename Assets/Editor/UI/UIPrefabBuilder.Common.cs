using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static partial class UIPrefabBuilder
{
    private static void BuildCommon()
    {
        BuildEventSystem();
        BuildToast();
        BuildReplayOffer();
        BuildReplayLoading();
        BuildResourceBar();
    }

    private static void BuildEventSystem()
    {
        GameObject root = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.EventSystems.StandaloneInputModule));
        UIBuild.Save(root, "EventSystem");
    }

    private static void BuildToast()
    {
        GameObject root = new GameObject("Toast");
        Toast toast = root.AddComponent<Toast>();
        GameObject canvas = UIBuild.Canvas("ToastCanvas", 990);
        canvas.transform.SetParent(root.transform, false);
        RectTransform box = UIBuild.Rect("Box", canvas.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(620f, 64f));
        UIBuild.Image(box, UIKit.PanelColor);
        toast.group = box.gameObject.AddComponent<CanvasGroup>();
        toast.group.blocksRaycasts = false;
        toast.group.alpha = 0f;
        toast.label = UIBuild.Text(box, "", 28f, UIKit.TextColor, TextAlignmentOptions.Center);
        UIBuild.Save(root, "Toast");
    }

    private static void BuildReplayOffer()
    {
        GameObject canvas = UIBuild.Canvas("ReplayOffer", 950);
        ReplayOffer offer = canvas.AddComponent<ReplayOffer>();
        RectTransform box = UIBuild.Rect("Watch Replay", canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -170f), new Vector2(380f, 64f));
        Image image = UIBuild.Image(box, UIKit.PanelColor, true);
        Button button = UIBuild.PlainButton(box, image);
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1f, 0.85f, 0.6f, 1f);
        button.colors = colors;
        UIBuild.Text(box, "<b>WATCH REPLAY</b>  <size=70%>(R)</size>", 28f, UIKit.Accent, TextAlignmentOptions.Center);
        offer.button = button;
        UIBuild.Save(canvas, "ReplayOffer");
    }

    private static void BuildReplayLoading()
    {
        GameObject canvas = UIBuild.Canvas("ReplayLoading", 960);
        LabelView screen = canvas.AddComponent<LabelView>();
        UIBuild.Image(UIBuild.Fill("Dim", canvas.transform), Color.black);
        screen.label = UIBuild.Text(canvas.transform, "LOADING REPLAY...", 34f, UIKit.Accent, TextAlignmentOptions.Center);
        UIBuild.Save(canvas, "ReplayLoading");
    }

    private static void BuildResourceBar()
    {
        GameObject canvas = UIBuild.Canvas("ResourceBar", 50);
        ResourceBar bar = canvas.AddComponent<ResourceBar>();
        RectTransform panel = UIBuild.Rect("Panel", canvas.transform, Vector2.one, Vector2.one, Vector2.one, new Vector2(-20f, -96f), Vector2.zero);
        UIBuild.Image(panel, new Color(0.05f, 0.07f, 0.1f, 0.88f));
        HorizontalLayoutGroup layout = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(18, 18, 8, 8);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        ContentSizeFitter fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        bar.label = UIBuild.Text(panel, "", 26f, Color.white);
        UIBuild.Save(canvas, "ResourceBar");
    }
}
