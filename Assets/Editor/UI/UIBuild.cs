using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class UIBuild
{
    public const string ResourceFolder = "Assets/Resources/UI";

    public static GameObject Canvas(string name, int sortingOrder)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return go;
    }

    public static RectTransform Root(string name, Vector2 size)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.sizeDelta = size;
        return rect;
    }

    public static GameObject Save(GameObject root, string name)
    {
        Directory.CreateDirectory(ResourceFolder);
        string path = $"{ResourceFolder}/{name}.prefab";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    public static T Save<T>(Component root, string name) where T : Component => Save(root.gameObject, name).GetComponent<T>();

    public static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    public static RectTransform Fill(string name, Transform parent) =>
        Rect(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

    public static Image Image(RectTransform rect, Color color, bool raycast = false)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    public static TMP_Text Text(Transform parent, string text, float size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
    {
        RectTransform rect = Fill("Text", parent);
        TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        return label;
    }

    public static Button PlainButton(RectTransform rect, Graphic target)
    {
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = target;
        return button;
    }

    public static MenuButtonFeel MenuButton(Transform parent, string text, float fontSize, Vector2 size, bool enabled = true)
    {
        RectTransform rect = Rect(text, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, size);
        Image(rect, new Color(0f, 0f, 0f, 0f), true);
        rect.gameObject.AddComponent<LayoutElement>().preferredHeight = size.y;

        RectTransform bar = Rect("Accent", rect, new Vector2(0f, 0.2f), new Vector2(0f, 0.8f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, 0f));
        Image(bar, UIKit.Accent);

        TMP_Text label = Text(rect, text, fontSize, enabled ? UIKit.TextColor : UIKit.MutedColor);
        label.rectTransform.offsetMin = new Vector2(24f, 0f);
        label.characterSpacing = 6f;

        Button button = rect.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.interactable = enabled;

        MenuButtonFeel feel = rect.gameObject.AddComponent<MenuButtonFeel>();
        feel.Bind(button, label, bar, enabled, UIKit.TextColor, UIKit.Accent);
        return feel;
    }

    public static RectTransform Row(Transform parent, string label, float height = 58f)
    {
        RectTransform row = Rect(label, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, height));
        Image(row, UIKit.RowColor);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = height;

        TMP_Text text = Text(row, label, 26f, UIKit.TextColor);
        text.name = "Title";
        text.rectTransform.anchorMax = new Vector2(0.45f, 1f);
        text.rectTransform.offsetMin = new Vector2(24f, 0f);

        RectTransform control = Rect("Control", row, new Vector2(0.45f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        control.offsetMin = new Vector2(0f, 8f);
        control.offsetMax = new Vector2(-24f, -8f);
        return control;
    }

    public static SliderRowView SliderRow(Transform parent, string label)
    {
        RectTransform area = Row(parent, label);
        SliderRowView view = area.parent.gameObject.AddComponent<SliderRowView>();
        view.title = area.parent.Find("Title").GetComponent<TMP_Text>();

        RectTransform track = Rect("Track", area, new Vector2(0f, 0.5f), new Vector2(0.78f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 6f));
        Image(track, new Color(1f, 1f, 1f, 0.15f), true);

        RectTransform fillArea = Rect("Fill Area", track, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RectTransform fill = Rect("Fill", fillArea, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        Image(fill, UIKit.Accent);

        RectTransform handleArea = Rect("Handle Area", track, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RectTransform handle = Rect("Handle", handleArea, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 30f));
        Image handleImage = Image(handle, UIKit.TextColor, true);

        Slider slider = track.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;

        TMP_Text readout = Text(area, "", 24f, UIKit.MutedColor, TextAlignmentOptions.MidlineRight);
        readout.rectTransform.anchorMin = new Vector2(0.8f, 0f);
        view.slider = slider;
        view.readout = readout;
        return view;
    }

    public static SelectorView SelectorRow(Transform parent, string label)
    {
        RectTransform area = Row(parent, label);
        SelectorView view = area.parent.gameObject.AddComponent<SelectorView>();
        view.title = area.parent.Find("Title").GetComponent<TMP_Text>();
        SelectorParts(view, area);
        return view;
    }

    public static SelectorView InlineSelector(RectTransform area)
    {
        SelectorView view = area.gameObject.AddComponent<SelectorView>();
        SelectorParts(view, area);
        return view;
    }

    private static void SelectorParts(SelectorView view, RectTransform area)
    {
        view.value = Text(area, "-", 24f, UIKit.TextColor, TextAlignmentOptions.Center);
        view.value.rectTransform.offsetMin = new Vector2(56f, 0f);
        view.value.rectTransform.offsetMax = new Vector2(-56f, 0f);
        view.previous = MenuArrow(area, "<", new Vector2(0f, 0.5f));
        view.next = MenuArrow(area, ">", new Vector2(1f, 0.5f));
    }

    private static Button MenuArrow(RectTransform area, string glyph, Vector2 anchor)
    {
        RectTransform rect = Rect(glyph, area, anchor, anchor, anchor, Vector2.zero, new Vector2(48f, 40f));
        Image background = Image(rect, new Color(1f, 1f, 1f, 0.06f), true);
        Text(rect, glyph, 26f, UIKit.Accent, TextAlignmentOptions.Center);
        Button button = rect.gameObject.AddComponent<Button>();
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 1f, 1f, 2.5f);
        colors.pressedColor = new Color(1f, 1f, 1f, 4f);
        button.colors = colors;
        button.targetGraphic = background;
        return button;
    }

    public static VerticalLayoutGroup List(RectTransform rect, float spacing)
    {
        VerticalLayoutGroup layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return layout;
    }

    public static HorizontalLayoutGroup HList(RectTransform rect, float spacing)
    {
        HorizontalLayoutGroup layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        return layout;
    }

    public static PillButtonView Pill(Transform parent, string text, float fontSize, Vector2 size)
    {
        RectTransform rect = Rect(text, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, size);
        Image background = Image(rect, UIBits.ButtonIdle, true);
        LayoutElement layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = size.x;
        layout.preferredHeight = size.y;

        TMP_Text label = Text(rect, text, fontSize, UIKit.Accent, TextAlignmentOptions.Center);
        label.characterSpacing = 3f;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1.6f, 1.6f, 1.6f, 1.6f);
        colors.pressedColor = new Color(2.2f, 2.2f, 2.2f, 2.2f);
        colors.disabledColor = Color.white;
        button.colors = colors;

        PillButtonView view = rect.gameObject.AddComponent<PillButtonView>();
        view.button = button;
        view.background = background;
        view.label = label;
        return view;
    }

    public static SelectorView CyclerRow(Transform parent, string label, float height)
    {
        RectTransform row = Rect(label, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, height));
        Image(row, UIKit.RowColor);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = height;

        TMP_Text title = Text(row, label, 15f, UIKit.MutedColor, TextAlignmentOptions.MidlineLeft);
        title.characterSpacing = 4f;
        title.rectTransform.offsetMin = new Vector2(14f, 0f);
        title.rectTransform.anchorMax = new Vector2(0.36f, 1f);

        RectTransform area = Rect("Area", row, new Vector2(0.36f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        area.offsetMin = new Vector2(0f, 6f);
        area.offsetMax = new Vector2(-8f, -6f);

        SelectorView view = row.gameObject.AddComponent<SelectorView>();
        view.title = title;
        view.value = Text(area, "-", 18f, UIKit.TextColor, TextAlignmentOptions.Center);
        view.value.rectTransform.offsetMin = new Vector2(40f, 0f);
        view.value.rectTransform.offsetMax = new Vector2(-40f, 0f);
        view.value.enableAutoSizing = true;
        view.value.fontSizeMin = 12f;
        view.value.fontSizeMax = 18f;
        view.previous = Arrow(area, "<", new Vector2(0f, 0.5f));
        view.next = Arrow(area, ">", new Vector2(1f, 0.5f));
        return view;
    }

    private static Button Arrow(RectTransform area, string glyph, Vector2 anchor)
    {
        RectTransform rect = Rect(glyph, area, anchor, anchor, anchor, Vector2.zero, new Vector2(36f, 0f));
        rect.anchorMin = new Vector2(anchor.x, 0f);
        rect.anchorMax = new Vector2(anchor.x, 1f);
        Image background = Image(rect, new Color(1f, 1f, 1f, 0.06f), true);
        Text(rect, glyph, 20f, UIKit.Accent, TextAlignmentOptions.Center);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        return button;
    }

    public static RectTransform ScrollList(RectTransform area, float spacing)
    {
        ScrollRect scroll = area.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.scrollSensitivity = 30f;
        scroll.movementType = ScrollRect.MovementType.Clamped;

        RectTransform viewport = Fill("Viewport", area);
        Image(viewport, new Color(0f, 0f, 0f, 0.001f), true);
        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = Rect("Content", viewport, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        List(content, spacing);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.viewport = viewport;
        scroll.content = content;
        return content;
    }

    public static TMP_InputField InputField(Transform parent, string placeholder, float height)
    {
        RectTransform rect = Rect("Input", parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, height));
        Image background = Image(rect, new Color(1f, 1f, 1f, 0.07f), true);
        rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;

        RectTransform viewport = Fill("Text Area", rect);
        viewport.offsetMin = new Vector2(12f, 4f);
        viewport.offsetMax = new Vector2(-12f, -4f);
        viewport.gameObject.AddComponent<RectMask2D>();

        TMP_Text hint = Text(viewport, placeholder, 18f, UIKit.MutedColor, TextAlignmentOptions.MidlineLeft);
        TMP_Text text = Text(viewport, "", 18f, UIKit.TextColor, TextAlignmentOptions.MidlineLeft);

        TMP_InputField field = rect.gameObject.AddComponent<TMP_InputField>();
        field.targetGraphic = background;
        field.textViewport = viewport;
        field.textComponent = text;
        field.placeholder = hint;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.characterLimit = 32;
        return field;
    }

    public static TMP_Text Heading(Transform parent, string text)
    {
        RectTransform rect = Rect(text, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 26f));
        rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
        TMP_Text heading = Text(rect, text, 15f, UIKit.MutedColor, TextAlignmentOptions.BottomLeft);
        heading.characterSpacing = 8f;
        return heading;
    }

    public static RectTransform Column(RectTransform window, float left, float width, float top, float bottom, float spacing)
    {
        RectTransform column = Rect("Column", window, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        column.offsetMin = new Vector2(left, bottom);
        column.offsetMax = new Vector2(left + width, -top);
        VerticalLayoutGroup list = List(column, spacing);
        list.childForceExpandHeight = false;
        return column;
    }

    public static RectTransform Flexible(Transform column, float minHeight)
    {
        RectTransform rect = Rect("Flexible", column, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        LayoutElement layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.minHeight = minHeight;
        layout.flexibleHeight = 1f;
        return rect;
    }

    public static MenuTabFeel Tab(RectTransform row, string label, float width = 200f, float height = 50f, float fontSize = 24f)
    {
        RectTransform rect = Rect(label, row, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(width, height));
        rect.gameObject.AddComponent<LayoutElement>().preferredWidth = width;
        Image background = Image(rect, new Color(1f, 1f, 1f, 0.05f), true);
        TMP_Text text = Text(rect, label, fontSize, UIKit.MutedColor, TextAlignmentOptions.Center);
        text.characterSpacing = 8f;
        Button button = rect.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        MenuTabFeel feel = rect.gameObject.AddComponent<MenuTabFeel>();
        feel.Bind(button, background, text);
        return feel;
    }

    public static void Anchor(RectTransform rect, Vector2 anchor, Vector2 position)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
    }
}
