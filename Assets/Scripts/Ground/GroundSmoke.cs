using System.Collections.Generic;
using UnityEngine;

public class GroundSmoke : MonoBehaviour
{
    public static readonly List<GroundSmoke> All = new List<GroundSmoke>();

    public float radius = 8f;
    public float lifetime = 15f;
    public ParticleSystem particles;

    private float age;

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public void Begin(float cloudRadius, float seconds)
    {
        radius = cloudRadius;
        lifetime = seconds;
        age = 0f;
        transform.localScale = Vector3.one * (cloudRadius / 8f);
        if (particles != null) particles.Play(true);
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= lifetime) Destroy(gameObject);
    }

    public static bool Inside(Vector3 position)
    {
        foreach (GroundSmoke smoke in All)
            if (GroundBattleRules.FlatDistance(position, smoke.transform.position) <= smoke.radius) return true;
        return false;
    }

    public static bool Blocks(Vector3 from, Vector3 to)
    {
        foreach (GroundSmoke smoke in All)
        {
            Vector2 a = new Vector2(from.x, from.z), b = new Vector2(to.x, to.z), c = new Vector2(smoke.transform.position.x, smoke.transform.position.z);
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 0.001f ? Mathf.Clamp01(Vector2.Dot(c - a, ab) / ab.sqrMagnitude) : 0f;
            if (Vector2.Distance(a + ab * t, c) <= smoke.radius * 0.8f) return true;
        }
        return false;
    }
}
