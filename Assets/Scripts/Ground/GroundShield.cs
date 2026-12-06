using System.Collections.Generic;
using UnityEngine;

public class GroundShield : MonoBehaviour
{
    private const int MaxHits = 8;
    private const float RippleLife = 1.1f;
    private const float RechargeDelay = 5f;
    private const float RechargeRate = 0.08f;
    private const float CollapseTime = 12f;
    private const float RestoreFraction = 0.35f;

    private static Mesh sphere;

    private class Bubble
    {
        public Transform model;
        public Transform shell;
        public MeshRenderer renderer;
        public readonly Vector4[] hits = new Vector4[MaxHits];
        public readonly Vector4[] data = new Vector4[MaxHits];
        public int next;
        public float lastRipple = -99f;
    }

    private readonly List<Bubble> bubbles = new List<Bubble>();
    private MaterialPropertyBlock block;
    private float lastHit = -99f;
    private float collapsedUntil;

    public float Capacity { get; private set; }
    public float Current { get; private set; }
    public bool Up => Current > 0f && Time.time >= collapsedUntil;

    public void Setup(IEnumerable<Transform> models, float capacity, Material material)
    {
        Capacity = capacity;
        Current = capacity;
        block = new MaterialPropertyBlock();
        if (sphere == null)
        {
            GameObject temporary = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere = temporary.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temporary);
        }
        if (material == null) return;
        foreach (Transform model in models)
        {
            if (model == null) continue;
            Bounds bounds = LocalBounds(model);
            GameObject shell = new GameObject("Shield");
            shell.layer = model.gameObject.layer;
            shell.transform.SetParent(model, false);
            shell.transform.localPosition = bounds.center;
            shell.transform.localRotation = Quaternion.identity;
            Vector3 size = bounds.size * 1.3f;
            shell.transform.localScale = new Vector3(Mathf.Max(size.x, 2f), Mathf.Max(size.y, 1.6f), Mathf.Max(size.z, 2f));
            shell.AddComponent<MeshFilter>().sharedMesh = sphere;
            MeshRenderer renderer = shell.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            bubbles.Add(new Bubble { model = model, shell = shell.transform, renderer = renderer });
        }
    }

    public float Absorb(float amount, Vector3 from)
    {
        if (!Up || amount <= 0f) return amount;
        lastHit = Time.time;
        float absorbed = Mathf.Min(Current, amount);
        Current -= absorbed;
        Ripple(from, absorbed);
        if (Current <= 0f)
        {
            Current = 0f;
            collapsedUntil = Time.time + CollapseTime;
        }
        return amount - absorbed;
    }

    public void Collapse()
    {
        Current = 0f;
        collapsedUntil = Time.time + CollapseTime;
    }

    private void Ripple(Vector3 from, float absorbed)
    {
        Bubble best = null;
        float bestDistance = float.MaxValue;
        foreach (Bubble bubble in bubbles)
        {
            if (bubble.model == null || !bubble.model.gameObject.activeInHierarchy) continue;
            float distance = (bubble.shell.position - from).sqrMagnitude;
            if (distance < bestDistance) { bestDistance = distance; best = bubble; }
        }
        if (best == null) return;
        Vector3 toward = from - best.shell.position;
        toward.y *= 0.5f;
        if (toward.sqrMagnitude < 0.01f) toward = best.shell.forward;
        Vector3 local = best.shell.InverseTransformDirection(toward.normalized);
        Vector3 scale = best.shell.lossyScale;
        local = new Vector3(local.x / Mathf.Max(0.01f, scale.x), local.y / Mathf.Max(0.01f, scale.y), local.z / Mathf.Max(0.01f, scale.z)).normalized * 0.5f;
        float strength = Mathf.Clamp(absorbed / Mathf.Max(1f, Capacity) * 12f, 0.85f, 2.2f);
        float reach = Mathf.Max(2f, Mathf.Max(scale.x, scale.z) * 0.32f);
        best.hits[best.next] = new Vector4(local.x, local.y, local.z, 0f);
        best.data[best.next] = new Vector4(Time.time, strength, reach, 0f);
        best.next = (best.next + 1) % MaxHits;
        best.lastRipple = Time.time;
    }

    private void Update()
    {
        if (Time.time >= collapsedUntil && Current <= 0f && collapsedUntil > 0f)
        {
            Current = Capacity * RestoreFraction;
            collapsedUntil = 0f;
        }
        else if (Up && Current < Capacity && Time.time - lastHit >= RechargeDelay)
            Current = Mathf.Min(Capacity, Current + Capacity * RechargeRate * Time.deltaTime);

        float fraction = Capacity > 0f ? Current / Capacity : 0f;
        foreach (Bubble bubble in bubbles)
        {
            bool visible = bubble.model != null && bubble.model.gameObject.activeInHierarchy && Time.time - bubble.lastRipple <= RippleLife;
            if (bubble.renderer.enabled != visible) bubble.renderer.enabled = visible;
            if (!visible) continue;
            block.SetVectorArray(ShieldGenerator.HitsId, bubble.hits);
            block.SetVectorArray(ShieldGenerator.HitDataId, bubble.data);
            block.SetVector(ShieldGenerator.BubbleScaleId, bubble.shell.lossyScale);
            block.SetFloat(ShieldGenerator.ShieldTimeId, Time.time);
            block.SetFloat(ShieldGenerator.FractionId, fraction);
            bubble.renderer.SetPropertyBlock(block);
        }
    }

    private static Bounds LocalBounds(Transform model)
    {
        Bounds local = new Bounds(Vector3.zero, Vector3.zero);
        bool any = false;
        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            Bounds mesh = filter.sharedMesh.bounds;
            Matrix4x4 toModel = model.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = mesh.center + Vector3.Scale(mesh.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                Vector3 point = toModel.MultiplyPoint3x4(corner);
                if (!any) { local = new Bounds(point, Vector3.zero); any = true; }
                else local.Encapsulate(point);
            }
        }
        return any ? local : new Bounds(Vector3.up, Vector3.one * 3f);
    }
}
