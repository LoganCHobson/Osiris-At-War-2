using UnityEngine;

// Where a hit lands on a warship matters. Each hull has six faces with their own armour, read off the models:
//   Human ships are broadside fighters - long box hulls belted with thick armour bands down both flanks, a
//   pointed prow, turret decks and a bridge tower on top and bottom, and a bare engine block at the stern
//   (four open nozzles). Flanks heavy, prow solid, decks lighter, stern weak.
//   Avanti ships fight bow-on - an arrowhead of crystalline plate tapering to a hard prow, a glassy blue canopy
//   bulging out of the top and bottom of the hull, and a thin tail spike behind. Prow heaviest, flanks fair,
//   canopies (top and bottom) light, tail weak.
// Small hulls carry less armour, so their faces differ less. Stations, shipyards and strike craft have none.
//
// Armour wears: hits on an armoured face strip it, and once a face has soaked a share of the ship's hull in
// hits it's down to bare plating. Spread the fire and every face holds; saturate one and it gives way.
//
// Which face a shot hits: the faces turned toward it, in proportion to how much of each it sees (so a long
// ship shot from a little off the bow still mostly takes it on the flank, and a shot from above lands on the
// deck as soon as there's any real angle). Pitch and roll (ShipAltitude) tilt the faces with the model.
public class HullArmor : MonoBehaviour
{
    public enum Face { Bow, Stern, Port, Starboard, Dorsal, Ventral }

    // Damage taken on each face (1 = unarmoured), heaviest hulls. Order as Face.
    private static readonly float[] HumanFaces = { 0.75f, 1.5f, 0.55f, 0.55f, 0.9f, 0.85f };
    private static readonly float[] AvantiFaces = { 0.5f, 1.4f, 0.8f, 0.8f, 1.15f, 1.15f };

    // A face is stripped bare after soaking this share of the ship's (doctrine-scaled) hull in hits.
    public const float WearShare = 0.3f;

    // Dev balance sweeps: 0 turns armour off (every face takes full damage), 1 is as designed.
    public static float Strength = 1f;

    private readonly float[] faces = new float[6];
    private readonly float[] integrity = { 1f, 1f, 1f, 1f, 1f, 1f };
    private Vector3 extents = Vector3.one;
    private Transform frame;
    private UnitHealthManager health;
    private float capacity;

    public bool Avanti { get; private set; }

    public static void Fit(GameObject ship, bool avanti)
    {
        if (!ship.TryGetComponent(out SpaceUnit unit) || unit.shipType == ShipType.Station || unit.shipType == ShipType.Fighter) return;
        if (ship.GetComponent<Squadron>() != null || ship.GetComponent<HullArmor>() != null) return;
        if (ship.TryGetComponent(out UnitHealthManager h) && (h.IsDefense || h.isShipyardBonus)) return;

        HullArmor armor = ship.AddComponent<HullArmor>();
        armor.Avanti = avanti;
        float weight = Weight(unit.shipType);
        float[] profile = avanti ? AvantiFaces : HumanFaces;
        for (int i = 0; i < 6; i++) armor.faces[i] = 1f + (profile[i] - 1f) * weight;
        armor.health = h;
        armor.frame = ship.transform.Find("GFX");
        if (armor.frame == null) armor.frame = ship.transform;
        armor.extents = LocalExtents(ship.transform);
    }

    private static float Weight(ShipType type) => type switch
    {
        ShipType.Battleship => 1f,
        ShipType.Carrier => 0.85f,
        ShipType.Cruiser => 0.9f,
        ShipType.Destroyer => 0.75f,
        ShipType.Corvette => 0.5f,
        _ => 0.6f
    };

