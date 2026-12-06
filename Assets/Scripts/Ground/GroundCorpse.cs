using System.Collections.Generic;
using UnityEngine;

public class GroundCorpse : MonoBehaviour
{
    private const int MaxBodies = 320;
    private static readonly Queue<GroundCorpse> bodies = new Queue<GroundCorpse>();
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private Quaternion fromRotation;
    private Quaternion toRotation;
    private Vector3 fromPosition;
    private Vector3 toPosition;
    private float fallTime;
    private float started;
    private float sinkAt;
    private bool permanent;

    public static void Body(Transform model, Transform parent)
    {
        GroundCorpse corpse = Clone(model, parent, 0.42f);
        if (corpse == null) return;
        Vector3 axis = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.right;
        corpse.Fall(Quaternion.AngleAxis(Random.Range(80f, 95f), axis) * model.rotation, model.position + Vector3.up * 0.15f, Random.Range(0.35f, 0.6f));
        corpse.sinkAt = Time.time + Random.Range(45f, 70f);
        bodies.Enqueue(corpse);
        while (bodies.Count > MaxBodies)
        {
            GroundCorpse oldest = bodies.Dequeue();
            if (oldest != null) Destroy(oldest.gameObject);
        }
    }

    public static void Hulk(Transform model, Transform parent, bool topple)
    {
        GroundCorpse corpse = Clone(model, parent, 0.16f);
        if (corpse == null) return;
        corpse.permanent = true;
        Vector3 axis = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.right;
        if (topple)
            corpse.Fall(Quaternion.AngleAxis(Random.Range(75f, 88f), axis) * model.rotation, model.position + Vector3.up * 1.2f, Random.Range(1.6f, 2.2f));
        else
            corpse.Fall(Quaternion.AngleAxis(Random.Range(5f, 13f), axis) * Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f) * model.rotation, model.position - Vector3.up * 0.25f, 0.25f);
    }

    private static GroundCorpse Clone(Transform model, Transform parent, float shade)
    {
        if (model == null) return null;
        GameObject copy = Instantiate(model.gameObject, model.position, model.rotation, parent);
        copy.name = model.name + " (Dead)";
        copy.SetActive(true);
        foreach (Transform child in copy.GetComponentsInChildren<Transform>(true))
        {
            if (child == copy.transform) continue;
            if (child.name == "Shield" || child.name == "Glow") Destroy(child.gameObject);
        }
        foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true)) Destroy(collider);
        foreach (MonoBehaviour behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(behaviour);
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(true))
        {
            Material material = renderer.sharedMaterial;
            Color tint = material != null && material.HasProperty(BaseColorId) ? material.GetColor(BaseColorId) : material != null && material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.gray;
            Color dark = Color.Lerp(new Color(0.09f, 0.075f, 0.065f), tint, shade) * Mathf.Lerp(0.5f, 1f, shade);
            dark.a = 1f;
            renderer.GetPropertyBlock(block);
            block.SetColor(BaseColorId, dark);
            block.SetColor(ColorId, dark);
            renderer.SetPropertyBlock(block);
        }
        return copy.AddComponent<GroundCorpse>();
    }

    private void Fall(Quaternion rotation, Vector3 position, float duration)
    {
        fromRotation = transform.rotation;
        toRotation = rotation;
        fromPosition = transform.position;
        toPosition = position;
        toPosition.y = Mathf.Max(GroundBattleManager.GroundHeight(position), position.y - 0.5f);
        fallTime = Mathf.Max(0.05f, duration);
        started = Time.time;
    }

    private void Update()
    {
        float t = (Time.time - started) / fallTime;
        if (t <= 1f)
        {
            float eased = t * t;
            transform.SetPositionAndRotation(Vector3.Lerp(fromPosition, toPosition, eased), Quaternion.Slerp(fromRotation, toRotation, eased));
            return;
        }
        if (permanent)
        {
            enabled = false;
            return;
        }
        if (Time.time < sinkAt) return;
        transform.position -= Vector3.up * 0.35f * Time.deltaTime;
        if (Time.time > sinkAt + 5f) Destroy(gameObject);
    }
}
