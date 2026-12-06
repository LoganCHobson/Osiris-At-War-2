using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class HeroMarkers : MonoBehaviour
{
    public const float Size = 54f;
    private const float MinScale = 0.65f;
    private static readonly Color Friendly = new Color(0.35f, 0.8f, 1f);
    private static readonly Color Enemy = new Color(1f, 0.4f, 0.35f);

    public RectTransform root;
    public HeroCard markerPrefab;

    private readonly Dictionary<UnitHealthManager, HeroCard> markers = new Dictionary<UnitHealthManager, HeroCard>();
    private readonly List<UnitHealthManager> stale = new List<UnitHealthManager>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "BattleScene" || FindFirstObjectByType<HeroMarkers>() != null) return;
        UIPrefabs.Spawn<HeroMarkers>("HeroMarkers");
    }

    private void LateUpdate()
    {
        Camera cam = Camera.main;
        bool show = cam != null && !CinematicCamera.Active;
        bool playerAttacker = GameManager.Instance == null || GameManager.Instance.PlayerIsAttacker;
        RectTransform canvasRect = (RectTransform)root.parent;

        stale.Clear();
        stale.AddRange(markers.Keys);

        foreach ((HeroDefinition hero, UnitHealthManager unit, bool attackerSide) in HeroForces.OnField())
        {
            stale.Remove(unit);
            if (!markers.TryGetValue(unit, out HeroCard marker))
            {
                marker = Create(hero);
                markers[unit] = marker;
            }

            bool mine = attackerSide == playerAttacker;
            Vector3 anchor = unit.transform.position + Vector3.up * Lift(unit);
            Vector3 screen = show ? cam.WorldToScreenPoint(anchor) : Vector3.zero;
            bool visible = show && screen.z > 0f && BattleSensors.PlayerCanSee(unit)
                && screen.x > -Size && screen.x < Screen.width + Size && screen.y > -Size && screen.y < Screen.height + Size;
            RectTransform rect = (RectTransform)marker.transform;
            marker.gameObject.SetActive(visible);
            if (!visible) continue;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);
            rect.anchoredPosition = local;
            float scale = Mathf.Clamp(600f / Mathf.Max(1f, screen.z), MinScale, 1f);
            rect.localScale = Vector3.one * scale;
            marker.frame.color = mine ? Friendly : Enemy;
            marker.label.color = mine ? Friendly : Enemy;
            marker.unit = unit;
            marker.mine = mine;
        }

        foreach (UnitHealthManager gone in stale)
        {
            if (markers.TryGetValue(gone, out HeroCard marker) && marker != null) Destroy(marker.gameObject);
            markers.Remove(gone);
        }
    }

    private static float Lift(UnitHealthManager unit)
    {
        ShipAltitude altitude = unit.GetComponent<ShipAltitude>();
        return altitude != null ? altitude.HalfHeight + altitude.Radius * 0.35f + 12f : 30f;
    }

    private HeroCard Create(HeroDefinition hero)
    {
        HeroCard marker = Instantiate(markerPrefab, root, false);
        marker.name = hero.id;
        marker.portrait.sprite = hero.Portrait;
        marker.portrait.enabled = hero.Portrait != null;
        marker.label.text = hero.name;
        return marker;
    }
}
