using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class GroundReserveIcon : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public Image frame;
    public TMP_Text glyph;
    public TMP_Text nameLabel;
    public TMP_Text badge;
    public TMP_Text costLabel;

    [System.NonSerialized] public RegimentType type;
    public readonly List<GroundUnitToken> stack = new List<GroundUnitToken>();

    private RectTransform rect;
    private Canvas canvas;
    private Transform originalParent;
    private int originalSibling;
    private Vector3 originalPosition;

    public int Count => stack.Count;

    private void Awake()
    {
        rect = GetComponent<RectTransform>();
        canvas = GetComponentInParent<Canvas>();
    }

    public void Refresh(GroundBattleManager battle, int side)
    {
        if (type == null || stack.Count == 0) return;
        glyph.text = BuildCard.Glyph(type);
        nameLabel.text = type.DisplayName;
        badge.transform.parent.gameObject.SetActive(stack.Count > 1);
        badge.text = $"x{stack.Count}";
        float cost = battle.ReinforceCost(side, stack[0]);
        bool affordable = battle.Requisition(side) >= cost;
        costLabel.text = $"{Mathf.RoundToInt(cost)} req";
        costLabel.color = affordable ? new Color(1f, 0.74f, 0.32f) : new Color(0.75f, 0.35f, 0.35f);
        if (frame != null) frame.color = affordable ? Color.white : new Color(0.6f, 0.6f, 0.65f);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        originalParent = rect.parent;
        originalSibling = rect.GetSiblingIndex();
        originalPosition = rect.position;
        rect.SetParent(canvas.transform, true);
        rect.SetAsLastSibling();
        foreach (Graphic graphic in GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
    }

    public void OnDrag(PointerEventData eventData)
    {
        rect.position = eventData.position;
        GroundSelection.Instance?.PreviewDrop(eventData.position, out _);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        foreach (Graphic graphic in GetComponentsInChildren<Graphic>()) graphic.raycastTarget = true;
        GroundSelection selection = GroundSelection.Instance;
        GroundBattleManager battle = GroundBattleManager.Instance;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        if (selection != null && battle != null && !overUi && selection.PreviewDrop(eventData.position, out Vector3 point))
        {
            bool all = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            int placed = 0;
            foreach (GroundUnitToken token in new List<GroundUnitToken>(stack))
            {
                if (!battle.ReinforceAt(battle.PlayerSide, token, point)) break;
                stack.Remove(token);
                placed++;
                if (!all) break;
            }
            if (placed == 0) Toast.Show("Not enough requisition");
        }
        else if (battle != null && !overUi) Toast.Show("Drop pods land near your landing zone or a point you hold");
        selection?.EndDropPreview();
        rect.SetParent(originalParent, true);
        rect.SetSiblingIndex(originalSibling);
        rect.position = originalPosition;
    }
}
