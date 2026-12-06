using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class IconShipRef : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
{
    public Ship ship;

    private readonly List<ShipEntry> stack = new List<ShipEntry>();

    private RectTransform rect;
    private Canvas canvas;
    private Image iconImage;
    private Transform originalParent;
    private int originalSibling;
    private Vector3 originalPosition;
    public TMP_Text badge;
    public TMP_Text heightLabel;
    private bool hovering;

    public int Count => stack.Count;
    public IReadOnlyList<ShipEntry> Ships => stack;
    public ShipEntry Top => stack.Count > 0 ? stack[0] : null;

    private void Awake()
    {
        rect = GetComponent<RectTransform>();
        canvas = GetComponentInParent<Canvas>();
        iconImage = GetComponentInChildren<Image>();
    }

    private void Start()
    {
        if (stack.Count == 0 && ship != null) stack.Add(ShipEntry.New(ship));
        PlacementManager.Instance?.Prewarm(ship);
        RefreshBadge();
    }

    public bool Accepts(ShipEntry other)
    {
        ShipEntry top = Top;
        return other != null && top != null && !other.IsHero && !top.IsHero && other.prefab == top.prefab;
    }

    public void Add(ShipEntry added)
    {
        if (added == null) return;
        stack.Add(added);
        ship = stack[0].type;
        RefreshBadge();
    }

    public void Consume(ShipEntry deployed)
    {
        if (!stack.Remove(deployed) && stack.Count > 0) stack.RemoveAt(0);
        if (stack.Count == 0)
        {
            if (hovering) ShipBlade.Hide();
            Destroy(gameObject);
            return;
        }

        ship = stack[0].type;
        RefreshBadge();
    }

    private void RefreshBadge()
    {
        if (rect == null || badge == null) return;

        badge.transform.parent.gameObject.SetActive(stack.Count > 1);
        badge.text = $"x{stack.Count}";
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (eventData.dragging || ship == null) return;
        hovering = true;
        ShipBlade.Show(ship);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!hovering) return;
        hovering = false;
        ShipBlade.Hide();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        originalParent = rect.parent;
        originalSibling = rect.GetSiblingIndex();
        originalPosition = rect.position;
        rect.SetParent(canvas.transform, true);
        rect.SetAsLastSibling();

        if (iconImage != null)
        {
            iconImage.raycastTarget = false;
        }

        PlacementManager.Instance?.BeginPreview(ship);
    }

    public void OnDrag(PointerEventData eventData)
    {
        rect.position = eventData.position;
        PlacementManager.Instance?.UpdatePreview(eventData.position);
        ShowHeightLabel(true);
    }

    private void ShowHeightLabel(bool visible)
    {
        if (heightLabel == null) return;

        heightLabel.transform.parent.gameObject.SetActive(visible);
        float height = PlacementManager.DropHeight;
        heightLabel.text = Mathf.Abs(height) < 1f ? "PLANE  (wheel: height)" : $"HEIGHT {height:+0;-0}";
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (iconImage != null)
        {
            iconImage.raycastTarget = true;
        }
        ShowHeightLabel(false);

        bool all = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        PlacementManager placement = PlacementManager.Instance;
        bool placed = placement != null && (all
            ? placement.TryPlaceStack(this, eventData.position) > 0
            : placement.TryPlace(Top, eventData.position, gameObject));

        if (placed && stack.Count == 0) return;

        rect.SetParent(originalParent, true);
        rect.SetSiblingIndex(originalSibling);
        rect.position = originalPosition;
    }
}
