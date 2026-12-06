using System.Collections.Generic;
using UnityEngine;

public class CoverProp : MonoBehaviour
{
    public static readonly List<CoverProp> All = new List<CoverProp>();

    public bool heavy;
    public float radius = 2f;
    public bool destructible = true;
    public float health;
    public bool wreck;

    private bool damaged;

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public void Prime()
    {
        health = heavy ? GroundBattleRules.HeavyCoverHealth : GroundBattleRules.CoverHealth;
        health *= Mathf.Clamp(radius / 2f, 0.6f, 2.5f);
    }

    public void Damage(float amount)
    {
        if (!destructible || amount <= 0f) return;
        if (health <= 0f) Prime();
        health -= amount;
        if (health > 0f) return;

        GroundGarrison garrison = GetComponent<GroundGarrison>();
        if (garrison != null)
        {
            garrison.EjectAll(GroundBattleRules.EjectDamage);
            garrison.enabled = false;
        }

        if (heavy && !damaged)
        {
            damaged = true;
            heavy = false;
            transform.localScale = new Vector3(transform.localScale.x * 1.1f, transform.localScale.y * 0.4f, transform.localScale.z * 1.1f);
            Prime();
            GroundFx.Instance?.Blast(transform.position + Vector3.up, radius);
            return;
        }

        GroundFx.Instance?.Blast(transform.position + Vector3.up * 0.5f, radius);
        enabled = false;
        All.Remove(this);
        transform.localScale = new Vector3(transform.localScale.x * 1.2f, transform.localScale.y * 0.12f, transform.localScale.z * 1.2f);
    }

    public static void DamageArea(Vector3 at, float radius, float amount)
    {
        foreach (CoverProp cover in All.ToArray())
        {
            if (cover == null) continue;
            float distance = GroundBattleRules.FlatDistance(at, cover.transform.position);
            if (distance > radius + cover.radius) continue;
            cover.Damage(amount * (1f - Mathf.Clamp01(distance / (radius + cover.radius)) * 0.5f));
        }
    }

    public static void Crush(Vector3 at, float radius)
    {
        foreach (CoverProp cover in All.ToArray())
        {
            if (cover == null || cover.heavy || cover.wreck) continue;
            if (GroundBattleRules.FlatDistance(at, cover.transform.position) > radius + cover.radius * 0.5f) continue;
            cover.Damage(float.MaxValue);
        }
    }

    public static float ReductionAt(Vector3 position)
    {
        float best = 0f;
        foreach (CoverProp cover in All)
        {
            if (GroundBattleRules.FlatDistance(position, cover.transform.position) > cover.radius + GroundBattleRules.CoverReach) continue;
            best = Mathf.Max(best, cover.heavy ? GroundBattleRules.HeavyCover : GroundBattleRules.LightCover);
        }
        return best;
    }
}
