using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public class PlanetaryDefense : MonoBehaviour
{
    public enum Gun { Gauss, Ion }

    public const float GaussCooldown = 120f;
    public const float GaussCharge = 1.4f;
    public const float GaussHullShare = 0.3f;
    public const float GaussFlatDamage = 900f;
    public const float GaussShieldShare = 0.5f;
    public const float IonCooldown = 160f;
    public const float IonCharge = 1.8f;
    public const float IonRadius = 70f;
    public const float IonDisable = 8f;
    public const float AIInterval = 3f;

    public static PlanetaryDefense Instance { get; private set; }

    public bool attackerSide;
    public bool avanti;
    public bool playerControlled;

    public Gun? Targeting { get; private set; }
    public bool HasIon => avanti;
    public string GaussName => avanti ? "Graviton Driver" : "Hypersonic Gauss Cannon";
    public string IonName => "Ion Cannon";

    private readonly float[] readyAt = new float[2];
    private float aiTimer;
    private LineRenderer beam;
    private Material beamMaterial;

    public static PlanetaryDefense Create(bool attacker, bool isAvanti, bool player)
    {
        GameObject host = new GameObject("PlanetaryDefense");
        PlanetaryDefense defense = host.AddComponent<PlanetaryDefense>();
        defense.attackerSide = attacker;
        defense.avanti = isAvanti;
        defense.playerControlled = player;
        defense.readyAt[0] = Time.time + 45f;
        defense.readyAt[1] = Time.time + 60f;
        return defense;
    }

    private void Awake() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (beamMaterial != null) Destroy(beamMaterial);
    }

    public bool Available(Gun gun) => gun == Gun.Gauss || HasIon;
    public float Cooldown(Gun gun) => Mathf.Max(0f, readyAt[(int)gun] - Time.time);
    public bool Ready(Gun gun) => Available(gun) && Cooldown(gun) <= 0f && !GameManager.CombatOver;

    public void BeginTargeting(Gun gun)
    {
        if (!playerControlled || !Ready(gun)) return;
        Targeting = gun;
    }

    public void CancelTargeting() => Targeting = null;

    private void Update()
    {
        if (GameManager.CombatOver) return;
        if (playerControlled)
        {
            UpdatePlayer();
            return;
        }
        aiTimer -= Time.deltaTime;
        if (aiTimer > 0f) return;
        aiTimer = AIInterval;
        if (Ready(Gun.Gauss))
        {
            UnitHealthManager target = Enemies().OrderByDescending(u => u.currentHealth).FirstOrDefault();
            if (target != null) Fire(Gun.Gauss, target);
        }
        if (Ready(Gun.Ion))
        {
            UnitHealthManager target = Enemies()
                .OrderByDescending(u => u.TryGetComponent(out ShieldGenerator shield) && shield.IsUp ? 1 : 0)
                .ThenByDescending(u => Enemies().Count(o => Vector3.Distance(o.transform.position, u.transform.position) < IonRadius))
                .FirstOrDefault();
            if (target != null) Fire(Gun.Ion, target);
        }
    }

    private void UpdatePlayer()
    {
        if (Targeting == null) return;
        if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape))
        {
            Targeting = null;
            return;
        }
        if (!Input.GetMouseButtonDown(0) || UIKit.PointerOverScreenUI()) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        UnitHealthManager target = null;
        foreach (RaycastHit hit in Physics.RaycastAll(ray, Mathf.Infinity).OrderBy(h => h.distance))
        {
            UnitHealthManager unit = hit.collider.GetComponentInParent<UnitHealthManager>();
            if (unit != null && !unit.IsDead && unit.isAttackerSide != attackerSide)
            {
                target = unit;
                break;
            }
        }
        if (target == null)
        {
            float best = 60f;
            foreach (UnitHealthManager unit in Enemies())
            {
                Vector3 screen = cam.WorldToScreenPoint(unit.transform.position);
                if (screen.z < 0f) continue;
                float distance = Vector2.Distance(screen, Input.mousePosition);
                if (distance < best)
                {
                    best = distance;
                    target = unit;
                }
            }
        }
        if (target == null) return;
        Fire(Targeting.Value, target);
        Targeting = null;
    }

    private System.Collections.Generic.IEnumerable<UnitHealthManager> Enemies() =>
        UnitHealthManager.Active.Where(u => u != null && !u.IsDead && u.isAttackerSide != attackerSide && u.sourceShip != null);

    public void Fire(Gun gun, UnitHealthManager target)
    {
        if (!Ready(gun) || target == null) return;
        readyAt[(int)gun] = Time.time + (gun == Gun.Gauss ? GaussCooldown : IonCooldown);
        StartCoroutine(gun == Gun.Gauss ? Gauss(target) : Ion(target));
        if (playerControlled || (GameManager.Instance != null && target.isAttackerSide == GameManager.Instance.PlayerIsAttacker))
            Toast.Show(gun == Gun.Gauss ? $"{GaussName} firing from the surface!" : "Surface ion cannon firing!");
    }

    private Vector3 Muzzle(Vector3 near)
    {
        Vector3 origin = near + new Vector3(0f, -600f, attackerSide ? -900f : 900f);
        return origin;
    }

    private IEnumerator Gauss(UnitHealthManager target)
    {
        Vector3 start = Muzzle(target.transform.position);
        yield return Charge(start, target, GaussCharge, avanti ? new Color(0.7f, 0.4f, 1f) : new Color(1f, 0.85f, 0.45f), 2f);
        if (target == null || target.IsDead) yield break;
        float damage = target.maxHealth * GaussHullShare + GaussFlatDamage;
        if (target.TryGetComponent(out ShieldGenerator shield) && shield.IsUp)
        {
            shield.Drain(damage * GaussShieldShare);
            damage *= 1f - GaussShieldShare;
        }
        int hits = 4;
        for (int i = 0; i < hits; i++) target.DealRandomDamage(damage / hits);
        Sfx.Play(Sfx.Cue.HitShield, target.transform.position, 1f, 0.4f);
    }

    private IEnumerator Ion(UnitHealthManager target)
    {
        Vector3 start = Muzzle(target.transform.position);
        yield return Charge(start, target, IonCharge, new Color(0.35f, 0.75f, 1f), 6f);
        if (target == null) yield break;
        Vector3 centre = target.transform.position;
        foreach (UnitHealthManager unit in Enemies().ToList())
        {
            if (Vector3.Distance(unit.transform.position, centre) > IonRadius) continue;
            if (unit.TryGetComponent(out ShieldGenerator shield) && shield.IsUp) shield.Drain(float.MaxValue / 4f);
            StartCoroutine(Disable(unit));
        }
        Sfx.Play(Sfx.Cue.HitShield, centre, 1f, 0.3f);
    }

    private IEnumerator Disable(UnitHealthManager unit)
    {
        if (unit == null) yield break;
        unit.HoldFire = true;
        ShipSpeed speed = unit.TryGetComponent(out NavMeshAgent agent) ? ShipSpeed.For(agent) : null;
        speed?.SetEngineFactor(0.05f);
        yield return new WaitForSeconds(IonDisable);
        if (unit == null) yield break;
        unit.HoldFire = false;
        speed?.SetEngineFactor(1f);
    }

    private IEnumerator Charge(Vector3 from, UnitHealthManager target, float seconds, Color color, float width)
    {
        if (beam == null)
        {
            beam = gameObject.AddComponent<LineRenderer>();
            beamMaterial = new Material(Shader.Find("Sprites/Default"));
            beam.sharedMaterial = beamMaterial;
            beam.positionCount = 2;
            beam.useWorldSpace = true;
        }
        float t = 0f;
        while (t < seconds && target != null && !target.IsDead)
        {
            t += Time.deltaTime;
            float k = t / seconds;
            beam.enabled = true;
            beam.startColor = new Color(color.r, color.g, color.b, 0.15f + 0.5f * k);
            beam.endColor = new Color(color.r, color.g, color.b, 0.05f + 0.6f * k);
            beam.startWidth = beam.endWidth = width * (0.15f + k * 0.4f);
            beam.SetPosition(0, from);
            beam.SetPosition(1, target.transform.position);
            yield return null;
        }
        if (target != null)
        {
            beam.startColor = beam.endColor = new Color(color.r, color.g, color.b, 1f);
            beam.startWidth = beam.endWidth = width * 1.5f;
            beam.SetPosition(1, target.transform.position);
        }
        yield return new WaitForSeconds(0.15f);
        beam.enabled = false;
    }
}
