using System.Collections.Generic;
using UnityEngine;

public class BattleMinefield : MonoBehaviour
{
    public const int MinesPerLevel = 12;
    public const float TriggerRadius = 16f;
    public const float SweepRadius = 26f;
    public const float MineDamage = 260f;
    public const float BandDistance = 230f;
    public const float BandWidth = 360f;
    public const float BandDepth = 170f;
    public const float CheckInterval = 0.25f;

    private class Mine
    {
        public Vector3 position;
        public GameObject marker;
    }

    public static BattleMinefield Instance { get; private set; }

    private readonly List<Mine> mines = new List<Mine>();
    private float nextCheckAt;

    public int Remaining => mines.Count;

    public static BattleMinefield Lay(Transform parent, int level, Vector2 attacker, Vector2 defender, System.Random random)
    {
        if (level <= 0) return null;
        BattleMinefield field = new GameObject("Minefield").AddComponent<BattleMinefield>();
        field.transform.SetParent(parent, false);
        Vector2 forward = (attacker - defender).sqrMagnitude > 1f ? (attacker - defender).normalized : Vector2.up;
        Vector2 side = new Vector2(forward.y, -forward.x);
        Vector2 centre = defender + forward * BandDistance;
        Color colour = new Color(0.25f, 0.06f, 0.05f);
        for (int i = 0; i < level * MinesPerLevel; i++)
        {
            float across = ((float)random.NextDouble() - 0.5f) * BandWidth;
            float deep = ((float)random.NextDouble() - 0.5f) * BandDepth;
            Vector2 flat = centre + side * across + forward * deep;
            Vector3 position = new Vector3(flat.x, 0f, flat.y);
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(marker.GetComponent<Collider>());
            marker.name = "Mine";
            marker.transform.SetParent(field.transform, false);
            marker.transform.position = position;
            marker.transform.localScale = Vector3.one * 2.4f;
            Renderer renderer = marker.GetComponent<Renderer>();
            if (renderer != null) renderer.material.color = colour;
            field.mines.Add(new Mine { position = position, marker = marker });
        }
        return field;
    }

    private void Awake() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (Time.time < nextCheckAt || mines.Count == 0) return;
        nextCheckAt = Time.time + CheckInterval;

        foreach (UnitHealthManager unit in UnitHealthManager.Active)
        {
            if (unit == null || unit.IsDead || !unit.isAttackerSide || unit.IsDefense || unit.TryGetComponent(out Squadron _)) continue;
            bool sweeper = unit.sourceShip != null && unit.sourceShip.fleetRole == FleetRole.Screen;
            Vector3 at = unit.transform.position;
            float reach = sweeper ? SweepRadius : TriggerRadius;
            for (int i = mines.Count - 1; i >= 0; i--)
            {
                Vector3 offset = mines[i].position - at;
                offset.y = 0f;
                if (offset.sqrMagnitude > reach * reach) continue;
                if (!sweeper) Detonate(unit);
                if (mines[i].marker != null) Destroy(mines[i].marker);
                mines.RemoveAt(i);
                if (!sweeper) break;
            }
        }
    }

    private static void Detonate(UnitHealthManager unit)
    {
        HardpointHealth[] parts = unit.GetComponentsInChildren<HardpointHealth>();
        HardpointHealth target = null;
        foreach (HardpointHealth part in parts)
        {
            if (part != null && part.currentHealth > 0f && (target == null || Random.value < 0.35f)) target = part;
        }
        if (target == null) return;
        DamageLedger.Begin(null, DamageLedger.Weapon.Mine);
        target.DealDamage(MineDamage);
        DamageLedger.End();
    }
}
