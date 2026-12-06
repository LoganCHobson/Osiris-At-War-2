using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SideViewStrip : MonoBehaviour
{
    private const float RefreshInterval = 0.1f;
    private const string PrefKey = "osiris.sideView";

    private static readonly Color Friendly = new Color(0.35f, 0.8f, 1f, 0.85f);
    private static readonly Color Enemy = new Color(1f, 0.4f, 0.35f, 0.85f);
    private static readonly Color SelectedColor = new Color(0.75f, 1f, 0.8f, 1f);

    public RectTransform panel;
    public RectTransform plot;
    public SideViewDot dotPrefab;

    private readonly List<SideViewDot> dots = new List<SideViewDot>();
    private float nextRefreshAt;
    private bool visible = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "BattleScene" || FindFirstObjectByType<SideViewStrip>() != null) return;
        UIPrefabs.Spawn<SideViewStrip>("SideViewStrip");
    }

    private void Awake()
    {
        try { visible = PlayerPrefs.GetInt(PrefKey, 1) == 1; } catch { visible = true; }
        panel.gameObject.SetActive(visible);
    }

    private void Update()
    {
        if (Keybinds.Down(KeyAction.SideView))
        {
            visible = !visible;
            panel.gameObject.SetActive(visible);
            PlayerPrefs.SetInt(PrefKey, visible ? 1 : 0);
        }

        if (!visible || Time.unscaledTime < nextRefreshAt) return;
        nextRefreshAt = Time.unscaledTime + RefreshInterval;
        Refresh();
    }

    private void Refresh()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 across = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
        Vector3 focus = cam.transform.position + cam.transform.forward * 100f;
        bool playerAttacker = GameManager.Instance == null || GameManager.Instance.PlayerIsAttacker;

        float min = float.MaxValue, max = float.MinValue;
        foreach (ShipAltitude ship in ShipAltitude.All)
        {
            if (!Alive(ship)) continue;
            float x = Vector3.Dot(ship.transform.position - focus, across);
            min = Mathf.Min(min, x);
            max = Mathf.Max(max, x);
        }
        if (min > max)
        {
            foreach (SideViewDot dot in dots) dot.gameObject.SetActive(false);
            return;
        }
        float span = Mathf.Max(200f, max - min) * 1.1f;
        float centre = (min + max) * 0.5f;
        Vector2 size = plot.rect.size;

        int used = 0;
        foreach (ShipAltitude ship in ShipAltitude.All)
        {
            if (!Alive(ship)) continue;
            if (used == dots.Count) dots.Add(CreateDot());
            SideViewDot dot = dots[used++];

            UnitHealthManager health = ship.GetComponent<UnitHealthManager>();
            SpaceUnit unit = ship.GetComponent<SpaceUnit>();
            bool mine = health == null || health.isAttackerSide == playerAttacker;
            bool selected = mine && unit != null && unit.isSelected;

            float x = (Vector3.Dot(ship.transform.position - focus, across) - centre) / span;
            float y = ship.Altitude / ShipAltitude.MaxAltitude * 0.5f;
            float dotSize = (ship.Airborne ? 4f : Mathf.Clamp(ship.Radius * 0.12f, 5f, 11f)) * (selected ? 1.5f : 1f);

            RectTransform rect = (RectTransform)dot.transform;
            dot.gameObject.SetActive(true);
            rect.anchoredPosition = new Vector2(x * size.x, y * size.y);
            rect.sizeDelta = new Vector2(dotSize, dotSize);
            dot.image.color = selected ? SelectedColor : mine ? Friendly : Enemy;
            dot.unit = mine ? unit : null;
        }

        for (int i = used; i < dots.Count; i++) dots[i].gameObject.SetActive(false);
    }

    private static bool Alive(ShipAltitude ship)
    {
        if (ship == null || !ship.isActiveAndEnabled) return false;
        UnitHealthManager health = ship.GetComponent<UnitHealthManager>();
        return health == null || (!health.IsDead && BattleSensors.PlayerCanSee(health));
    }

    private SideViewDot CreateDot() => Instantiate(dotPrefab, plot, false);
}
