using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class Squad : MonoBehaviour, IGroundTarget
{
    public static readonly List<Squad> All = new List<Squad>();

    public GameObject selectionRing;
    public Transform healthBar;
    public Transform healthFill;
    public Transform moraleFill;
    public GameObject suppressedIcon;
    public GameObject brokenIcon;
    public GameObject heroIcon;
    public float barHeight = 3.2f;

    public GroundUnitToken token;
    public RegimentType type;
    public int side;
    public Faction faction;
    public float modifier = 1f;

    public bool attackMove;
    public IGroundTarget orderTarget;
    public bool HasOrder { get; private set; }
    public NavMeshAgent Agent => agent;

    public float morale = 1f;
    public float suppression;
    public bool entrenched;
    public GroundGarrison garrison;
    public GroundGarrison cargo;
    public GroundHeroDefinition hero;
    public bool escort;
    public bool ambush;
    public Vector3 home;

    private NavMeshAgent agent;
    private readonly List<Transform> models = new List<Transform>();
    private readonly List<Renderer> renderers = new List<Renderer>();
    private float maxHealth;
    private float health;
    private float cooldown;
    private IGroundTarget current;
    private Vector3 facing = Vector3.forward;
    private Camera cam;
    private bool shown = true;
    private bool broken;
    private float lastHit = -99f;
    private GroundShield shield;
    private float earnedXp;
    private float overchargeUntil;
    private float chargeUntil;
    private float empUntil;
    private bool overchargeSpent = true;
    private readonly float[] abilityReady = new float[2];
    private GroundGarrison entering;
    private float retargetTimer;

    public int Side => side;
    public bool Alive => health > 0f;
    public Vector3 Position => transform.position;
    public Color PaintColor { get; private set; } = Color.gray;
    public float Radius => type != null ? type.formationSpacing * 1.2f : 2f;
    public float Strength => maxHealth > 0f ? Mathf.Clamp01(health / maxHealth) : 0f;
    public GroundRole Role => type != null ? type.role : GroundRole.Infantry;
    public bool Selected => selectionRing != null && selectionRing.activeSelf;
    public bool Idle => !HasOrder && entering == null && (agent == null || !agent.enabled || !agent.hasPath || agent.remainingDistance < 2f);
    public string Label => token != null ? token.armyName : type != null ? type.DisplayName : name;
    public IGroundTarget Engaging => current;
    public bool Broken => broken;
    public bool Pinned => suppression >= GroundBattleRules.PinnedAt && !Charging;
    public bool Charging => Time.time < chargeUntil;
    public bool Disabled => Time.time < empUntil;
    public bool Garrisoned => garrison != null;
    public bool Shown => shown;
    public bool Concealed => (Garrisoned && !garrison.IsVehicle) || entrenched || GroundSmoke.Inside(transform.position) || (ambush && !HasFired);
    public bool HasFired { get; private set; }
    public float Sight => type != null ? type.sight : 30f;
    public bool Combatant => type != null && !type.civilian;
    public bool IsHero => hero != null;
    public int Xp => (token != null ? token.xp : 0) + Mathf.FloorToInt(earnedXp);
    public GroundRank Rank => GroundVeterancy.RankOf(Xp);

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public void Setup(GroundUnitToken unit, int battleSide, Faction owner, float sideModifier)
    {
        token = unit;
        type = unit.type;
        side = battleSide;
        faction = owner;
        modifier = sideModifier;
        hero = GroundHeroes.Find(unit.hero);
        home = transform.position;
        agent = GetComponent<NavMeshAgent>();
        agent.speed = type.speed;
        agent.acceleration = type.speed * 3f;
        agent.angularSpeed = 240f;
        agent.stoppingDistance = 1.5f;
        agent.radius = Mathf.Clamp(type.formationSpacing * 0.5f, 0.6f, 2.5f);
        agent.avoidancePriority = 30 + (int)type.role * 10;
        int liquid = 1 << GroundBattleRules.LiquidArea;
        agent.areaMask = type.hover ? NavMesh.AllAreas : NavMesh.AllAreas & ~liquid;

        bool isHero = hero != null;
        maxHealth = type.squadSize * type.modelHealth * GroundVeterancy.HealthMultiplier(unit.xp, isHero);
        health = maxHealth * Mathf.Clamp01(unit.strength);
        morale = Mathf.Clamp01(0.85f + GroundVeterancy.MoraleBonus(unit.xp, isHero));
        cooldown = Random.Range(0f, type.fireInterval);
        Color tint = owner != null ? owner.color : battleSide == GroundBattleRules.Neutral ? new Color(0.55f, 0.45f, 0.3f) : Color.gray;
        tint = GroundFactionArt.Paint(owner, tint, type.role == GroundRole.Infantry);
        PaintColor = tint;
        for (int i = 0; i < type.squadSize; i++) models.Add(MakeModel(tint, i));
        if (type.shield > 0f)
        {
            shield = gameObject.AddComponent<GroundShield>();
            shield.Setup(models, maxHealth * type.shield, GroundFxLibrary.Load()?.shieldMaterial);
        }
        if (type.carryCapacity > 0)
        {
            cargo = gameObject.AddComponent<GroundGarrison>();
            cargo.capacity = type.carryCapacity;
            cargo.protection = GroundBattleRules.CarrierProtection;
            cargo.firePorts = false;
            cargo.carrier = this;
            cargo.enterRadius = 5f;
        }
        if (heroIcon != null) heroIcon.SetActive(isHero);
        SetSelected(false);
        RefreshModels(true);
    }

    private Transform MakeModel(Color tint, int index)
    {
        GameObject model = type.modelPrefab != null
            ? Instantiate(type.modelPrefab)
            : GameObject.CreatePrimitive(PrimitiveType.Capsule);
        model.name = "Model" + index;
        foreach (Collider collider in model.GetComponentsInChildren<Collider>()) Destroy(collider);
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", tint);
        block.SetColor("_Color", tint);
        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
        {
            if (renderer.name.StartsWith("Paint") || type.modelPrefab == null) renderer.SetPropertyBlock(block);
            renderers.Add(renderer);
        }
        model.transform.SetParent(transform.parent, true);
        model.transform.position = Slot(index);
        if (hero != null && index == 0) model.transform.localScale *= 1.25f;
        return model.transform;
    }

    private void OnDestroy()
    {
        foreach (Transform model in models) if (model != null) Destroy(model.gameObject);
        if (garrison != null) garrison.Release(this);
    }

    public void SetSelected(bool selected)
    {
        if (selectionRing != null) selectionRing.SetActive(selected && shown);
    }

    public void SetShown(bool visible)
    {
        if (shown == visible) return;
        shown = visible;
        bool inside = Garrisoned;
        foreach (Renderer renderer in renderers) if (renderer != null) renderer.enabled = visible && !inside;
        if (healthBar != null) healthBar.gameObject.SetActive(visible);
        if (!visible && selectionRing != null) selectionRing.SetActive(false);
    }

    public void MoveTo(Vector3 destination, bool attacking)
    {
        if (!Alive || broken || Disabled || escort && attacking) return;
        if (Garrisoned) LeaveGarrison();
        entering = null;
        entrenched = false;
        orderTarget = null;
        attackMove = attacking;
        HasOrder = true;
        if (!agent.enabled || !agent.isOnNavMesh) return;
        agent.isStopped = false;
        agent.SetDestination(destination);
    }

    public void Attack(IGroundTarget target)
    {
        if (!Alive || target == null || broken || !Combatant) return;
        entering = null;
        orderTarget = target;
        attackMove = true;
        HasOrder = true;
    }

    public void Enter(GroundGarrison building)
    {
        if (!Alive || building == null || !building.Accepts(this) || broken) return;
        if (Garrisoned) LeaveGarrison();
        entrenched = false;
        orderTarget = null;
        entering = building;
        HasOrder = true;
        if (agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.SetDestination(building.Position);
        }
    }

    public void Stop()
    {
        orderTarget = null;
        entering = null;
        HasOrder = false;
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.ResetPath();
    }

    private void TakeGarrison(GroundGarrison building)
    {
        entering = null;
        HasOrder = false;
        garrison = building;
        building.Admit(this);
        if (agent.enabled && agent.isOnNavMesh) agent.ResetPath();
        agent.enabled = false;
        transform.position = building.Position;
        foreach (Renderer renderer in renderers) if (renderer != null) renderer.enabled = false;
        if (building.IsVehicle && selectionRing != null) SetSelected(false);
    }

    public void LeaveGarrison()
    {
        if (garrison == null) return;
        GroundGarrison left = garrison;
        garrison = null;
        left.Release(this);
        Vector3 exit = left.Position + Random.insideUnitSphere.normalized * (left.enterRadius + 1.5f);
        exit.y = GroundBattleManager.GroundHeight(exit);
        if (NavMesh.SamplePosition(exit, out NavMeshHit hit, 12f, agent.areaMask)) exit = hit.position;
        transform.position = exit;
        agent.enabled = true;
        agent.Warp(exit);
        foreach (Renderer renderer in renderers) if (renderer != null) renderer.enabled = shown;
        for (int i = 0; i < models.Count; i++) if (models[i] != null) models[i].position = Slot(i);
    }

    public bool AbilityReady(int slot) => Alive && slot < Abilities.Length && Time.time >= abilityReady[slot] && !broken && !Disabled && Usable(Abilities[slot]);
    public float AbilityCooldownLeft(int slot) => slot < abilityReady.Length ? Mathf.Max(0f, abilityReady[slot] - Time.time) : 0f;

    public GroundAbility[] Abilities
    {
        get
        {
            List<GroundAbility> list = new List<GroundAbility>();
            if (type != null && type.abilities != null) list.AddRange(type.abilities.Where(a => a != GroundAbility.None).Take(2));
            if (hero != null && !list.Contains(GroundAbility.Rally)) list.Insert(0, GroundAbility.Rally);
            if (cargo != null && !list.Contains(GroundAbility.Unload)) list.Add(GroundAbility.Unload);
            return list.Take(2).ToArray();
        }
    }

    private bool Usable(GroundAbility ability) => ability != GroundAbility.Unload || (cargo != null && cargo.occupants.Count > 0);

    public bool UseAbility(int slot, Vector3 point)
    {
        GroundAbility[] abilities = Abilities;
        if (slot >= abilities.Length || !AbilityReady(slot)) return false;
        GroundAbility ability = abilities[slot];
        if (GroundBattleRules.Targeted(ability) && GroundBattleRules.FlatDistance(point, transform.position) > GroundBattleRules.AbilityRange(ability, type) + 0.5f) return false;
        abilityReady[slot] = Time.time + GroundBattleRules.AbilityCooldown(ability);
        GroundBattleManager battle = GroundBattleManager.Instance;
        switch (ability)
        {
            case GroundAbility.Grenade:
                battle?.Explode(side, point, 3.5f, 240f * modifier, GroundRole.Artillery, 0.8f, this);
                break;
            case GroundAbility.Smoke:
                GroundFx.Instance?.Smoke(point, 8f, 15f);
                break;
            case GroundAbility.Entrench:
                Stop();
                entrenched = true;
                break;
            case GroundAbility.Overcharge:
                overchargeUntil = Time.time + 8f;
                overchargeSpent = false;
                break;
            case GroundAbility.Barrage:
                battle?.Barrage(side, point, 7f, 6, 160f * modifier, 4f, this);
                break;
            case GroundAbility.Charge:
                chargeUntil = Time.time + 6f;
                suppression = 0f;
                morale = Mathf.Min(1f, morale + 0.3f);
                break;
            case GroundAbility.Repair:
                Heal(0.3f);
                break;
            case GroundAbility.Emp:
                GroundFx.Instance?.Blast(point + Vector3.up, 6f);
                foreach (Squad other in All)
                {
                    if (!other.Alive || !GroundBattleRules.Hostile(other.side, side) || !other.type.Vehicle) continue;
                    if (GroundBattleRules.FlatDistance(other.Position, point) > 6f + other.Radius) continue;
                    other.empUntil = Time.time + 5f;
                    if (other.shield != null) other.shield.Collapse();
                }
                break;
            case GroundAbility.Rally:
                float radius = hero != null ? hero.auraRadius : 18f;
                foreach (Squad other in All)
                {
                    if (!other.Alive || other.side != side || GroundBattleRules.FlatDistance(other.Position, transform.position) > radius) continue;
                    other.morale = Mathf.Max(other.morale, 0.9f);
                    other.suppression = 0f;
                    other.broken = false;
                }
                break;
            case GroundAbility.Unload:
                cargo?.EjectAll(0f);
                break;
        }
        return true;
    }

    public void TakeDamage(float amount, GroundRole source) => Hit(amount, source, null, false);

    public void Hit(float amount, GroundRole source, Squad from, bool heavy)
    {
        if (!Alive || amount <= 0f) return;
        if (shield != null)
        {
            amount = shield.Absorb(amount, from != null ? from.Position : transform.position + Random.insideUnitSphere * 10f);
            if (amount <= 0f)
            {
                lastHit = Time.time;
                return;
            }
        }
        float cover = 0f;
        if (Garrisoned) cover = garrison.protection;
        else if (type.role != GroundRole.Armor)
        {
            cover = CoverProp.ReductionAt(transform.position);
            if (entrenched) cover = Mathf.Max(cover, GroundBattleRules.EntrenchCover);
        }
        if (from != null && GroundSmoke.Inside(transform.position) && !GroundSmoke.Inside(from.Position)) cover = Mathf.Max(cover, 0.5f);
        float dealt = amount * (1f - type.armor) * (1f - cover);
        int before = ModelsAlive;
        health -= dealt;
        lastHit = Time.time;
        if (from != null && GroundBattleRules.Hostile(from.side, side)) from.earnedXp += dealt * GroundVeterancy.XpPerDamage;

        if (type.role == GroundRole.Infantry && !type.civilian && !Charging)
        {
            float pressure = dealt / Mathf.Max(1f, maxHealth) * GroundBattleRules.SuppressionPerHit * (heavy || source == GroundRole.Artillery ? 2f : 1f);
            if (Garrisoned) pressure *= 0.3f;
            suppression = Mathf.Clamp01(suppression + pressure);
        }
        if (!type.beast && !type.civilian)
        {
            float resolve = faction != null && faction.IsAvanti ? GroundBattleRules.AvantiResolve : 1f;
            if (type.Vehicle) resolve *= 0.5f;
            morale = Mathf.Clamp01(morale - dealt / Mathf.Max(1f, maxHealth) * GroundBattleRules.MoralePerHit * resolve);
        }

        if (health <= 0f)
        {
            health = 0f;
            Die();
            return;
        }
        int lost = before - ModelsAlive;
        if (lost > 0 && !type.beast) morale = Mathf.Clamp01(morale - lost * GroundBattleRules.MoralePerModel);
        RefreshModels(false);
    }

    public void TakeFraction(float fraction) => Hit(maxHealth * fraction / Mathf.Max(0.1f, 1f - type.armor), GroundRole.Artillery, null, false);

    private void Die()
    {
        if (type.Vehicle) GroundFx.Instance?.Blast(transform.position + Vector3.up, 7f);
        SetSelected(false);
        if (token != null) token.result = 0f;
        if (token != null) token.earnedXp = Mathf.FloorToInt(earnedXp);
        cargo?.EjectAll(GroundBattleRules.EjectDamage);
        if (garrison != null) garrison.Release(this);
        foreach (Transform model in models)
        {
            if (model == null || !model.gameObject.activeSelf) continue;
            if (type.Vehicle) Wreck(model, type.walker);
            else if (shown && !Garrisoned) GroundCorpse.Body(model, GroundBattleManager.Instance != null ? GroundBattleManager.Instance.worldRoot : null);
        }
        foreach (Squad other in All)
        {
            if (other == this || !other.Alive || other.side != side || other.type.beast) continue;
            if (GroundBattleRules.FlatDistance(other.Position, transform.position) < 20f) other.morale = Mathf.Clamp01(other.morale - GroundBattleRules.MoraleNearbyDeath);
        }
        GroundBattleManager.Instance?.SquadDied(this);
        Destroy(gameObject);
    }

    public void Heal(float fraction)
    {
        if (!Alive) return;
        health = Mathf.Min(maxHealth, health + maxHealth * fraction);
        RefreshModels(false);
    }

    private int ModelsAlive
    {
        get
        {
            float perModel = maxHealth / Mathf.Max(1, models.Count);
            return Mathf.Clamp(Mathf.CeilToInt(health / perModel - 0.001f), 0, models.Count);
        }
    }

    private void RefreshModels(bool instant)
    {
        int alive = ModelsAlive;
        for (int i = 0; i < models.Count; i++)
        {
            if (models[i] == null) continue;
            bool show = i < alive;
            if (models[i].gameObject.activeSelf != show)
            {
                if (!show && !instant && shown && !Garrisoned) GroundFx.Instance?.ModelDown(models[i].position, type.Vehicle);
                if (!show && !instant && type.Vehicle) Wreck(models[i], type.walker);
                else if (!show && !instant && shown && !Garrisoned) GroundCorpse.Body(models[i], GroundBattleManager.Instance != null ? GroundBattleManager.Instance.worldRoot : null);
                models[i].gameObject.SetActive(show);
            }
        }
    }

    private static void Wreck(Transform model, bool topple)
    {
        Bounds local = new Bounds(Vector3.zero, Vector3.zero);
        bool any = false;
        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || filter.name == "Shield") continue;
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
        Vector3 scale = model.lossyScale;
        float footprint = any ? Mathf.Max(local.size.x * Mathf.Abs(scale.x), local.size.z * Mathf.Abs(scale.z)) : 3f;
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle == null) return;
        GroundCorpse.Hulk(model, battle.worldRoot, topple);
        battle.SpawnWreck(model.position, model.rotation, footprint, false);
    }

    public static (float damage, float morale) AuraAt(int side, Vector3 position)
    {
        float damage = 0f, morale = 0f;
        foreach (Squad squad in All)
        {
            if (squad.hero == null || !squad.Alive || squad.side != side) continue;
            if (GroundBattleRules.FlatDistance(squad.Position, position) > squad.hero.auraRadius) continue;
            damage = Mathf.Max(damage, squad.hero.auraDamage);
            morale = Mathf.Max(morale, squad.hero.auraMorale);
        }
        return (damage, morale);
    }

    private void Update()
    {
        if (!Alive || agent == null) return;
        float dt = Time.deltaTime;
        (float auraDamage, float auraMorale) = AuraAt(side, transform.position);

        if (overchargeUntil > 0f && Time.time >= overchargeUntil && !overchargeSpent)
        {
            overchargeSpent = true;
            TakeFraction(0.15f);
            if (!Alive) return;
        }

        if (Time.time - lastHit > 2f) suppression = Mathf.Max(0f, suppression - GroundBattleRules.SuppressionDecay * dt);
        if (!type.beast && !type.civilian)
        {
            float regen = GroundBattleRules.MoraleRegen * (1f + auraMorale * 4f) * (Time.time - lastHit > 4f ? 1f : 0.2f);
            if (broken) regen *= 2f;
            morale = Mathf.Clamp01(morale + regen * dt);
            if (!broken && morale < GroundBattleRules.BrokenAt && !Garrisoned) Break();
            else if (broken && morale >= GroundBattleRules.RalliedAt) broken = false;
        }

        if (entering != null)
        {
            if (!entering.isActiveAndEnabled || !entering.Accepts(this)) entering = null;
            else if (GroundBattleRules.FlatDistance(transform.position, entering.Position) <= entering.enterRadius + 1.5f) TakeGarrison(entering);
        }

        if (Garrisoned)
        {
            if (garrison == null || !garrison.isActiveAndEnabled) LeaveGarrison();
            else transform.position = garrison.Position;
        }

        if (orderTarget != null && !orderTarget.Alive)
        {
            orderTarget = null;
            HasOrder = false;
        }

        float speed = type.speed * (Pinned ? GroundBattleRules.PinnedSpeed : 1f) * (Charging ? 1.8f : 1f) * (broken ? 1.2f : 1f);
        if (agent.enabled) agent.speed = Disabled ? 0f : speed;

        bool canFire = Combatant && !broken && !Disabled && (!Garrisoned || garrison.firePorts);
        float reach = type.range * (Garrisoned ? GroundBattleRules.GarrisonRange : 1f);
        IGroundTarget inRange = null;
        if (canFire)
        {
            if (orderTarget != null && InReach(orderTarget, reach) && GroundVision.Visible(side, orderTarget)) inRange = orderTarget;
            retargetTimer -= dt;
            if (inRange == null && (current == null || !current.Alive || !InReach(current, reach) || retargetTimer <= 0f))
            {
                retargetTimer = 1f;
                inRange = ChooseTarget(reach);
            }
            else if (inRange == null) inRange = current;
        }
        current = inRange;

        if (agent.enabled && agent.isOnNavMesh && !Disabled)
        {
            if (orderTarget != null)
            {
                bool close = InReach(orderTarget, reach * 0.9f) && GroundVision.Visible(side, orderTarget);
                agent.isStopped = close;
                if (!close && (!agent.hasPath || Vector3.Distance(agent.destination, orderTarget.Position) > 3f)) agent.SetDestination(orderTarget.Position);
            }
            else if (entering == null)
            {
                agent.isStopped = (attackMove && current != null) || entrenched;
                if (HasOrder && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.5f) HasOrder = false;
            }
        }

        if (type.walker && agent.enabled && agent.velocity.sqrMagnitude > 0.5f) CoverProp.Crush(transform.position, type.formationSpacing * 1.2f);

        cooldown -= dt;
        if (current != null && cooldown <= 0f)
        {
            float interval = type.fireInterval * (Pinned ? GroundBattleRules.PinnedFireRate : 1f);
            cooldown = interval * Random.Range(0.85f, 1.15f);
            Fire(current, auraDamage);
        }

        if (!Garrisoned)
        {
            Vector3 velocity = agent.enabled ? agent.velocity : Vector3.zero;
            velocity.y = 0f;
            Vector3 look = current != null ? current.Position - transform.position : velocity;
            look.y = 0f;
            if (look.sqrMagnitude > 0.1f) facing = Vector3.Slerp(facing, look.normalized, dt * 5f);

            for (int i = 0; i < models.Count; i++)
            {
                Transform model = models[i];
                if (model == null || !model.gameObject.activeSelf) continue;
                Vector3 slot = Slot(i);
                if (type.hover) slot.y += 0.6f + Mathf.Sin(Time.time * 2f + i) * 0.12f;
                model.position = Vector3.Lerp(model.position, slot, dt * 6f);
                if (facing.sqrMagnitude > 0.01f) model.rotation = Quaternion.Slerp(model.rotation, Quaternion.LookRotation(facing), dt * 6f);
            }
        }

        UpdateBar();
    }

    private void Break()
    {
        broken = true;
        entrenched = false;
        orderTarget = null;
        entering = null;
        HasOrder = true;
        Vector3 fallback = home;
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle != null && side < 2)
        {
            Vector2 zone = battle.ZoneOf(side);
            fallback = new Vector3(zone.x, 0f, zone.y);
        }
        if (agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.SetDestination(fallback);
        }
    }

    private bool InReach(IGroundTarget target, float reach) =>
        target != null && GroundBattleRules.FlatDistance(transform.position, target.Position) - target.Radius <= reach;

    private IGroundTarget ChooseTarget(float reach)
    {
        IGroundTarget best = null;
        float bestScore = float.MaxValue;
        foreach (IGroundTarget target in Targets())
        {
            if (target == null || !target.Alive || !GroundBattleRules.Hostile(target.Side, side)) continue;
            if (target is ObjectiveStructure && side == GroundBattleRules.Defender) continue;
            if (target is Squad squad && (!squad.Combatant && side == GroundBattleRules.Neutral)) continue;
            float distance = GroundBattleRules.FlatDistance(transform.position, target.Position) - target.Radius;
            if (distance > reach) continue;
            if (!GroundVision.Visible(side, target)) continue;
            float score = distance / Mathf.Max(1f, reach);
            if (target is Squad enemy)
            {
                score += enemy.Strength * 0.6f;
                score -= (GroundWar.CounterOf(type.role, enemy.Role) - 1f) * 1.5f;
                if (!enemy.Combatant) score -= 0.4f;
            }
            else score += 0.8f;
            if (score < bestScore)
            {
                bestScore = score;
                best = target;
            }
        }
        return best;
    }

    private static IEnumerable<IGroundTarget> Targets()
    {
        foreach (Squad squad in All) yield return squad;
        foreach (ObjectiveStructure structure in ObjectiveStructure.All) yield return structure;
    }

    private void Fire(IGroundTarget target, float auraDamage)
    {
        int shooters = ModelsAlive;
        if (shooters == 0) return;
        bool structure = target is ObjectiveStructure;
        bool indirect = type.role == GroundRole.Artillery;
        Vector3 eye = transform.position + Vector3.up * 1.8f;
        if (!indirect && !structure && !GroundVision.LineOfSight(eye, target.Position + Vector3.up)) return;
        HasFired = true;
        if (entrenched && type.role != GroundRole.Infantry) entrenched = false;

        GroundRole targetRole = target is Squad squad ? squad.Role : GroundRole.Armor;
        float boost = (Time.time < overchargeUntil ? 1.6f : 1f) * (1f + auraDamage) * GroundVeterancy.DamageMultiplier(Xp, hero != null);
        float amount = type.damage * shooters * modifier * boost * GroundBattleRules.Damage(type, targetRole, structure);
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle != null) amount *= battle.WeatherAccuracy;

        Vector3 muzzle = Garrisoned ? garrison.Position + Vector3.up * 2f : eye;
        if (type.splash > 0f && !structure)
        {
            Vector3 impact = target.Position + Random.insideUnitSphere * 1.5f;
            impact.y = target.Position.y;
            foreach (Squad other in All.ToList())
            {
                if (!other.Alive || !GroundBattleRules.Hostile(other.side, side)) continue;
                float distance = GroundBattleRules.FlatDistance(other.Position, impact);
                if (distance > type.splash + other.Radius) continue;
                float falloff = other == target ? 1f : 0.5f;
                other.Hit(amount * falloff * GroundBattleRules.Damage(type, other.Role, false) / Mathf.Max(0.01f, GroundBattleRules.Damage(type, targetRole, false)), type.role, this, true);
            }
            CoverProp.DamageArea(impact, type.splash, amount * 0.4f);
            if (GroundFx.Instance != null && (shown || (target is Squad seen && seen.Shown)))
            {
                if (indirect)
                {
                    float flight = Mathf.Clamp(GroundBattleRules.FlatDistance(transform.position, impact) / 45f, 0.7f, 2f);
                    Vector3 gun = MuzzleOf(shooters);
                    GroundFx.Instance.Muzzle(gun, impact - gun, 1.6f);
                    GroundFx.Instance.Shell(gun, impact, flight);
                    StartCoroutine(DelayedBlast(impact, type.splash, flight));
                }
                else
                {
                    GroundFx.Instance.Fire(faction, MuzzleOf(shooters), impact + Vector3.up * 0.4f, true, GroundFx.Impact.Ground, Color.yellow);
                    StartCoroutine(DelayedBlast(impact, type.splash, GroundBattleRules.FlatDistance(transform.position, impact) / 120f));
                }
            }
            return;
        }
        else if (target is Squad victim)
        {
            victim.Hit(amount, type.role, this, type.role != GroundRole.Infantry);
        }
        else
        {
            target.TakeDamage(amount, type.role);
            earnedXp += amount * GroundVeterancy.XpPerDamage * 0.5f;
        }

        if (GroundFx.Instance == null || (!shown && (target is Squad t && !t.Shown))) return;
        Color color = faction != null ? Color.Lerp(faction.color, Color.white, 0.5f) : Color.yellow;
        bool heavy = type.role != GroundRole.Infantry;
        GroundFx.Impact surface = structure || (target is Squad armoured && armoured.type.Vehicle) ? GroundFx.Impact.Armour : GroundFx.Impact.Flesh;
        int volleys = Mathf.Min(shooters, heavy ? 1 : 4);
        for (int i = 0; i < volleys; i++)
        {
            Vector3 from = Garrisoned ? muzzle : MuzzleOf(shooters);
            bool miss = Random.value < (heavy ? 0.15f : type.mechanical ? 0.1f : 0.35f);
            Vector3 aim = target.Position + Random.insideUnitSphere * target.Radius * (miss ? 1.4f : 0.4f) + Vector3.up * (miss ? 0f : 1f);
            if (miss) aim.y = GroundBattleManager.GroundHeight(aim) + 0.1f;
            GroundFx.Instance.Fire(faction, from, aim, heavy, miss ? GroundFx.Impact.Ground : surface, color);
        }
    }

    private Vector3 MuzzleOf(int shooters)
    {
        Transform model = shooters > 0 ? models[Random.Range(0, shooters)] : null;
        if (model == null) return transform.position + Vector3.up * 1.8f;
        float height = type.role == GroundRole.Infantry ? 1.25f : type.walker ? 3.1f : 1.9f;
        return model.position + Vector3.up * height + model.forward * (type.role == GroundRole.Infantry ? 0.5f : 1.6f);
    }

    private System.Collections.IEnumerator DelayedBlast(Vector3 at, float size, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        GroundFx.Instance?.ShellImpact(at, Mathf.Max(2.5f, size * 1.4f));
    }

    private Vector3 Slot(int index)
    {
        int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(type.squadSize)));
        int row = index / columns, column = index % columns;
        float spacing = type.formationSpacing;
        Vector3 forward = facing.sqrMagnitude > 0.01f ? facing.normalized : transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float stagger = row % 2 == 1 ? spacing * 0.5f : 0f;
        Vector3 offset = right * ((column - (columns - 1) * 0.5f) * spacing + stagger) - forward * (row * spacing);
        Vector3 at = transform.position + offset;
        at.y = GroundBattleManager.GroundHeight(at);
        return at;
    }

    private void UpdateBar()
    {
        if (healthBar == null) return;
        if (cam == null) cam = Camera.main;
        healthBar.position = transform.position + Vector3.up * barHeight;
        if (cam != null) healthBar.rotation = cam.transform.rotation;
        if (healthFill != null)
        {
            float fraction = Strength;
            healthFill.localScale = new Vector3(fraction, 1f, 1f);
            healthFill.localPosition = new Vector3((fraction - 1f) * 0.5f, 0f, -0.01f);
        }
        if (moraleFill != null)
        {
            moraleFill.localScale = new Vector3(morale, 1f, 1f);
            moraleFill.localPosition = new Vector3((morale - 1f) * 0.5f, moraleFill.localPosition.y, -0.01f);
        }
        if (suppressedIcon != null && suppressedIcon.activeSelf != (Pinned && !broken)) suppressedIcon.SetActive(Pinned && !broken);
        if (brokenIcon != null && brokenIcon.activeSelf != broken) brokenIcon.SetActive(broken);
    }

    public void Evacuate()
    {
        if (!Alive) return;
        if (token != null)
        {
            token.result = Strength;
            token.evacuated = true;
            token.earnedXp = Mathf.FloorToInt(earnedXp);
        }
        cargo?.EjectAll(0f);
        if (garrison != null) garrison.Release(this);
        health = 0f;
        SetSelected(false);
        GroundFx.Instance?.DropPod(transform.position, 0.01f);
        Destroy(gameObject);
    }

    public GroundUnitToken Result()
    {
        if (token != null)
        {
            if (!token.evacuated) token.result = Alive ? Strength : 0f;
            token.earnedXp = Mathf.FloorToInt(earnedXp);
        }
        return token;
    }
}
