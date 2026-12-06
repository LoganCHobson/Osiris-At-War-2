using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

public class GroundSelection : MonoBehaviour
{
    public enum Mode { None, Strike, Ability, Guard, PriorityMove }

    public static GroundSelection Instance { get; private set; }

    public RectTransform selectionBox;
    public float dragThreshold = 8f;
    public LineRenderer strikePreview;
    public Transform circlePreview;
    public KeyCode secondAbilityKey = KeyCode.N;
    public KeyCode exitKey = KeyCode.U;
    public KeyCode evacuateKey = KeyCode.J;
    public KeyCode stopKey = KeyCode.H;
    public Animator clickMarker;
    public Color placedOrderColor = new Color(0.35f, 0.85f, 1f, 0.95f);
    public Color hoverOrderColor = new Color(0.45f, 1f, 0.55f, 0.8f);
    public Color attackOrderColor = new Color(1f, 0.35f, 0.25f, 0.9f);
    public float doubleClickTime = 0.35f;

    public readonly List<Squad> selected = new List<Squad>();
    public Mode Targeting { get; private set; }
    public GroundStrike PendingStrike { get; private set; }
    public int PendingSlot { get; private set; }
    public bool IsTargeting => Targeting != Mode.None;

    private Camera cam;
    private Vector2 dragStart;
    private bool dragging;
    private bool pressed;
    private bool aiming;
    private Vector3 aimStart;
    private readonly Dictionary<int, List<Squad>> groups = new Dictionary<int, List<Squad>>();
    private readonly Dictionary<Squad, Squad> guarding = new Dictionary<Squad, Squad>();
    private Squad lastClicked;
    private float lastClickTime;
    private float nextGuardCheck;
    private OrderPreview orderPreview;
    private readonly List<LineRenderer> paths = new List<LineRenderer>();
    private Material pathMaterial;

    private void Awake()
    {
        Instance = this;
        CursorManager.SurfaceMask = 1 << LayerMask.NameToLayer("Ground");
    }

    private void OnDestroy()
    {
        CursorManager.SurfaceMask = 0;
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        if (selectionBox != null) selectionBox.gameObject.SetActive(false);
        HidePreview();
    }

    public void BeginOrbitalTargeting() => BeginStrike(GroundStrike.Lance);

