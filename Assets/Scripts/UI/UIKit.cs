using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

public static class UIKit
{
    public static readonly Color PanelColor = new Color(0.04f, 0.06f, 0.1f, 0.94f);
    public static readonly Color RowColor = new Color(1f, 1f, 1f, 0.04f);
    public static readonly Color TextColor = new Color(0.86f, 0.9f, 0.96f);
    public static readonly Color MutedColor = new Color(0.86f, 0.9f, 0.96f, 0.45f);
    public static readonly Color Accent = new Color(1f, 0.74f, 0.32f);
    public static readonly Color Dim = new Color(0f, 0f, 0f, 0.6f);

    private static readonly List<RaycastResult> pointerHits = new List<RaycastResult>();

    public static bool PointerOverScreenUI()
    {
        EventSystem events = EventSystem.current;
        if (events == null) return false;

        pointerHits.Clear();
        events.RaycastAll(new PointerEventData(events) { position = Input.mousePosition }, pointerHits);
        foreach (RaycastResult hit in pointerHits)
        {
            Canvas canvas = hit.gameObject != null ? hit.gameObject.GetComponentInParent<Canvas>() : null;
            if (canvas == null || canvas.rootCanvas.renderMode != RenderMode.WorldSpace) return true;
        }
        return false;
    }

    public static void EnsureEventSystem()
    {
        if (EventSystem.current != null || Object.FindFirstObjectByType<EventSystem>() != null) return;
        UIPrefabs.SpawnEventSystem();
    }
}
