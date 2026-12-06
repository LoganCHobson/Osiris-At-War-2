using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GroundFx : MonoBehaviour
{
    public static GroundFx Instance { get; private set; }

    public Material tracerMaterial;
    public GameObject blastPrefab;
    public GameObject beamPrefab;
    public GameObject dropPodPrefab;
    public GroundSmoke smokePrefab;
    public GameObject warningPrefab;
    public GameObject bomberPrefab;
    public GameObject lightningPrefab;
    public float tracerLife = 0.09f;

    public enum Impact { Ground, Armour, Flesh }
    public enum Look { None, Blast, Shell }

    private GroundFxLibrary library;
    private Mesh boltMesh;
    private readonly Dictionary<Faction, Material> boltMaterials = new Dictionary<Faction, Material>();
    private readonly Dictionary<Color, Material> colorMaterials = new Dictionary<Color, Material>();
    private readonly List<Bolt> bolts = new List<Bolt>();
    private readonly Stack<Bolt> spareBolts = new Stack<Bolt>();
    private ParticleSystem groundImpact;
    private readonly List<SkyBolt> skyBolts = new List<SkyBolt>();
    private readonly Stack<SkyBolt> spareSkyBolts = new Stack<SkyBolt>();
    private readonly Dictionary<Color, Material> laserMaterials = new Dictionary<Color, Material>();
    private Vector3 skyDirection = new Vector3(0.3f, 1f, 0.2f).normalized;
    private ParticleSystem dust;
    private int flashesThisSecond;
    private float flashWindow;

    private class Bolt
    {
        public Transform transform;
        public MeshRenderer renderer;
        public Vector3 from, to;
        public float travelled, length, speed;
        public Impact impact;
        public bool heavy;
    }

    private class SkyBolt
    {
        public Transform transform;
        public MeshRenderer renderer;
        public Vector3 from, to;
        public float time, flight, length, size;
        public Color color;
        public bool blast;
    }

    private void Awake()
    {
        Instance = this;
        library = GroundFxLibrary.Load();
        GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        boltMesh = capsule.GetComponent<MeshFilter>().sharedMesh;
        Destroy(capsule);
    }

    private void Start()
    {
        if (library == null) return;
        GroundBattleManager battle = GroundBattleManager.Instance;
        PlanetArchetype archetype = battle != null && battle.Context != null && battle.Context.map != null ? battle.Context.map.archetype : PlanetArchetype.Terran;
        groundImpact = archetype == PlanetArchetype.Desert || archetype == PlanetArchetype.Arid ? library.impactSand : library.impactDirt;
        float yaw = Random.Range(0f, Mathf.PI * 2f);
        skyDirection = new Vector3(Mathf.Sin(yaw) * 0.42f, 1f, Mathf.Cos(yaw) * 0.42f).normalized;
    }

    private ParticleSystem Dust => dust != null ? dust : dust = MakeDust();

    private ParticleSystem MakeDust()
    {
        if (library == null) return null;
        GroundBattleManager battle = GroundBattleManager.Instance;
        ParticleSystem made = Stripped(library.dustBurst, "Shockwave", "SmallExplosion");
        if (made != null && battle != null && battle.Palette != null)
        {
            Color soil = Color.Lerp(Color.Lerp(battle.Palette.soilMid, battle.Palette.soilLow, 0.3f), new Color(0.5f, 0.46f, 0.4f), 0.45f);
            foreach (ParticleSystem system in made.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system.name == "Embers") continue;
                ParticleSystem.MainModule main = system.main;
                Color original = main.startColor.color;
                main.startColor = new Color(soil.r, soil.g, soil.b, original.a);
            }
        }
        return made;
    }

    private ParticleSystem Stripped(ParticleSystem template, params string[] remove)
    {
        if (template == null) return null;
        ParticleSystem copy = Instantiate(template, transform);
        copy.gameObject.SetActive(false);
        copy.name = template.name + "Plain";
        copy.transform.localScale = template.transform.localScale;
        foreach (Transform child in copy.GetComponentsInChildren<Transform>(true))
            if (child != copy.transform && System.Array.IndexOf(remove, child.name) >= 0) DestroyImmediate(child.gameObject);
        return copy;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private Material BoltMaterial(Faction faction, Color fallback)
    {
        if (faction != null && boltMaterials.TryGetValue(faction, out Material known)) return known;
        if (faction == null && colorMaterials.TryGetValue(fallback, out Material plain)) return plain;
        Material source = null;
        if (faction != null && faction.projectilePrefab != null)
        {
            Renderer renderer = faction.projectilePrefab.GetComponentInChildren<Renderer>(true);
            if (renderer != null) source = renderer.sharedMaterial;
        }
        if (source == null && library != null) source = library.boltFallback;
        if (source == null) source = tracerMaterial;
        Material material = new Material(source) { name = "GroundBolt" };
        Color color = faction != null ? Color.Lerp(faction.color, Color.white, 0.25f) : fallback;
        color.a = 1f;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 4f);
        }
        material.enableInstancing = true;
        if (faction != null) boltMaterials[faction] = material;
        else colorMaterials[fallback] = material;
        return material;
    }

    public void Fire(Faction faction, Vector3 from, Vector3 to, bool heavy, Impact impact, Color fallback)
    {
        Bolt bolt = spareBolts.Count > 0 ? spareBolts.Pop() : NewBolt();
        bolt.renderer.sharedMaterial = BoltMaterial(faction, fallback);
        bolt.from = from;
        bolt.to = to;
        bolt.travelled = 0f;
        bolt.heavy = heavy;
        bolt.impact = impact;
        bolt.speed = heavy ? 120f : 150f;
        bolt.length = heavy ? 3.2f : 1.7f;
        float width = heavy ? 0.22f : 0.085f;
        bolt.transform.localScale = new Vector3(width, bolt.length * 0.5f, width);
        Vector3 dir = to - from;
        bolt.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward);
        bolt.transform.position = from;
        bolt.transform.gameObject.SetActive(true);
        bolts.Add(bolt);

        if (library != null)
        {
            ParticleSystem muzzle = heavy ? library.muzzleHeavy : library.muzzleSmall;
            if (muzzle != null) EffectPool.Play("Ground/" + muzzle.name, muzzle, from, Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? dir : Vector3.forward), 0.6f, muzzle.transform.localScale * (heavy ? 1.6f : 0.55f));
        }
    }

    private Bolt NewBolt()
    {
        GameObject go = new GameObject("Bolt");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = boltMesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return new Bolt { transform = go.transform, renderer = renderer };
    }

    public void Shot(Vector3 from, Vector3 to, Color color, float width) => Fire(null, from, to, width > 0.15f, Impact.Ground, color);

    private void Update()
    {
        float dt = Time.deltaTime;
        for (int i = bolts.Count - 1; i >= 0; i--)
        {
            Bolt bolt = bolts[i];
            Vector3 path = bolt.to - bolt.from;
            float distance = path.magnitude;
            bolt.travelled += bolt.speed * dt;
            if (bolt.travelled >= distance)
            {
                Land(bolt);
                bolt.transform.gameObject.SetActive(false);
                bolts.RemoveAt(i);
                spareBolts.Push(bolt);
                continue;
            }
            float head = bolt.travelled;
            float tail = Mathf.Max(0f, head - bolt.length);
            bolt.transform.position = bolt.from + path * ((head + tail) * 0.5f / Mathf.Max(0.01f, distance));
        }
        for (int i = skyBolts.Count - 1; i >= 0; i--)
        {
            SkyBolt bolt = skyBolts[i];
            bolt.time += dt;
            if (bolt.time >= bolt.flight)
            {
                LaserImpact(bolt.to, bolt.size, bolt.color, bolt.blast);
                bolt.transform.gameObject.SetActive(false);
                skyBolts.RemoveAt(i);
                spareSkyBolts.Push(bolt);
                continue;
            }
            Vector3 path = bolt.to - bolt.from;
            float distance = path.magnitude;
            float head = distance * bolt.time / bolt.flight;
            float tail = Mathf.Max(0f, head - bolt.length);
            float shown = head - tail;
            bolt.transform.position = bolt.from + path * ((head + tail) * 0.5f / Mathf.Max(0.01f, distance));
            float width = 0.7f * bolt.size;
            bolt.transform.localScale = new Vector3(width, Mathf.Max(width, shown * 0.5f), width);
        }
        if (Time.time > flashWindow)
        {
            flashWindow = Time.time + 1f;
            flashesThisSecond = 0;
        }
    }

    private void Land(Bolt bolt)
    {
        if (library == null) return;
        Vector3 normal = (bolt.from - bolt.to).normalized;
        ParticleSystem effect = bolt.impact == Impact.Armour ? library.impactMetal : bolt.impact == Impact.Flesh && library.impactSoft != null ? library.impactSoft : groundImpact;
        if (effect != null) EffectPool.Play("Ground/" + effect.name, effect, bolt.to, Quaternion.LookRotation(normal), 1.2f, effect.transform.localScale * (bolt.heavy ? 1.6f : 0.9f));
        if (bolt.impact == Impact.Armour && library.sparks != null && Random.value < 0.4f)
            EffectPool.Play("Ground/" + library.sparks.name, library.sparks, bolt.to, Quaternion.LookRotation(normal), 0.8f, library.sparks.transform.localScale * (bolt.heavy ? 0.8f : 0.4f));
        if (bolt.heavy && bolt.impact == Impact.Ground && library.blastSmall != null)
            EffectPool.Play("Ground/" + library.blastSmall.name, library.blastSmall, bolt.to, Quaternion.identity, 2f, library.blastSmall.transform.localScale * 0.6f);
    }

    private Material LaserMaterial(Color color)
    {
        if (laserMaterials.TryGetValue(color, out Material known)) return known;
        Material source = library != null && library.boltFallback != null ? library.boltFallback : tracerMaterial;
        Material material = new Material(source) { name = "GroundSkyLaser" };
        Color hot = Color.Lerp(color, Color.white, 0.35f);
        hot.a = 1f;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", hot);
        if (material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", hot * 14f);
        }
        material.enableInstancing = true;
        laserMaterials[color] = material;
        return material;
    }

    public static Color LaserColor(Faction faction, Color fallback)
    {
        Color color = faction != null ? faction.color : fallback;
        float peak = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        if (peak > 0.01f) color /= peak;
        color.a = 1f;
        return color;
    }

    public void OrbitalLaser(Vector3 at, float flight, float size, Color color, bool blast)
    {
        at.y = GroundBattleManager.GroundHeight(at);
        SkyBolt bolt = spareSkyBolts.Count > 0 ? spareSkyBolts.Pop() : NewSkyBolt();
        Vector3 jitter = new Vector3(Random.Range(-0.06f, 0.06f), 0f, Random.Range(-0.06f, 0.06f));
        bolt.from = at + (skyDirection + jitter).normalized * 300f;
        bolt.to = at;
        bolt.time = 0f;
        bolt.flight = Mathf.Max(0.15f, flight);
        bolt.length = 120f * size;
        bolt.size = size;
        bolt.color = color;
        bolt.blast = blast;
        bolt.renderer.sharedMaterial = LaserMaterial(color);
        bolt.transform.rotation = Quaternion.FromToRotation(Vector3.up, (bolt.to - bolt.from).normalized);
        bolt.transform.position = bolt.from;
        bolt.transform.localScale = Vector3.one * 0.01f;
        bolt.transform.gameObject.SetActive(true);
        skyBolts.Add(bolt);
    }

    private SkyBolt NewSkyBolt()
    {
        GameObject go = new GameObject("SkyLaser");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = boltMesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return new SkyBolt { transform = go.transform, renderer = renderer };
    }

    private void LaserImpact(Vector3 at, float size, Color color, bool blast)
    {
        CameraShake.Shake(at, 0.16f * size);
        Flash(at, color, 9f * size, 16f * size, 0.18f);
        if (library == null) return;
        Play(Dust, at, 0.5f * size, 5f);
        if (groundImpact != null) EffectPool.Play("Ground/" + groundImpact.name, groundImpact, at + Vector3.up * 0.2f, Quaternion.LookRotation(Vector3.up), 1.5f, groundImpact.transform.localScale * 3.2f * size);
        if (library.sparks != null && Random.value < 0.6f) EffectPool.Play("Ground/" + library.sparks.name, library.sparks, at + Vector3.up * 0.3f, Quaternion.LookRotation(Vector3.up), 1f, library.sparks.transform.localScale * size);
        if (blast) Play(library.blastSmall, at + Vector3.up * 0.6f, 0.9f * size, 3f);
        Scorch(at, 1.4f * size);
    }

    public void DustCloud(Vector3 at, float radius)
    {
        if (library == null) return;
        at.y = GroundBattleManager.GroundHeight(at);
        Play(library.groundSmoke, at, Mathf.Clamp(radius * 0.09f, 0.6f, 3f), 14f);
        for (int i = 0; i < 5; i++)
        {
            Vector2 ring = Random.insideUnitCircle.normalized * radius * Random.Range(0.3f, 0.8f);
            Vector3 p = at + new Vector3(ring.x, 0f, ring.y);
            p.y = GroundBattleManager.GroundHeight(p);
            Play(Dust, p, Mathf.Clamp(radius * 0.06f, 0.5f, 1.6f), 6f);
        }
    }

    public void OrbitalBarrage(Vector3 at, float radius, float delay, float duration, int bolts, float size, Color color)
    {
        StartCoroutine(Barrage(at, radius, delay, duration, bolts, size, color));
    }

    private IEnumerator Barrage(Vector3 at, float radius, float delay, float duration, int bolts, float size, Color color)
    {
        const float flight = 0.7f;
        if (delay > flight) yield return new WaitForSeconds(delay - flight);
        for (int i = 0; i < bolts; i++)
        {
            Vector2 offset = Random.insideUnitCircle * radius;
            OrbitalLaser(at + new Vector3(offset.x, 0f, offset.y), flight, size, color, i % 5 == 2);
            yield return new WaitForSeconds(duration / Mathf.Max(1, bolts));
        }
        yield return new WaitForSeconds(flight);
        DustCloud(at, radius);
    }

    public void Blast(Vector3 at, float size)
    {
        if (library == null)
        {
            if (blastPrefab != null) StartCoroutine(Grow(Instantiate(blastPrefab, at, Quaternion.identity, transform), size, 0.55f));
            return;
        }
        Vector3 ground = at;
        ground.y = GroundBattleManager.GroundHeight(at);
        if (size < 2.2f) Play(library.blastSmall, at, size * 0.55f, 3f);
        else if (size < 5.5f)
        {
            Play(library.blastMedium, at, size * 0.3f, 4f);
            Play(Dust, ground, size * 0.25f, 3f);
            Flash(at, new Color(1f, 0.6f, 0.3f), 4f, size * 4f, 0.25f);
        }
        else if (size < 11f)
        {
            Play(library.blastLarge, ground, size * 0.16f, 6f);
            Play(library.blastMedium, at + Vector3.up, size * 0.25f, 4f);
            Flash(at, new Color(1f, 0.55f, 0.25f), 6f, size * 4f, 0.35f);
            Scorch(ground, size * 0.9f);
        }
        else
        {
            Play(library.blastHuge, ground, size * 0.09f, 8f);
            Play(library.blastLarge, ground, size * 0.14f, 8f);
            Flash(at, new Color(1f, 0.55f, 0.25f), 9f, size * 5f, 0.5f);
            Scorch(ground, size);
        }
    }

    public void ModelDown(Vector3 at, bool vehicle)
    {
        if (vehicle)
        {
            Blast(at + Vector3.up, 4.5f);
            return;
        }
        if (library == null) return;
        Play(library.impactSoft != null ? library.impactSoft : groundImpact, at + Vector3.up * 0.8f, 1f, 1.5f);
        Play(groundImpact, at, 1f, 1.5f);
    }

    public void EnergyBlast(Vector3 at, float size)
    {
        if (library == null || library.blastEnergy == null)
        {
            Blast(at, size);
            return;
        }
        Play(library.blastEnergy, at, size * 0.2f, 4f);
        Flash(at, new Color(0.6f, 0.75f, 1f), 6f, size * 4f, 0.35f);
    }

    private void Play(ParticleSystem template, Vector3 at, float scale, float lifetime)
    {
        if (template == null) return;
        EffectPool.Play("Ground/" + template.name, template, at, template.transform.rotation, lifetime, template.transform.localScale * Mathf.Max(0.05f, scale));
    }

    private void Flash(Vector3 at, Color color, float intensity, float range, float duration)
    {
        if (flashesThisSecond >= 10) return;
        flashesThisSecond++;
        DestructionFx.Flash(at + Vector3.up * 2f, color, intensity, range, duration);
    }

    private void Scorch(Vector3 at, float radius)
    {
        if (library == null || library.scorch == null) return;
        GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(mark.GetComponent<Collider>());
        mark.name = "Scorch";
        mark.transform.SetParent(transform, false);
        mark.transform.position = at + Vector3.up * 0.08f;
        mark.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
        mark.transform.localScale = Vector3.one * radius * 1.6f;
        Renderer renderer = mark.GetComponent<Renderer>();
        renderer.sharedMaterial = library.scorch;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(mark, 40f);
    }

    public void Burn(Transform wreck, float size, float seconds)
    {
        if (library == null || wreck == null) return;
        ParticleSystem template = size > 2.5f ? library.fire : library.fireSmall;
        GameObject fire = DestructionFx.Attach(template, wreck, wreck.position + Vector3.up * 0.6f * wreck.lossyScale.y, Mathf.Max(0.4f, size * 0.45f) / Mathf.Max(0.05f, wreck.lossyScale.x));
        if (fire != null) StartCoroutine(Extinguish(fire, seconds));
    }

    private static IEnumerator Extinguish(GameObject fire, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        DestructionFx.StopEmitting(fire);
        yield return new WaitForSeconds(6f);
        if (fire != null) Destroy(fire);
    }

    public void Shell(Vector3 from, Vector3 to, float flight)
    {
        StartCoroutine(Lob(from, to, flight));
    }

    private IEnumerator Lob(Vector3 from, Vector3 to, float flight)
    {
        GameObject shell = Tracer("Shell", from, new Color(1f, 0.72f, 0.35f), 0.32f, 0.45f);
        float apex = Mathf.Max(18f, Vector3.Distance(from, to) * 0.45f);
        float t = 0f;
        while (t < flight && shell != null)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / flight);
            shell.transform.position = Vector3.Lerp(from, to, k) + Vector3.up * apex * 4f * k * (1f - k);
            yield return null;
        }
        if (shell != null) Destroy(shell, 0.5f);
    }

    private GameObject Tracer(string name, Vector3 at, Color color, float width, float time)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.position = at;
        if (library == null || library.engineTrail == null) return go;
        TrailRenderer trail = go.AddComponent<TrailRenderer>();
        trail.sharedMaterial = library.engineTrail;
        trail.time = time;
        trail.minVertexDistance = 0.4f;
        trail.startWidth = width;
        trail.endWidth = width * 0.2f;
        trail.startColor = color;
        trail.endColor = new Color(0.5f, 0.5f, 0.5f, 0f);
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        return go;
    }

    public void Muzzle(Vector3 at, Vector3 direction, float size)
    {
        if (library == null) return;
        Vector3 flat = direction;
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        Quaternion aim = Quaternion.LookRotation(Vector3.Slerp(flat.normalized, Vector3.up, 0.45f));
        if (library.muzzleHeavy != null) EffectPool.Play("Ground/" + library.muzzleHeavy.name, library.muzzleHeavy, at, aim, 0.6f, library.muzzleHeavy.transform.localScale * size);
        Vector3 ground = at;
        ground.y = GroundBattleManager.GroundHeight(at);
        Play(Dust, ground, 0.1f * size, 3f);
        Flash(at, new Color(1f, 0.7f, 0.4f), 3f, 8f * size, 0.08f);
    }

    public void ShellImpact(Vector3 at, float size)
    {
        at.y = GroundBattleManager.GroundHeight(at);
        CameraShake.Shake(at, 0.05f * size);
        Flash(at, new Color(1f, 0.6f, 0.3f), 5f, size * 4f, 0.2f);
        if (library == null)
        {
            Blast(at, size);
            return;
        }
        if (groundImpact != null) EffectPool.Play("Ground/" + groundImpact.name, groundImpact, at + Vector3.up * 0.2f, Quaternion.LookRotation(Vector3.up), 1.5f, groundImpact.transform.localScale * size);
        Play(library.blastSmall, at + Vector3.up * 0.4f, size * 0.4f, 3f);
        Play(Dust, at, size * 0.18f, 4f);
        Scorch(at, size * 0.6f);
    }

    private IEnumerator Drop(Vector3 from, Vector3 to, float flight)
    {
        GameObject bomb = Tracer("Bomb", from, new Color(0.75f, 0.72f, 0.68f, 0.6f), 0.35f, 0.4f);
        GameObject body = new GameObject("Casing");
        body.transform.SetParent(bomb.transform, false);
        body.transform.localScale = new Vector3(0.45f, 0.8f, 0.45f);
        body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        body.AddComponent<MeshFilter>().sharedMesh = boltMesh;
        MeshRenderer renderer = body.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = BombMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        float t = 0f;
        Vector3 last = from;
        while (t < flight && bomb != null)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / flight);
            Vector3 p = Vector3.Lerp(from, to, k);
            p.y = Mathf.Lerp(from.y, to.y, k * k);
            if ((p - last).sqrMagnitude > 0.0001f) bomb.transform.rotation = Quaternion.LookRotation(p - last);
            bomb.transform.position = p;
            last = p;
            yield return null;
        }
        if (bomb == null) yield break;
        BombImpact(to, GroundBattleRules.BombingRunWidth * 1.5f);
        Destroy(body);
        Destroy(bomb, 0.5f);
    }

    private Material bombMaterial;

    private Material BombMaterial()
    {
        if (bombMaterial != null) return bombMaterial;
        Material source = library != null && library.boltFallback != null ? library.boltFallback : tracerMaterial;
        bombMaterial = new Material(source) { name = "GroundBomb" };
        if (bombMaterial.HasProperty("_BaseColor")) bombMaterial.SetColor("_BaseColor", new Color(0.16f, 0.17f, 0.18f));
        bombMaterial.DisableKeyword("_EMISSION");
        if (bombMaterial.HasProperty("_EmissionColor")) bombMaterial.SetColor("_EmissionColor", Color.black);
        return bombMaterial;
    }

    public void Beam(Vector3 at, float radius, float duration)
    {
        if (beamPrefab == null) return;
        GameObject beam = Instantiate(beamPrefab, at, Quaternion.identity, transform);
        beam.transform.localScale = new Vector3(radius * 0.25f, 200f, radius * 0.25f);
        StartCoroutine(Widen(beam, radius, duration));
        if (library != null)
        {
            StartCoroutine(Charge(at, radius, duration));
        }
    }

    private IEnumerator Charge(Vector3 at, float radius, float duration)
    {
        float end = Time.time + duration * 0.85f;
        while (Time.time < end)
        {
            Vector2 ring = Random.insideUnitCircle * radius * 0.8f;
            Vector3 p = at + new Vector3(ring.x, 0f, ring.y);
            p.y = GroundBattleManager.GroundHeight(p);
            Play(Dust, p, 0.35f, 3f);
            if (Random.value < 0.35f) Play(library.sparks, p + Vector3.up, 0.6f, 1f);
            yield return new WaitForSeconds(0.12f);
        }
        Vector3 ground = at;
        ground.y = GroundBattleManager.GroundHeight(at);
        EnergyBlast(ground + Vector3.up * 2f, radius * 2f);
        Play(library.groundSmoke, ground, radius * 0.12f, 10f);
    }

    public void Smoke(Vector3 at, float radius, float seconds)
    {
        if (smokePrefab == null) return;
        GroundSmoke smoke = Instantiate(smokePrefab, at, Quaternion.identity, transform);
        smoke.Begin(radius, seconds);
    }

    public void Warning(Vector3 at, float radius, float seconds)
    {
        Marker(at, Vector3.forward, radius * 2f, radius * 2f, false, seconds);
    }

    public void WarningLine(Vector3 from, Vector3 to, float width, float seconds)
    {
        Vector3 dir = to - from;
        dir.y = 0f;
        Marker((from + to) * 0.5f, dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward, width, dir.magnitude, true, seconds);
    }

    private Material ringMaterial, laneMaterial;
    private static readonly Color WarningColor = new Color(1f, 0.32f, 0.12f, 1f);

    private Material MarkerMaterial(bool lane)
    {
        if (lane && laneMaterial != null) return laneMaterial;
        if (!lane && ringMaterial != null) return ringMaterial;
        Renderer source = warningPrefab != null ? warningPrefab.GetComponentInChildren<Renderer>() : null;
        if (source == null || source.sharedMaterial == null) return null;
        Material material = new Material(source.sharedMaterial) { name = lane ? "GroundLaneMarker" : "GroundRingMarker" };
        Texture2D texture = lane ? LaneTexture() : RingTexture();
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
        material.SetColor("_BaseColor", WarningColor);
        material.renderQueue = 3010;
        if (lane) laneMaterial = material;
        else ringMaterial = material;
        return material;
    }

    private static Texture2D RingTexture()
    {
        const int n = 256;
        Color32[] pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx);
                float a = 0f;
                a = Mathf.Max(a, Band(r, 0.95f, 0.025f));
                a = Mathf.Max(a, Band(r, 0.86f, 0.008f) * 0.7f);
                float dash = Mathf.Repeat(angle / (Mathf.PI * 2f) * 24f, 1f) < 0.55f ? 1f : 0f;
                a = Mathf.Max(a, Band(r, 0.6f, 0.012f) * 0.55f * dash);
                bool spoke = Mathf.Abs(dx) < 0.012f || Mathf.Abs(dy) < 0.012f;
                if (spoke && r > 0.12f && r < 0.36f) a = Mathf.Max(a, 0.8f);
                if (r < 0.95f) a = Mathf.Max(a, 0.1f + 0.08f * r);
                if (r > 0.99f) a = 0f;
                byte alpha = (byte)(Mathf.Clamp01(a) * 255f);
                pixels[y * n + x] = new Color32(255, 255, 255, alpha);
            }
        }
        Texture2D texture = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "RingMarker", wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    private static Texture2D LaneTexture()
    {
        const int w = 64, h = 64;
        Color32[] pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                float edge = Mathf.Max(Band(u, 0.04f, 0.03f), Band(u, 0.96f, 0.03f));
                float chevron = Mathf.Repeat(v - Mathf.Abs(u - 0.5f) * 0.6f, 1f);
                float arrow = chevron > 0.45f && chevron < 0.6f && u > 0.2f && u < 0.8f ? 0.6f : 0f;
                float a = Mathf.Max(0.1f, Mathf.Max(edge, arrow));
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
        }
        Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "LaneMarker", wrapMode = TextureWrapMode.Repeat };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    private static float Band(float value, float centre, float half) => Mathf.Clamp01(1f - Mathf.Abs(value - centre) / half);

    private void Marker(Vector3 centre, Vector3 forward, float width, float length, bool lane, float seconds)
    {
        Material material = MarkerMaterial(lane);
        if (material == null) return;
        const int cells = 24;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3[] vertices = new Vector3[(cells + 1) * (cells + 1)];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[cells * cells * 6];
        for (int z = 0; z <= cells; z++)
        {
            for (int x = 0; x <= cells; x++)
            {
                float u = x / (float)cells, v = z / (float)cells;
                Vector3 p = centre + right * (u - 0.5f) * width + forward * (v - 0.5f) * length;
                p.y = GroundBattleManager.GroundHeight(p) + 0.25f;
                vertices[z * (cells + 1) + x] = p;
                uvs[z * (cells + 1) + x] = lane ? new Vector2(u, v * length / Mathf.Max(1f, width)) : new Vector2(u, v);
            }
        }
        int t = 0;
        for (int z = 0; z < cells; z++)
        {
            for (int x = 0; x < cells; x++)
            {
                int i = z * (cells + 1) + x;
                triangles[t++] = i; triangles[t++] = i + cells + 1; triangles[t++] = i + 1;
                triangles[t++] = i + 1; triangles[t++] = i + cells + 1; triangles[t++] = i + cells + 2;
            }
        }
        Mesh mesh = new Mesh { name = "Marker", vertices = vertices, uv = uvs, triangles = triangles };
        mesh.RecalculateBounds();
        GameObject go = new GameObject(lane ? "StrikeLane" : "StrikeRing");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        StartCoroutine(Pulse(go, renderer, mesh, seconds));
    }

    private static IEnumerator Pulse(GameObject go, Renderer renderer, Mesh mesh, float seconds)
    {
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        float t = 0f;
        while (t < seconds && go != null)
        {
            t += Time.deltaTime;
            float fade = Mathf.Clamp01(t * 4f) * Mathf.Clamp01((seconds - t) * 2f);
            Color c = WarningColor;
            c.a = (0.6f + 0.4f * Mathf.Sin(t * 9f)) * fade;
            block.SetColor("_BaseColor", c);
            renderer.SetPropertyBlock(block);
            yield return null;
        }
        if (go != null) Destroy(go);
        if (mesh != null) Destroy(mesh);
    }

    public void BombingRun(Vector3 from, Vector3 to, float delay, bool avanti)
    {
        GameObject model = library != null ? (avanti ? library.avantiBomber : library.humanBomber) : null;
        if (model == null) model = bomberPrefab;
        Vector3 dir = to - from;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        Vector3 forward = dir.normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float speed = GroundBattleRules.BombingRunLength / GroundBattleRules.BombingRunDuration;
        float altitude = GroundBattleRules.BombingRunAltitude;
        float baseHeight = Mathf.Max(GroundBattleManager.GroundHeight(from), GroundBattleManager.GroundHeight(to));
        Color engine = avanti ? new Color(0.35f, 0.9f, 1f) : new Color(1f, 0.7f, 0.4f);
        Transform[] planes = new Transform[3];
        for (int i = 0; i < 3 && model != null; i++)
        {
            Vector3 offset = right * (i - 1) * 7f - forward * Mathf.Abs(i - 1) * 6f;
            GameObject plane = new GameObject("Bomber");
            plane.transform.SetParent(transform, false);
            plane.transform.SetPositionAndRotation(from, Quaternion.LookRotation(forward));
            GameObject hull = Instantiate(model, plane.transform, false);
            hull.transform.localRotation = model == bomberPrefab ? model.transform.localRotation : Quaternion.Euler(-90f, 0f, 0f);
            hull.transform.localScale = model.transform.localScale * (model == bomberPrefab ? 1.4f : 3f);
            foreach (Collider c in hull.GetComponentsInChildren<Collider>()) Destroy(c);
            if (library != null && library.engineTrail != null)
            {
                TrailRenderer trail = plane.AddComponent<TrailRenderer>();
                trail.sharedMaterial = library.engineTrail;
                trail.time = 1.8f;
                trail.minVertexDistance = 0.8f;
                trail.startWidth = 1.1f;
                trail.endWidth = 3.5f;
                trail.startColor = new Color(engine.r, engine.g, engine.b, 0.9f);
                trail.endColor = new Color(0.8f, 0.8f, 0.85f, 0f);
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.emitting = false;
            }
            planes[i] = plane.transform;
            StartCoroutine(Sortie(plane.transform, from + offset, forward, speed, baseHeight + altitude + (i == 1 ? 0f : 1.5f), delay, i * 0.08f));
        }
        StartCoroutine(Carpet(from, to, forward, right, speed, baseHeight + altitude, delay));
    }

    private IEnumerator Sortie(Transform plane, Vector3 over, Vector3 forward, float speed, float altitude, float delay, float wobble)
    {
        const float exit = 6f;
        float approach = Mathf.Max(0.5f, delay);
        float runTime = GroundBattleRules.BombingRunDuration;
        TrailRenderer trail = plane.GetComponent<TrailRenderer>();
        float local = -approach;
        Vector3 previous = Position(local);
        plane.position = previous;
        if (trail != null) { trail.Clear(); trail.emitting = true; }
        bool shook = false;
        while (local < runTime + exit && plane != null)
        {
            local += Time.deltaTime;
            Vector3 p = Position(local);
            Vector3 velocity = p - previous;
            float bank = local < 0f ? Mathf.Sin(local * 1.3f + wobble) * 6f : local > runTime ? -Mathf.Clamp01((local - runTime) * 0.5f) * 25f : 0f;
            if (velocity.sqrMagnitude > 0.00001f) plane.rotation = Quaternion.LookRotation(velocity) * Quaternion.Euler(0f, 0f, bank);
            plane.position = p;
            previous = p;
            if (!shook && local > runTime * 0.5f)
            {
                shook = true;
                CameraShake.Shake(p, 0.22f);
            }
            yield return null;
        }
        if (plane != null) Destroy(plane.gameObject);

        Vector3 Position(float time)
        {
            Vector3 flat = over + forward * speed * time;
            float height = altitude;
            if (time < 0f)
            {
                float a = -time / approach;
                flat -= forward * 110f * a * a;
                height += 55f * a * a;
            }
            else if (time > runTime)
            {
                float a = (time - runTime) / exit;
                flat += forward * speed * 3f * a * a * exit * 0.5f;
                height += 110f * a * a;
            }
            return new Vector3(flat.x, height, flat.z);
        }
    }

    private IEnumerator Carpet(Vector3 from, Vector3 to, Vector3 forward, Vector3 right, float speed, float altitude, float delay)
    {
        int bombs = GroundBattleRules.BombingRunBombs;
        float step = GroundBattleRules.BombingRunDuration / bombs;
        float fall = GroundBattleRules.BombingRunFall;
        if (delay > fall) yield return new WaitForSeconds(delay - fall);
        for (int i = 0; i < bombs; i++)
        {
            Vector3 at = Vector3.Lerp(from, to, (i + 0.5f) / bombs) + right * ((i % 3) - 1) * 3.5f;
            at.y = GroundBattleManager.GroundHeight(at);
            Vector3 release = at - forward * speed * fall;
            release.y = altitude;
            StartCoroutine(Drop(release, at, fall));
            yield return new WaitForSeconds(step);
        }
    }

    public void BombImpact(Vector3 at, float size)
    {
        at.y = GroundBattleManager.GroundHeight(at);
        CameraShake.Shake(at, 0.28f);
        Flash(at, new Color(1f, 0.55f, 0.22f), 9f, size * 5f, 0.3f);
        if (library == null)
        {
            Blast(at + Vector3.up, size);
            return;
        }
        Play(library.blastLarge, at, size * 0.14f, 7f);
        Play(library.blastMedium, at + Vector3.up * size * 0.25f, size * 0.22f, 4f);
        Play(Dust, at, size * 0.08f, 5f);
        if (groundImpact != null) EffectPool.Play("Ground/" + groundImpact.name, groundImpact, at + Vector3.up * 0.3f, Quaternion.LookRotation(Vector3.up), 1.5f, groundImpact.transform.localScale * size * 0.9f);
        Scorch(at, size * 0.8f);
    }

    public void Lightning(Vector3 at)
    {
        if (lightningPrefab != null) Destroy(Instantiate(lightningPrefab, at, Quaternion.identity, transform), 0.35f);
        Flash(at + Vector3.up * 20f, new Color(0.75f, 0.85f, 1f), 12f, 120f, 0.25f);
        Blast(at + Vector3.up, 4f);
    }

    private static IEnumerator Fly(GameObject plane, Vector3 start, Vector3 end, float duration, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        float t = 0f;
        while (t < duration && plane != null)
        {
            t += Time.deltaTime;
            float k = t / duration;
            plane.transform.position = Vector3.Lerp(start, end, k);
            plane.transform.rotation = Quaternion.LookRotation(end - start) * Quaternion.Euler(0f, 0f, Mathf.Sin(k * Mathf.PI * 2f) * 6f);
            yield return null;
        }
        if (plane != null) Destroy(plane);
    }

    public void DropPod(Vector3 at, float duration)
    {
        if (dropPodPrefab == null) return;
        StartCoroutine(Fall(Instantiate(dropPodPrefab, at + Vector3.up * 140f, Quaternion.identity, transform), at, duration));
    }

    private static IEnumerator Grow(GameObject go, float size, float duration)
    {
        float t = 0f;
        while (t < duration && go != null)
        {
            t += Time.deltaTime;
            float k = t / duration;
            go.transform.localScale = Vector3.one * Mathf.Lerp(size * 0.2f, size, Mathf.Sqrt(k));
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    private static IEnumerator Widen(GameObject go, float radius, float duration)
    {
        float t = 0f;
        while (t < duration && go != null)
        {
            t += Time.deltaTime;
            float width = radius * 2f * Mathf.Sin(Mathf.Clamp01(t / duration) * Mathf.PI) + 0.3f;
            go.transform.localScale = new Vector3(width, 200f, width);
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    private IEnumerator Fall(GameObject pod, Vector3 at, float duration)
    {
        Vector3 start = pod.transform.position;
        GameObject trail = library != null && library.fireSmall != null ? DestructionFx.Attach(library.fireSmall, pod.transform, pod.transform.position + Vector3.up * 1.5f, 1.4f) : null;
        float t = 0f;
        duration = Mathf.Max(duration, 0.8f);
        while (t < duration && pod != null)
        {
            t += Time.deltaTime;
            float k = t / duration;
            pod.transform.position = Vector3.Lerp(start, at, k * k);
            yield return null;
        }
        if (trail != null) DestructionFx.StopEmitting(trail);
        if (pod == null) yield break;
        Blast(at + Vector3.up, 6f);
        if (library != null) Play(Dust, at, 1.4f, 4f);
        yield return new WaitForSeconds(6f);
        if (pod != null) Destroy(pod);
    }
}
