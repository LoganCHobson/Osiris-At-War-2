using System.Collections.Generic;
using UnityEngine;

// Fighting with the ground: asteroid fields and nebulae as cover.
//
// Rocks stop shots both ways, so cover is worth what it does to the trade: it pays to stand where the rocks
// screen enemies who could hit us but we can't hit back (longer guns, or too many of them), while a clear lane
// stays open to the ones we can. Nebulae hide any ship from enemies beyond BattleSensors.NebulaRevealDistance
// until it fires - and drain shields, so a shielded fleet pays to stand in one.
//
// The line's position is chosen by scoring a handful of spots around the planned one - shifted along the
// line, tucked behind nearby asteroid fields, inside nearby nebulae - on the fire we'd give minus the fire we'd
// take there (actual line-of-sight rays through the rocks), less a little for the distance to get there.
// Badly damaged ships look for the same cover on their own.
public partial class AIBattleCommander
{
    private const float CoverInterval = 2.5f;     // How often the line rethinks its spot.
    private const float CoverStickiness = 0.12f;  // A new spot must beat the current one by this share to move the line.
    private const float CoverTravelCost = 0.25f;  // Score lost per range-length of travel, as a share of the baseline trade.
    private const int CoverRays = 3;

    private float nextCoverAt;
    private bool coverHeld;
    private Vector3 coverOffset;                  // Held spot, relative to the planned front.

    public static int CoverStats; // Dev: times the line took cover this battle (sim reports).

    private bool HasTerrain => BattleTerrain.Instance != null && BattleTerrain.Instance.Fields.Count > 0
        || BattleHazards.Instance != null && BattleHazards.Instance.zones.Exists(z => z.kind == BattleHazards.Kind.Nebula);

    private Vector3 TerrainFront(Vector3 front, List<Unit> line, float spacing)
    {
        if (!Difficulty.terrainTactics || !HasTerrain || line.Count == 0 || Retreating) { coverHeld = false; return front; }
        if (Time.time < nextCoverAt) return coverHeld ? front + coverOffset : front;
        nextCoverAt = Time.time + CoverInterval;

        float ourDps = 0f, shielded = 0f, total = 0f;
        foreach (Unit unit in line)
        {
            ourDps += unit.dps;
            float weight = Mathf.Max(1f, unit.dps);
            total += weight;
            if (unit.health != null && unit.health.TryGetComponent(out ShieldGenerator shield) && !shield.GeneratorDestroyed) shielded += weight;
        }
        float shieldShare = total > 0f ? shielded / total : 0f;
        float width = spacing * Mathf.Max(1, line.Count - 1) * 0.5f;

        float baseline = Trade(front, ourDps, shieldShare, width, out float scale);
        float travelCost = CoverTravelCost * Mathf.Max(scale, 1f);

        Vector3 best = front;
        float bestScore = baseline;
        float heldScore = float.NegativeInfinity;
        Vector3 held = front + coverOffset;
        if (coverHeld) heldScore = Trade(held, ourDps, shieldShare, width, out _) - travelCost * Vector3.Distance(held, front) / Mathf.Max(1f, ourRange);

        foreach (Vector3 candidate in CoverCandidates(front, spacing))
        {
            float score = Trade(candidate, ourDps, shieldShare, width, out _) - travelCost * Vector3.Distance(candidate, front) / Mathf.Max(1f, ourRange);
            if (score > bestScore) { bestScore = score; best = candidate; }
        }

        // Stay put unless the new spot is clearly better: a line shuffling about isn't shooting.
        if (coverHeld && heldScore + Mathf.Abs(heldScore) * CoverStickiness >= bestScore && heldScore >= baseline) return held;

        bool moved = (best - front).sqrMagnitude > 1f;
        if (moved && !coverHeld) CoverStats++;
        coverHeld = moved;
        coverOffset = best - front;
        return best;
    }

    // Spots worth comparing with the planned front.
    private IEnumerable<Vector3> CoverCandidates(Vector3 front, float spacing)
    {
        for (int k = -2; k <= 2; k++)
        {
            if (k != 0) yield return front + lateral * k * spacing * 2f;
        }

        float reach = Mathf.Max(ourRange * 1.5f, 200f);
        BattleTerrain terrain = BattleTerrain.Instance;
        if (terrain != null)
        {
            foreach (AsteroidField field in terrain.Fields)
            {
                if (field == null) continue;
                foreach (AsteroidField.Blob blob in field.blobs)
                {
                    Vector3 centre = new Vector3(blob.centre.x, front.y, blob.centre.y);
                    if (Vector3.Distance(centre, front) > reach) continue;
                    // Behind it as the enemy sees it, just clear of the rocks, and a little to either side.
                    Vector3 away = centre - enemyCenter;
                    away.y = 0f;
                    if (away.sqrMagnitude < 1f) continue;
                    away.Normalize();
                    Vector3 side = Vector3.Cross(Vector3.up, away);
                    float standOff = blob.radius + spacing;
                    for (int s = -1; s <= 1; s++)
                    {
                        Vector3 spot = centre + away * standOff + side * s * blob.radius * 0.6f;
                        if (!terrain.InAsteroids(spot)) yield return spot;
                    }
                }
            }
        }

        if (BattleHazards.Instance != null)
        {
            foreach (BattleHazards.Zone zone in BattleHazards.Instance.zones)
            {
                if (zone.kind != BattleHazards.Kind.Nebula) continue;
                Vector3 centre = new Vector3(zone.centre.x, front.y, zone.centre.y);
                if (Vector3.Distance(centre, front) > reach) continue;
                yield return centre;
                Vector3 forward = enemyCenter - centre;
                forward.y = 0f;
                if (forward.sqrMagnitude > 1f) yield return centre + forward.normalized * zone.radius * 0.6f;
            }
        }
    }