    // Half-size of the hull along its own axes, from the model (before any tilt).
    private static Vector3 LocalExtents(Transform root)
    {
        Bounds local = new Bounds(Vector3.zero, Vector3.zero);
        bool any = false;
        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || filter.GetComponentInParent<TurretController>() != null) continue;
            Bounds b = filter.sharedMesh.bounds;
            Matrix4x4 toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = toRoot.MultiplyPoint3x4(corner);
                if (!any) { local = new Bounds(p, Vector3.zero); any = true; }
                else local.Encapsulate(p);
            }
        }
        Vector3 e = any ? local.extents : Vector3.one;
        return new Vector3(Mathf.Max(0.5f, e.x), Mathf.Max(0.5f, e.y), Mathf.Max(0.5f, e.z));
    }

    // Damage multiplier on this face right now (worn armour counts for less).
    public float Multiplier(Face face)
    {
        float full = faces[(int)face];
        float m = full < 1f ? 1f - (1f - full) * integrity[(int)face] : full;
        return 1f + (m - 1f) * Strength;
    }

    public float Integrity(Face face) => integrity[(int)face];

    // The face most squarely turned toward a world direction (from the ship toward a shooter).
    public Face FaceToward(Vector3 worldDirection)
    {
        Vector3 l = frame.InverseTransformDirection(worldDirection);
        Vector3 w = Weights(l);
        if (w.x >= w.y && w.x >= w.z) return l.x >= 0f ? Face.Starboard : Face.Port;
        if (w.y >= w.z) return l.y >= 0f ? Face.Dorsal : Face.Ventral;
        return l.z >= 0f ? Face.Bow : Face.Stern;
    }

    // Expected multiplier for fire coming from a world direction (ship toward shooter), faces mixed as they'd be hit.
    public float ExpectedMultiplier(Vector3 worldDirection)
    {
        Vector3 l = frame.InverseTransformDirection(worldDirection.normalized);
        Vector3 w = Weights(l);
        float total = w.x + w.y + w.z;
        if (total <= 0f) return 1f;
        return (w.x * Multiplier(l.x >= 0f ? Face.Starboard : Face.Port)
              + w.y * Multiplier(l.y >= 0f ? Face.Dorsal : Face.Ventral)
              + w.z * Multiplier(l.z >= 0f ? Face.Bow : Face.Stern)) / total;
    }

    // How much of each pair of faces a viewer along l sees: direction cosine times that face's area.
    private Vector3 Weights(Vector3 l) => new Vector3(
        Mathf.Abs(l.x) * extents.y * extents.z,
        Mathf.Abs(l.y) * extents.x * extents.z,
        Mathf.Abs(l.z) * extents.x * extents.y);

    private float Take(Vector3 travel, float damage)
    {
        if (travel.sqrMagnitude < 1e-6f) return damage;
        Vector3 l = frame.InverseTransformDirection(-travel.normalized); // toward the shooter
        Vector3 w = Weights(l);
        float roll = Random.value * (w.x + w.y + w.z);
        Face face = roll < w.x ? (l.x >= 0f ? Face.Starboard : Face.Port)
                  : roll < w.x + w.y ? (l.y >= 0f ? Face.Dorsal : Face.Ventral)
                  : (l.z >= 0f ? Face.Bow : Face.Stern);

        float multiplier = Multiplier(face);
        int i = (int)face;
        if (faces[i] < 1f && integrity[i] > 0f)
        {
            if (capacity <= 0f) capacity = Mathf.Max(1f, (health != null ? health.maxHealth : 1000f) * WearShare);
            integrity[i] = Mathf.Max(0f, integrity[i] - damage / capacity);
        }
        return damage * multiplier;
    }

    // ---- the shot in flight ----
    // Weapons say which way the shot is travelling just before they apply its damage (as DamageLedger.Begin);
    // the hardpoint it lands on (HardpointHealth.DealDamage) runs it through the target's armour once.
    private static bool pending;
    private static Vector3 pendingTravel;

    public static void Incoming(Vector3 travel) { pending = travel.sqrMagnitude > 1e-6f; pendingTravel = travel; }
    public static void Clear() => pending = false;

    public static float Resolve(UnitHealthManager ship, float damage)
    {
        if (!pending) return damage;
        pending = false;
        if (ship == null || !ship.TryGetComponent(out HullArmor armor)) return damage;
        return armor.Take(pendingTravel, damage);
    }
}
