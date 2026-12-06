using System.Collections.Generic;
using UnityEngine;

public class GroundGarrison : MonoBehaviour
{
    public static readonly List<GroundGarrison> All = new List<GroundGarrison>();

    public int capacity = 1;
    public float protection = GroundBattleRules.GarrisonProtection;
    public bool firePorts = true;
    public float enterRadius = 4f;
    public Squad carrier;

    public readonly List<Squad> occupants = new List<Squad>();

    public bool Full => occupants.Count >= capacity;
    public bool IsVehicle => carrier != null;
    public Vector3 Position => transform.position;

    public int Side
    {
        get
        {
            if (carrier != null) return carrier.Side;
            return occupants.Count > 0 ? occupants[0].Side : -1;
        }
    }

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public bool Accepts(Squad squad)
    {
        if (squad == null || !squad.Alive || squad.type == null || !squad.type.CanGarrison || Full) return false;
        if (carrier != null) return carrier.Alive && carrier.Side == squad.Side && carrier != squad;
        return occupants.Count == 0 || occupants[0].Side == squad.Side;
    }

    public void Admit(Squad squad)
    {
        if (!occupants.Contains(squad)) occupants.Add(squad);
    }

    public void Release(Squad squad) => occupants.Remove(squad);

    public void EjectAll(float damage)
    {
        foreach (Squad squad in occupants.ToArray())
        {
            if (squad == null) continue;
            squad.LeaveGarrison();
            if (damage > 0f) squad.TakeFraction(damage);
        }
        occupants.Clear();
    }

    public static void Flush(int side, Vector3 at, float radius, float chance)
    {
        foreach (GroundGarrison garrison in All.ToArray())
        {
            if (garrison == null || garrison.IsVehicle || garrison.occupants.Count == 0 || garrison.Side == side) continue;
            if (GroundBattleRules.FlatDistance(garrison.Position, at) > radius + garrison.enterRadius) continue;
            if (Random.value < chance) garrison.EjectAll(GroundBattleRules.FlushDamage);
        }
    }

    public static GroundGarrison Nearest(Vector3 point, float within)
    {
        GroundGarrison best = null;
        float bestDistance = within;
        foreach (GroundGarrison garrison in All)
        {
            if (garrison == null || !garrison.isActiveAndEnabled) continue;
            float distance = GroundBattleRules.FlatDistance(garrison.Position, point);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = garrison;
            }
        }
        return best;
    }

    private void OnDestroy()
    {
        EjectAll(GroundBattleRules.EjectDamage);
    }
}