    // The fire we'd put out minus the fire we'd take with the line at `spot`. `scale` is the biggest of the two,
    // so callers can size other costs to it.
    private float Trade(Vector3 spot, float ourDps, float shieldShare, float width, out float scale)
    {
        BattleTerrain terrain = BattleTerrain.Instance;
        bool inRocks = terrain != null && terrain.InAsteroids(spot);
        bool inNebula = BattleHazards.InNebula(spot);

        float incoming = 0f;
        float bestShot = 0f;
        foreach (Contact contact in enemies)
        {
            if (contact.health == null || contact.health.IsDead || contact.health.IsFreeUnit) continue;
            if (contact.health.GetComponent<Squadron>() != null) continue;
            Vector3 at = contact.health.transform.position;
            float distance = Vector3.Distance(spot, at);
            bool weReach = distance <= ourRange;
            bool theyReach = distance <= contact.range;
            if (!weReach && !theyReach) continue;

            float clear = ClearShare(spot, at, width);
            if (weReach) bestShot = Mathf.Max(bestShot, clear);
            // Hidden in the gas: nobody beyond reveal distance can target us, as long as we aren't firing.
            bool hidden = inNebula && !weReach && distance > BattleSensors.NebulaRevealDistance;
            if (theyReach && !hidden) incoming += contact.dps * clear;
        }

        float outgoing = ourDps * bestShot;
        if (inRocks) outgoing /= Mathf.Max(1f, terrain.accuracyPenalty); // Shooting from inside the rocks.
        if (inNebula) incoming *= 1f + shieldShare;                       // Shields bleed away in the gas.

        scale = Mathf.Max(outgoing, incoming);
        return outgoing - incoming * CoverIncomingWeight();
    }

    private float CoverIncomingWeight() => CurrentStance switch
    {
        Stance.Press => 0.7f,
        Stance.FallBack => 1.5f,
        _ => 1f
    };

    // Share of rays between the line and a contact that get through the rocks (spread along the line's width).
    private static float ClearShare(Vector3 from, Vector3 to, float width)
    {
        if (BattleTerrain.Instance == null || BattleTerrain.Instance.Fields.Count == 0) return 1f;
        Vector3 across = Vector3.Cross(Vector3.up, to - from);
        across.y = 0f;
        across = across.sqrMagnitude > 0.01f ? across.normalized : Vector3.right;
        int clear = 0;
        for (int i = 0; i < CoverRays; i++)
        {
            float t = CoverRays == 1 ? 0f : i / (float)(CoverRays - 1) * 2f - 1f;
            Vector3 start = from + across * t * width;
            start.y = to.y;
            if (!Physics.Linecast(start, to, BattleTerrain.BlockingMask, QueryTriggerInteraction.Ignore)) clear++;
        }
        return clear / (float)CoverRays;
    }

    private readonly Dictionary<Unit, (float until, bool found, Vector3 spot)> shelterCache = new Dictionary<Unit, (float, bool, Vector3)>();

    private bool CachedShelter(Unit unit, Vector3 rowSpot, float spacing, out Vector3 spot)
    {
        if (shelterCache.TryGetValue(unit, out var cached) && Time.time < cached.until) { spot = cached.spot; return cached.found; }
        bool found = ShelterSpot(unit, rowSpot, spacing, out spot);
        shelterCache[unit] = (Time.time + CoverInterval, found, spot);
        return found;
    }

    // A badly damaged ship's own hiding place: the best covered spot nearby (behind rocks, or in a nebula if it
    // has no shield to lose), if it's much safer than the second row. Returns false if there's none.
    private bool ShelterSpot(Unit unit, Vector3 rowSpot, float spacing, out Vector3 spot)
    {
        spot = rowSpot;
        if (!Difficulty.terrainTactics || !HasTerrain || unit.health == null) return false;
        bool shielded = unit.health.TryGetComponent(out ShieldGenerator shield) && !shield.GeneratorDestroyed;
        float rowExposure = -Trade(rowSpot, 0f, shielded ? 1f : 0f, 0f, out _);
        if (rowExposure <= 0f) return false;

        Vector3 from = unit.health.transform.position;
        float best = rowExposure * 0.6f;
        bool found = false;
        foreach (Vector3 candidate in CoverCandidates(from, spacing))
        {
            if (Vector3.Distance(candidate, from) > ourRange) continue;
            if (BattleHazards.InNebula(candidate) && shielded) continue;
            float exposure = -Trade(candidate, 0f, shielded ? 1f : 0f, 0f, out _);
            if (exposure < best) { best = exposure; spot = candidate; found = true; }
        }
        return found;
    }
}
