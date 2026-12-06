using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HardpointOverlay : MonoBehaviour
{
    public float SnapPixels = 30f;
    public float iconSize = 18f, hoveredSize = 28f, lockSize = 40f;
    public float stickySeconds = 0.8f;

    public HardpointHealth HoveredHardpoint { get; private set; }
    public HardpointManager FocusShip { get; private set; }

    public enum Kind { Weapon, PointDefence, Engine, Shield, System }

    public RectTransform root;
    public TMP_Text label;
    public Image iconPrefab;
    public LineRenderer linePrefab;
    public Sprite diamond, triangle, circle, square, bracket;

    private readonly List<Image> icons = new List<Image>();
    private readonly List<Image> locks = new List<Image>();
    private readonly List<LineRenderer> lines = new List<LineRenderer>();
    private HardpointManager hoveredShip;
    private float hoveredShipUntil;
    private readonly HashSet<HardpointManager> shown = new HashSet<HardpointManager>();
    private readonly HashSet<Transform> lockedTargets = new HashSet<Transform>();

    private void Awake()
    {
        label.enabled = false;
    }

    public void UpdateOverlay(Camera cam, List<SpaceUnit> selected, LayerMask enemyLayer, bool pointerFree)
    {
        HoveredHardpoint = null;
        FocusShip = null;
        if (cam == null || CinematicCamera.Active) { HideAll(); return; }
        Vector2 mouse = Input.mousePosition;

        if (pointerFree && Physics.Raycast(cam.ScreenPointToRay(mouse), out RaycastHit hit, Mathf.Infinity, enemyLayer))
        {
            HardpointManager ship = hit.collider.GetComponentInParent<HardpointManager>();
            if (ship != null) { hoveredShip = ship; hoveredShipUntil = Time.unscaledTime + stickySeconds; }
        }
        if (hoveredShip != null && (Time.unscaledTime > hoveredShipUntil || !Alive(hoveredShip))) hoveredShip = null;

        lockedTargets.Clear();
        shown.Clear();
        foreach (SpaceUnit unit in selected)
        {
            if (unit == null || !unit.TryGetComponent(out HardpointManager own) || own.OrderedTarget == null) continue;
            HardpointManager target = own.OrderedTarget.GetComponentInParent<HardpointManager>();
            if (target == null || !Alive(target) || !Visible(target)) continue;
            lockedTargets.Add(own.OrderedTarget);
            shown.Add(target);
        }
        if (hoveredShip != null && Visible(hoveredShip)) shown.Add(hoveredShip);

        int used = 0;
        float best = SnapPixels;
        Image bestIcon = null;
        bool selecting = selected.Count > 0 && pointerFree;
        foreach (HardpointManager ship in shown)
        {
            foreach (HardpointHealth hardpoint in ship.hardpoints)
            {
                if (hardpoint == null || hardpoint.Destroyed || hardpoint.currentHealth <= 0f) continue;
                Vector3 screen = cam.WorldToScreenPoint(hardpoint.transform.position);
                if (screen.z <= 0f) continue;

                Image icon = Pooled(icons, used++, "HardpointIcon");
                icon.sprite = SpriteFor(KindOf(hardpoint));
                float health = hardpoint.maxHealth > 0f ? Mathf.Clamp01(hardpoint.currentHealth / hardpoint.maxHealth) : 1f;
                icon.color = health > 0.5f ? Color.Lerp(new Color(1f, 0.85f, 0.2f), new Color(0.35f, 1f, 0.45f), (health - 0.5f) * 2f)
                                           : Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(1f, 0.85f, 0.2f), health * 2f);
                icon.rectTransform.position = new Vector3(screen.x, screen.y, 0f);
                icon.rectTransform.sizeDelta = Vector2.one * iconSize;
                icon.enabled = true;

                float distance = Vector2.Distance(mouse, screen);
                if (selecting && distance < best)
                {
                    best = distance;
                    bestIcon = icon;
                    HoveredHardpoint = hardpoint;
                    FocusShip = ship;
                }
            }
        }
        for (int i = used; i < icons.Count; i++) icons[i].enabled = false;
        if (FocusShip == null) FocusShip = hoveredShip;

        if (bestIcon != null)
        {
            bestIcon.rectTransform.sizeDelta = Vector2.one * hoveredSize;
            bestIcon.transform.SetAsLastSibling();
            float health = HoveredHardpoint.maxHealth > 0f ? HoveredHardpoint.currentHealth / HoveredHardpoint.maxHealth : 1f;
            label.text = $"{Name(KindOf(HoveredHardpoint))}  {health:P0}";
            label.rectTransform.position = new Vector3(mouse.x + 22f, mouse.y - 18f, 0f);
            label.enabled = true;
        }
        else
        {
            label.enabled = false;
        }

        int lockUsed = 0;
        foreach (Transform target in lockedTargets)
        {
            Vector3 screen = cam.WorldToScreenPoint(target.position);
            if (screen.z <= 0f) continue;
            Image mark = Pooled(locks, lockUsed++, "TargetLock");
            mark.sprite = bracket;
            mark.color = new Color(1f, 0.3f, 0.25f, 0.95f);
            mark.rectTransform.position = new Vector3(screen.x, screen.y, 0f);
            mark.rectTransform.sizeDelta = Vector2.one * lockSize;
            mark.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Time.unscaledTime * 45f % 90f);
            mark.enabled = true;
        }
        for (int i = lockUsed; i < locks.Count; i++) locks[i].enabled = false;

        int lineUsed = 0;
        foreach (SpaceUnit unit in selected)
        {
            if (unit == null || !unit.TryGetComponent(out HardpointManager own) || own.OrderedTarget == null) continue;
            if (!lockedTargets.Contains(own.OrderedTarget)) continue;
            LineRenderer line = Line(lineUsed++);
            line.SetPosition(0, unit.transform.position);
            line.SetPosition(1, own.OrderedTarget.position);
            line.enabled = true;
        }
        for (int i = lineUsed; i < lines.Count; i++) lines[i].enabled = false;
    }

    public void HideAll()
    {
        foreach (Image image in icons) image.enabled = false;
        foreach (Image image in locks) image.enabled = false;
        foreach (LineRenderer line in lines) line.enabled = false;
        if (label != null) label.enabled = false;
        HoveredHardpoint = null;
        FocusShip = null;
    }

    public static List<HardpointHealth> CycleOrder(HardpointManager ship)
    {
        List<HardpointHealth> live = ship.hardpoints.FindAll(h => h != null && !h.Destroyed && h.currentHealth > 0f);
        live.Sort((a, b) =>
        {
            int order = Rank(KindOf(a)).CompareTo(Rank(KindOf(b)));
            return order != 0 ? order : a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex());
        });
        return live;
    }

    private static int Rank(Kind kind) => kind switch { Kind.Engine => 0, Kind.Shield => 1, Kind.Weapon => 2, Kind.PointDefence => 3, _ => 4 };

    public static Kind KindOf(HardpointHealth hardpoint)
    {
        if (hardpoint.GetComponent<EngineHardpoint>() != null) return Kind.Engine;
        Transform ship = hardpoint.GetComponentInParent<HardpointManager>() != null ? hardpoint.GetComponentInParent<HardpointManager>().transform : null;
        if (ship != null && ShieldGenerator.LiveGenerator(ship.gameObject) == hardpoint) return Kind.Shield;
        if (hardpoint.TryGetComponent(out TurretController turret)) return turret.gatling || turret.beam ? Kind.PointDefence : Kind.Weapon;
        return Kind.System;
    }

    public static string Name(Kind kind) => kind switch
    {
        Kind.Engine => "ENGINE",
        Kind.Shield => "SHIELD GENERATOR",
        Kind.Weapon => "WEAPON",
        Kind.PointDefence => "POINT DEFENCE",
        _ => "SYSTEM"
    };

    private Sprite SpriteFor(Kind kind) => kind switch
    {
        Kind.Engine => triangle,
        Kind.Shield => circle,
        Kind.Weapon => diamond,
        Kind.PointDefence => diamond,
        _ => square
    };

    private static bool Alive(HardpointManager ship)
    {
        UnitHealthManager health = ship != null ? ship.GetComponent<UnitHealthManager>() : null;
        return ship != null && (health == null || !health.IsDead);
    }

    private static bool Visible(HardpointManager ship)
    {
        UnitHealthManager health = ship.GetComponent<UnitHealthManager>();
        return health == null || BattleSensors.PlayerCanSee(health);
    }

    private Image Pooled(List<Image> pool, int index, string name)
    {
        while (pool.Count <= index)
        {
            Image image = Instantiate(iconPrefab, root, false);
            image.name = name;
            image.enabled = false;
            pool.Add(image);
        }
        return pool[index];
    }

    private LineRenderer Line(int index)
    {
        while (lines.Count <= index)
        {
            LineRenderer line = Instantiate(linePrefab, transform, false);
            line.name = "TargetLine";
            line.enabled = false;
            lines.Add(line);
        }
        return lines[index];
    }

    public enum Shape { Diamond, Triangle, Circle, Square, Bracket }

    public static float Distance(Shape shape, float u, float v)
    {
        switch (shape)
        {
            case Shape.Diamond: return (Mathf.Abs(u) + Mathf.Abs(v) - 0.95f) * 0.7071f;
            case Shape.Circle: return Mathf.Sqrt(u * u + v * v) - 0.9f;
            case Shape.Square: return Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) - 0.78f;
            case Shape.Triangle:
            {
                float a = -v - 0.75f;
                float b = (v * 0.5f + u * 0.866f) - 0.55f;
                float c = (v * 0.5f - u * 0.866f) - 0.55f;
                return Mathf.Max(a, Mathf.Max(b, c));
            }
            case Shape.Bracket:
            {
                float ring = Mathf.Abs(Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) - 0.8f) - 0.14f;
                bool corner = Mathf.Abs(u) > 0.35f && Mathf.Abs(v) > 0.35f;
                return corner ? ring : 1f;
            }
        }
        return 1f;
    }
}
