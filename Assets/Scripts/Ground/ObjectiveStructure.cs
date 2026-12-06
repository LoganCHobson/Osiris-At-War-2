using System.Collections.Generic;
using UnityEngine;

public class ObjectiveStructure : MonoBehaviour, IGroundTarget
{
    public static readonly List<ObjectiveStructure> All = new List<ObjectiveStructure>();

    public ObjectiveKind kind;
    public GameObject intact;
    public GameObject rubble;
    public float radius = 5f;
    public Renderer[] paint;

    public float maxHealth = GroundBattleRules.StructureHealth;
    public float health;
    public int side = GroundBattleRules.Defender;
    public float holdProgress;
    public int index = -1;
    public bool marked;
    public GameObject marker;

    public bool Destructible => kind != ObjectiveKind.LandingPad && kind != ObjectiveKind.Camp;
    public bool Ruined => Destructible && health <= 0f;
    public int Side => side;
    public bool Alive => Destructible && health > 0f;
    public Vector3 Position => transform.position;
    public float Radius => radius;
    public float Fraction => maxHealth > 0f ? health / maxHealth : 0f;

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public void Setup(Color color)
    {
        maxHealth = kind == ObjectiveKind.Headquarters ? GroundBattleRules.HeadquartersHealth : GroundBattleRules.StructureHealth;
        health = maxHealth;
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        if (paint != null) foreach (Renderer renderer in paint) if (renderer != null) renderer.SetPropertyBlock(block);
        if (rubble != null) rubble.SetActive(false);
        if (marker != null) marker.SetActive(false);
    }

    public void SetRuined()
    {
        health = 0f;
        if (intact != null) intact.SetActive(false);
        if (rubble != null) rubble.SetActive(true);
    }

    public void Mark(bool on)
    {
        marked = on;
        if (marker != null) marker.SetActive(on);
    }

    public void TakeDamage(float amount, GroundRole source)
    {
        if (!Alive) return;
        health -= amount;
        if (health > 0f) return;
        health = 0f;
        if (intact != null) intact.SetActive(false);
        if (rubble != null) rubble.SetActive(true);
        if (marker != null) marker.SetActive(false);
        GroundFx.Instance?.Blast(transform.position + Vector3.up * 2f, radius * 1.4f);
        GroundBattleManager.Instance?.StructureDestroyed(this);
    }
}