    public void BeginStrike(GroundStrike strike)
    {
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle == null || !battle.StrikeReady(battle.PlayerSide, strike)) return;
        Targeting = Mode.Strike;
        PendingStrike = strike;
        aiming = false;
    }

    public void BeginAbility(int slot)
    {
        Squad caster = Caster(slot);
        if (caster == null) return;
        GroundAbility ability = caster.Abilities[slot];
        if (!GroundBattleRules.Targeted(ability))
        {
            foreach (Squad squad in selected.ToList())
                if (squad.Abilities.Length > slot && squad.Abilities[slot] == ability) squad.UseAbility(slot, squad.Position);
            return;
        }
        Targeting = Mode.Ability;
        PendingSlot = slot;
    }

    public Squad Caster(int slot) => selected.FirstOrDefault(s => s != null && s.AbilityReady(slot));

    public GroundAbility SelectedAbility(int slot)
    {
        Squad first = selected.FirstOrDefault(s => s != null && s.Abilities.Length > slot);
        return first != null ? first.Abilities[slot] : GroundAbility.None;
    }

    public void BeginGuard()
    {
        if (selected.Count == 0) return;
        Targeting = Mode.Guard;
    }

    public void BeginPriorityMove()
    {
        if (selected.Count == 0) return;
        Targeting = Mode.PriorityMove;
    }

    public bool HasGroup(int number) => groups.TryGetValue(number, out List<Squad> group) && group.Any(s => s != null && s.Alive);

    public void SelectOnly(IEnumerable<Squad> squads) => Select(squads.ToList(), false);

    public void Deselect(Squad squad)
    {
        if (squad == null || !selected.Remove(squad)) return;
        squad.SetSelected(false);
    }

    public void CancelTargeting()
    {
        Targeting = Mode.None;
        aiming = false;
        HidePreview();
    }

    public void EvacuateSelected()
    {
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle == null) return;
        foreach (Squad squad in selected.ToList()) battle.Evacuate(squad);
    }

    public bool CanEvacuateSelected
    {
        get
        {
            GroundBattleManager battle = GroundBattleManager.Instance;
            return battle != null && selected.Any(s => s != null && battle.CanEvacuate(s));
        }
    }

    public void ExitSelected()
    {
        foreach (Squad squad in selected.ToList())
        {
            if (squad == null) continue;
            if (squad.Garrisoned) squad.LeaveGarrison();
            else if (squad.cargo != null) squad.cargo.EjectAll(0f);
        }
    }

    private void Update()
    {
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle == null || battle.PlayerSide < 0 || battle.Over || battle.Briefing || battle.Replaying || GameSpeed.MenuPaused) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        selected.RemoveAll(s => s == null || !s.Alive);

        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        UpdateCursor(battle, overUi);

        if (Targeting != Mode.None)
        {
            UpdateTargeting(battle, overUi);
            return;
        }

        if (Input.GetMouseButtonDown(0) && !overUi)
        {
            pressed = true;
            dragging = false;
            dragStart = Input.mousePosition;
        }
        if (pressed && Input.GetMouseButton(0))
        {
            if (!dragging && Vector2.Distance(dragStart, Input.mousePosition) > dragThreshold) dragging = true;
            if (dragging) DrawBox(dragStart, Input.mousePosition);
        }
        if (pressed && Input.GetMouseButtonUp(0))
        {
            pressed = false;
            if (dragging) BoxSelect(battle.PlayerSide, dragStart, Input.mousePosition);
            else ClickSelect(battle.PlayerSide);
            dragging = false;
            if (selectionBox != null) selectionBox.gameObject.SetActive(false);
        }

        UpdateGuards();
        if (Input.GetMouseButtonDown(1) && !overUi && selected.Count > 0) Command(battle);
        if (Input.GetKeyDown(stopKey)) foreach (Squad squad in selected) { guarding.Remove(squad); squad.Stop(); }
        if (Keybinds.Down(KeyAction.Guard)) BeginGuard();
        if (Keybinds.Down(KeyAction.PriorityMove)) BeginPriorityMove();
        HandleGroups(battle);
        if (Input.GetKeyDown(Keybinds.Get(KeyAction.Ability))) BeginAbility(0);
        if (Input.GetKeyDown(secondAbilityKey)) BeginAbility(1);
        if (Input.GetKeyDown(exitKey)) ExitSelected();
        if (Input.GetKeyDown(evacuateKey)) EvacuateSelected();
        if (Input.GetKeyDown(KeyCode.A) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
            Select(Squad.All.Where(s => s.Alive && s.Side == battle.PlayerSide && !s.escort), false);
    }

    private void UpdateTargeting(GroundBattleManager battle, bool overUi)
    {
        if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape))
        {
            CancelTargeting();
            return;
        }
        bool hasPoint = GroundPoint(out Vector3 point);

        if (Targeting == Mode.Guard)
        {
            if (Input.GetMouseButtonDown(0) && !overUi)
            {
                Squad ward = SquadUnderMouse(battle.PlayerSide, true);
                if (ward != null && ward.Side == battle.PlayerSide)
                    foreach (Squad squad in selected.Where(s => s != ward)) guarding[squad] = ward;
                CancelTargeting();
            }
            return;
        }

        if (Targeting == Mode.PriorityMove)
        {
            if (Input.GetMouseButtonDown(0) && !overUi && hasPoint)
            {
                MoveFormation(point, false);
                CancelTargeting();
            }
            return;
        }

        if (Targeting == Mode.Ability)
        {
            Squad caster = Caster(PendingSlot);
            if (caster == null)
            {
                CancelTargeting();
                return;
            }
            GroundAbility ability = caster.Abilities[PendingSlot];
            float range = GroundBattleRules.AbilityRange(ability, caster.type);
            if (hasPoint) ShowCircle(point, ability == GroundAbility.Barrage ? 7f : ability == GroundAbility.Smoke ? 8f : ability == GroundAbility.Emp ? 6f : 3.5f,
                GroundBattleRules.FlatDistance(point, caster.Position) <= range);
            if (Input.GetMouseButtonDown(0) && !overUi && hasPoint)
            {
                Squad user = selected.Where(s => s != null && s.AbilityReady(PendingSlot) && s.Abilities[PendingSlot] == ability)
                    .OrderBy(s => GroundBattleRules.FlatDistance(s.Position, point)).FirstOrDefault();
                if (user != null && !user.UseAbility(PendingSlot, point) && GroundBattleRules.FlatDistance(point, user.Position) > range)
                {
                    Vector3 approach = point + (user.Position - point).normalized * (range * 0.85f);
                    user.MoveTo(approach, false);
                }
                CancelTargeting();
            }
            return;
        }

        if (GroundBattleRules.IsAirRun(PendingStrike))
        {
            if (!aiming)
            {
                if (hasPoint) ShowLine(point, GroundBattleManager.RunEnd(point, point + cam.transform.forward, GroundBattleRules.RunLength(PendingStrike)));
                if (Input.GetMouseButtonDown(0) && !overUi && hasPoint)
                {
                    aiming = true;
                    aimStart = point;
                }
                return;
            }
            if (hasPoint) ShowLine(aimStart, GroundBattleManager.RunEnd(aimStart, point, GroundBattleRules.RunLength(PendingStrike)));
            if (Input.GetMouseButtonUp(0))
            {
                Vector3 toward = hasPoint && GroundBattleRules.FlatDistance(point, aimStart) > 2f ? point : aimStart + cam.transform.forward;
                battle.CallStrike(battle.PlayerSide, PendingStrike, aimStart, toward);
                CancelTargeting();
            }
            return;
        }

        float radius = PendingStrike == GroundStrike.Bombardment ? GroundBattleRules.BombardmentRadius : GroundBattleRules.OrbitalStrikeRadius;
        if (hasPoint) ShowCircle(point, radius, true);
        if (Input.GetMouseButtonDown(0) && !overUi && hasPoint)
        {
            battle.CallStrike(battle.PlayerSide, PendingStrike, point, point);
            CancelTargeting();
        }
    }

    public bool PreviewDrop(Vector2 screen, out Vector3 point)
    {
        point = Vector3.zero;
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle == null || cam == null) return false;
        Ray ray = cam.ScreenPointToRay(screen);
        if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, 1 << LayerMask.NameToLayer("Ground")))
        {
            HidePreview();
            return false;
        }
        point = hit.point;
        bool valid = battle.CanDropAt(battle.PlayerSide, point);
        ShowCircle(point, 6f, valid);
        return valid;
    }

    public void EndDropPreview() => HidePreview();

    private void ShowCircle(Vector3 at, float radius, bool valid)
    {
        if (strikePreview != null) strikePreview.gameObject.SetActive(false);
        if (circlePreview == null) return;
        circlePreview.gameObject.SetActive(true);
        circlePreview.position = at + Vector3.up * 0.4f;
        circlePreview.localScale = new Vector3(radius * 2f, 1f, radius * 2f);
        Renderer renderer = circlePreview.GetComponentInChildren<Renderer>();
        if (renderer != null)
        {
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            Color color = valid ? new Color(1f, 0.55f, 0.1f, 0.5f) : new Color(1f, 0.1f, 0.1f, 0.35f);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
        }
    }

    private void ShowLine(Vector3 from, Vector3 to)
    {
        if (circlePreview != null) circlePreview.gameObject.SetActive(false);
        if (strikePreview == null) return;
        strikePreview.gameObject.SetActive(true);
        strikePreview.positionCount = 2;
        strikePreview.startWidth = strikePreview.endWidth = GroundBattleRules.BombingRunWidth * 2f;
        strikePreview.SetPosition(0, from + Vector3.up * 0.6f);
        strikePreview.SetPosition(1, to + Vector3.up * 0.6f);
    }

    private void HidePreview()
    {
        if (strikePreview != null) strikePreview.gameObject.SetActive(false);
        if (circlePreview != null) circlePreview.gameObject.SetActive(false);
    }

    private void DrawBox(Vector2 a, Vector2 b)
    {
        if (selectionBox == null) return;
        selectionBox.gameObject.SetActive(true);
        Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b);
        Canvas canvas = selectionBox.GetComponentInParent<Canvas>();
        float scale = canvas != null ? canvas.scaleFactor : 1f;
        selectionBox.anchorMin = selectionBox.anchorMax = Vector2.zero;
        selectionBox.pivot = Vector2.zero;
        selectionBox.anchoredPosition = min / scale;
        selectionBox.sizeDelta = (max - min) / scale;
    }

    private void BoxSelect(int side, Vector2 a, Vector2 b)
    {
        Rect rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        List<Squad> inside = Squad.All.Where(s =>
        {
            if (!s.Alive || s.Side != side || s.escort) return false;
            Vector3 screen = cam.WorldToScreenPoint(s.Position);
            return screen.z > 0f && rect.Contains(screen);
        }).ToList();
        Select(inside, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
    }

    private void ClickSelect(int side)
    {
        Squad hit = SquadUnderMouse(side, true);
        bool add = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (hit != null && hit.Side == side && !hit.escort)
        {
            bool twice = hit == lastClicked && Time.unscaledTime - lastClickTime <= doubleClickTime;
            lastClicked = twice ? null : hit;
            lastClickTime = Time.unscaledTime;
            if (twice) Select(Squad.All.Where(s => s.Alive && s.Side == side && !s.escort && s.type == hit.type && OnScreen(s)), add);
            else Select(new[] { hit }, add);
        }
        else if (!add) Select(new Squad[0], false);
    }

    private void Select(IEnumerable<Squad> squads, bool add)
    {
        if (!add)
        {
            foreach (Squad squad in selected) if (squad != null) squad.SetSelected(false);
            selected.Clear();
        }
        foreach (Squad squad in squads)
        {
            if (selected.Contains(squad)) continue;
            selected.Add(squad);
            squad.SetSelected(true);
        }
    }

    private bool OnScreen(Squad squad)
    {
        Vector3 screen = cam.WorldToScreenPoint(squad.Position);
        return screen.z > 0f && screen.x >= 0f && screen.y >= 0f && screen.x <= Screen.width && screen.y <= Screen.height;
    }

    private void HandleGroups(GroundBattleManager battle)
    {
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        for (int number = 0; number <= 9; number++)
        {
            if (!Input.GetKeyDown(KeyCode.Alpha0 + number)) continue;
            if (ctrl)
            {
                groups[number] = selected.Where(s => s != null && s.Alive).ToList();
                Toast.Show($"Group {number} set ({groups[number].Count} squads)");
            }
            else if (HasGroup(number))
            {
                Select(groups[number].Where(s => s != null && s.Alive), shift);
            }
            return;
        }
    }

    private void UpdateGuards()
    {
        if (guarding.Count == 0 || Time.time < nextGuardCheck) return;
        nextGuardCheck = Time.time + 1f;
        foreach (Squad squad in guarding.Keys.ToList())
        {
            Squad ward = guarding[squad];
            if (squad == null || !squad.Alive || ward == null || !ward.Alive)
            {
                guarding.Remove(squad);
                continue;
            }
            if (GroundBattleRules.FlatDistance(squad.Position, ward.Position) > 12f)
            {
                Vector3 offset = squad.Position - ward.Position;
                offset.y = 0f;
                squad.MoveTo(ward.Position + (offset.sqrMagnitude > 0.1f ? offset.normalized : Vector3.back) * 6f, true);
            }
        }
    }

    private void Command(GroundBattleManager battle)
    {
        foreach (Squad squad in selected) guarding.Remove(squad);
        Squad enemy = SquadUnderMouse(battle.PlayerSide, false);
        if (enemy != null && enemy.Side != battle.PlayerSide)
        {
            foreach (Squad squad in selected) squad.Attack(enemy);
            Mark(enemy.Position);
            return;
        }

        Squad friend = SquadUnderMouse(battle.PlayerSide, true);
        if (friend != null && friend.cargo != null && !selected.Contains(friend))
        {
            foreach (Squad squad in selected.Where(s => s.type.CanGarrison)) if (friend.cargo.Accepts(squad)) squad.Enter(friend.cargo);
            if (selected.Any(s => s.type.CanGarrison)) return;
        }

        ObjectiveStructure structure = StructureUnderMouse();
        if (structure != null && structure.Alive && structure.Side != battle.PlayerSide)
        {
            foreach (Squad squad in selected) squad.Attack(structure);
            Mark(structure.Position);
            return;
        }
        if (!GroundPoint(out Vector3 point)) return;

        GroundGarrison building = GroundGarrison.Nearest(point, 4f);
        if (building != null && !building.IsVehicle)
        {
            List<Squad> infantry = selected.Where(s => s.type.CanGarrison && building.Accepts(s)).ToList();
            if (infantry.Count > 0)
            {
                infantry[0].Enter(building);
                foreach (Squad other in selected.Where(s => s != infantry[0])) other.MoveTo(point + Random.insideUnitSphere * 5f, false);
                return;
            }
        }

        MoveFormation(point, Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
    }

    private void MoveFormation(Vector3 point, bool attackMove)
    {
        foreach (Squad squad in selected) guarding.Remove(squad);
        Vector3 centre = Vector3.zero;
        foreach (Squad squad in selected) centre += squad.Position;
        centre /= selected.Count;
        Vector3 forward = point - centre;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.1f ? forward.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        List<Squad> ordered = selected.OrderBy(s => Vector3.Dot(s.Position - centre, right)).ToList();
        float spacing = 7f;
        for (int i = 0; i < ordered.Count; i++)
        {
            Vector3 slot = point + right * ((i - (ordered.Count - 1) * 0.5f) * spacing);
            ordered[i].MoveTo(slot, attackMove);
        }
        Mark(point);
    }

    private List<Vector3> FormationSlots(Vector3 point)
    {
        List<Vector3> slots = new List<Vector3>();
        if (selected.Count == 0) return slots;
        Vector3 centre = Vector3.zero;
        foreach (Squad squad in selected) centre += squad.Position;
        centre /= selected.Count;
        Vector3 forward = point - centre;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.1f ? forward.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        for (int i = 0; i < selected.Count; i++)
        {
            Vector3 slot = point + right * ((i - (selected.Count - 1) * 0.5f) * 7f);
            slot.y = GroundBattleManager.GroundHeight(slot);
            slots.Add(slot);
        }
        return slots;
    }

    private void Mark(Vector3 point)
    {
        if (clickMarker == null) return;
        clickMarker.transform.position = point + Vector3.up * 0.3f;
        clickMarker.gameObject.SetActive(true);
        clickMarker.Play("GroundMarker", 0, 0f);
    }

    private void UpdateCursor(GroundBattleManager battle, bool overUi)
    {
        CursorManager cursor = CursorManager.Instance;
        if (cursor == null) return;
        if (overUi)
        {
            cursor.SetMarkerType(CursorManager.CursorType.None);
            return;
        }
        if (Targeting == Mode.Guard)
        {
            cursor.SetMarkerType(SquadUnderMouse(battle.PlayerSide, true) != null ? CursorManager.CursorType.Selectable : CursorManager.CursorType.None);
            return;
        }
        if (Targeting == Mode.Strike || Targeting == Mode.Ability)
        {
            cursor.SetMarkerType(CursorManager.CursorType.Attackable);
            return;
        }
        if (Targeting == Mode.PriorityMove)
        {
            cursor.SetMarkerType(CursorManager.CursorType.Walkable);
            return;
        }
        bool any = selected.Count > 0;
        Squad enemy = any ? SquadUnderMouse(battle.PlayerSide, false) : null;
        ObjectiveStructure structure = any && enemy == null ? StructureUnderMouse() : null;
        if (enemy != null || (structure != null && structure.Alive && structure.Side != battle.PlayerSide)) cursor.SetMarkerType(CursorManager.CursorType.Attackable);
        else if (SquadUnderMouse(battle.PlayerSide, true) != null) cursor.SetMarkerType(CursorManager.CursorType.Selectable);
        else if (any && GroundPoint(out _)) cursor.SetMarkerType(CursorManager.CursorType.Walkable);
        else cursor.SetMarkerType(CursorManager.CursorType.None);
    }

    private void LateUpdate()
    {
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (orderPreview == null)
        {
            orderPreview = new GameObject("GroundOrderPreview").AddComponent<OrderPreview>();
            orderPreview.ringRadius = 3f;
            orderPreview.lineWidth = 0.35f;
        }
        orderPreview.BeginFrame();
        int used = 0;
        bool live = battle != null && battle.PlayerSide >= 0 && !battle.Over && !battle.Briefing && !battle.Replaying && cam != null;
        if (live)
        {
            foreach (Squad squad in selected)
            {
                if (squad == null || !squad.Alive || !squad.HasOrder) continue;
                UnityEngine.AI.NavMeshAgent agent = squad.Agent;
                if (agent == null || !agent.enabled || !agent.hasPath) continue;
                Vector3[] corners = agent.path.corners;
                if (corners.Length < 2) continue;
                LineRenderer line = PathLine(used++);
                line.positionCount = corners.Length;
                for (int i = 0; i < corners.Length; i++) line.SetPosition(i, corners[i] + Vector3.up * 0.5f);
                line.SetPosition(0, squad.Position + Vector3.up * 0.5f);
                Color color = squad.Engaging != null ? attackOrderColor : placedOrderColor;
                line.startColor = new Color(color.r, color.g, color.b, color.a * 0.25f);
                line.endColor = color;
                line.enabled = true;
                orderPreview.Add(corners[corners.Length - 1] + Vector3.up * 0.4f, 0f, color);
            }
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (Time.timeScale == 0f && Targeting == Mode.None && selected.Count > 0 && !overUi && GroundPoint(out Vector3 hover))
                foreach (Vector3 slot in FormationSlots(hover)) orderPreview.Add(slot + Vector3.up * 0.4f, 0f, hoverOrderColor);
        }
        for (int i = used; i < paths.Count; i++) paths[i].enabled = false;
        orderPreview.EndFrame();
    }

    private LineRenderer PathLine(int index)
    {
        while (paths.Count <= index)
        {
            if (pathMaterial == null) pathMaterial = new Material(Shader.Find("Sprites/Default"));
            GameObject go = new GameObject("OrderPath");
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = pathMaterial;
            line.widthMultiplier = 0.35f;
            line.numCornerVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            paths.Add(line);
        }
        return paths[index];
    }

    private Squad SquadUnderMouse(int playerSide, bool friendly)
    {
        Squad best = null;
        float bestDistance = 40f;
        foreach (Squad squad in Squad.All)
        {
            if (!squad.Alive || !squad.Shown || (squad.Garrisoned && squad.Side != playerSide)) continue;
            if (friendly != (squad.Side == playerSide)) continue;
            Vector3 screen = cam.WorldToScreenPoint(squad.Position + Vector3.up);
            if (screen.z < 0f) continue;
            float distance = Vector2.Distance(screen, Input.mousePosition);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = squad;
            }
        }
        return best;
    }

    private ObjectiveStructure StructureUnderMouse()
    {
        if (!GroundPoint(out Vector3 point)) return null;
        return ObjectiveStructure.All.FirstOrDefault(o => GroundBattleRules.FlatDistance(o.Position, point) <= o.Radius + 1f);
    }

    private bool GroundPoint(out Vector3 point)
    {
        point = Vector3.zero;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        int mask = 1 << LayerMask.NameToLayer("Ground");
        if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, mask)) return false;
        point = hit.point;
        return true;
    }
}
