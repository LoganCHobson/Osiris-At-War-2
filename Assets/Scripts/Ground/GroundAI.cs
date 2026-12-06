using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class GroundAI
{
    private const float Interval = 1.5f;
    private const float GuardSpread = 9f;
    private const float FallBackStrength = 0.3f;
    private const float FlankOffset = 35f;
    private const float AbilityChance = 0.6f;

    private readonly int side;
    private float timer;
    private readonly HashSet<Squad> flankers = new HashSet<Squad>();
    private readonly HashSet<Squad> recovering = new HashSet<Squad>();

    public GroundAI(int battleSide)
    {
        side = battleSide;
        timer = Random.Range(0.2f, Interval);
    }

    public void Tick(GroundBattleManager battle, float deltaTime)
    {
        timer -= deltaTime;
        if (timer > 0f) return;
        timer = Interval;

        if (battle.CanReinforce(side)) battle.Reinforce(side);
        UseStrikes(battle);

        List<Squad> mine = Squad.All.Where(s => s.Alive && s.Side == side).ToList();
        flankers.RemoveWhere(s => s == null || !s.Alive);
        recovering.RemoveWhere(s => s == null || !s.Alive || s.Strength > 0.6f);

        for (int i = 0; i < mine.Count; i++)
        {
            Squad squad = mine[i];
            if (squad.Broken || squad.escort) continue;
            UseAbilities(battle, squad);
            if (Withdraw(battle, squad)) continue;
            if (FocusFire(squad, mine)) continue;
            if (!squad.Idle || squad.Engaging != null) continue;
            if (squad.ambush) continue;
            if (side == GroundBattleRules.Attacker) Attack(battle, squad, i);
            else Defend(battle, squad, i);
        }
    }

    private void UseStrikes(GroundBattleManager battle)
    {
        if (battle.StrikeReady(side, GroundStrike.Lance) && TryFindCluster(GroundBattleRules.OrbitalStrikeRadius, 2, out Vector3 cluster))
            battle.CallStrike(side, GroundStrike.Lance, cluster, cluster);
        if (battle.StrikeReady(side, GroundStrike.Bombardment) && TryFindCluster(GroundBattleRules.BombardmentRadius, 3, out Vector3 area))
            battle.CallStrike(side, GroundStrike.Bombardment, area, area);
        if (battle.StrikeReady(side, GroundStrike.BombingRun) && TryFindLine(out Vector3 from, out Vector3 to))
            battle.CallStrike(side, GroundStrike.BombingRun, from, to);
        else if (battle.StrikeReady(side, GroundStrike.Strafe) && TryFindLine(out Vector3 sFrom, out Vector3 sTo))
            battle.CallStrike(side, GroundStrike.Strafe, sFrom, sTo);
    }

    private bool Withdraw(GroundBattleManager battle, Squad squad)
    {
        if (side != GroundBattleRules.Attacker && side != GroundBattleRules.Defender) return false;
        if (squad.Garrisoned || squad.type.beast) return false;
        if (squad.Strength >= FallBackStrength && !recovering.Contains(squad)) return false;
        if (squad.Strength >= FallBackStrength && recovering.Contains(squad))
        {
            recovering.Remove(squad);
            return false;
        }
        Vector2 zone = battle.ZoneOf(side);
        Vector3 home = new Vector3(zone.x, 0f, zone.y);
        if (!recovering.Contains(squad))
        {
            recovering.Add(squad);
            squad.MoveTo(Around(home, 6f), false);
        }
        if (GroundBattleRules.FlatDistance(squad.Position, home) < 12f)
        {
            if (side == GroundBattleRules.Attacker && battle.CanEvacuate(squad) && squad.Strength < 0.2f) battle.Evacuate(squad);
            else squad.Heal(0.02f);
        }
        return true;
    }

    private bool FocusFire(Squad squad, List<Squad> mine)
    {
        if (squad.Engaging != null || squad.orderTarget != null || !squad.Combatant) return false;
        Squad target = mine
            .Where(m => m != squad && m.Engaging is Squad)
            .Select(m => m.Engaging as Squad)
            .Where(e => e != null && e.Alive && GroundVision.Visible(side, e) && GroundBattleRules.FlatDistance(e.Position, squad.Position) < squad.type.range * 1.6f)
            .OrderBy(e => e.Strength)
            .FirstOrDefault();
        if (target == null) return false;
        squad.Attack(target);
        return true;
    }

    private void UseAbilities(GroundBattleManager battle, Squad squad)
    {
        GroundAbility[] abilities = squad.Abilities;
        for (int slot = 0; slot < abilities.Length; slot++)
        {
            if (!squad.AbilityReady(slot) || Random.value > AbilityChance) continue;
            GroundAbility ability = abilities[slot];
            Squad enemy = squad.Engaging as Squad;
            switch (ability)
            {
                case GroundAbility.Grenade:
                case GroundAbility.Barrage:
                case GroundAbility.Emp:
                    if (enemy != null && (ability != GroundAbility.Emp || enemy.type.Vehicle) &&
                        GroundBattleRules.FlatDistance(enemy.Position, squad.Position) <= GroundBattleRules.AbilityRange(ability, squad.type))
                        squad.UseAbility(slot, enemy.Position);
                    break;
                case GroundAbility.Smoke:
                    if (squad.Strength < 0.6f && enemy != null) squad.UseAbility(slot, squad.Position + (enemy.Position - squad.Position).normalized * 6f);
                    break;
                case GroundAbility.Entrench:
                    if (side == GroundBattleRules.Defender && squad.Idle && !squad.entrenched) squad.UseAbility(slot, squad.Position);
                    break;
                case GroundAbility.Overcharge:
                case GroundAbility.Charge:
                    if (enemy != null && squad.Strength > 0.5f) squad.UseAbility(slot, squad.Position);
                    break;
                case GroundAbility.Repair:
                    if (squad.Strength < 0.6f) squad.UseAbility(slot, squad.Position);
                    break;
                case GroundAbility.Rally:
                    if (Squad.All.Any(s => s.Alive && s.Side == side && (s.Broken || s.Pinned) && GroundBattleRules.FlatDistance(s.Position, squad.Position) < 18f))
                        squad.UseAbility(slot, squad.Position);
                    break;
                case GroundAbility.Unload:
                    if (squad.cargo != null && squad.cargo.occupants.Count > 0 && (enemy != null || squad.Idle)) squad.UseAbility(slot, squad.Position);
                    break;
            }
        }
    }

    private void Attack(GroundBattleManager battle, Squad squad, int index)
    {
        if (battle.Context.mission == GroundMission.Raid && battle.Extracting)
        {
            Vector2 zone = battle.ZoneOf(side);
            squad.MoveTo(Around(new Vector3(zone.x, 0f, zone.y), 6f), false);
            if (battle.CanEvacuate(squad)) battle.Evacuate(squad);
            return;
        }

        ObjectiveStructure camp = battle.Camp;
        if (camp != null && camp.marked)
        {
            squad.MoveTo(Around(camp.Position, GroundBattleRules.CampRadius * 0.5f), true);
            return;
        }
        if (battle.Escort != null && battle.Escort.Alive && battle.Escort != squad)
        {
            squad.MoveTo(Around(battle.Escort.Position, 8f), true);
            return;
        }

        ObjectiveStructure target = ObjectiveStructure.All
            .Where(o => o.Alive && (o.marked || !ObjectiveStructure.All.Any(m => m.marked && m.Alive)))
            .OrderBy(o => GroundBattleRules.FlatDistance(o.Position, squad.Position))
            .FirstOrDefault();
        ObjectiveStructure pad = battle.Context.mission == GroundMission.Assault ? ObjectiveStructure.All.FirstOrDefault(o => o.kind == ObjectiveKind.LandingPad) : null;
        StrategicPoint point = StrategicPoint.All
            .Where(p => p.Owner != side)
            .OrderBy(p => GroundBattleRules.FlatDistance(p.transform.position, squad.Position))
            .FirstOrDefault();

        if (battle.Context.mission == GroundMission.Purge)
        {
            Squad cell = Squad.All.Where(s => s.Alive && s.Side == GroundBattleRules.Defender).OrderBy(s => GroundBattleRules.FlatDistance(s.Position, squad.Position)).FirstOrDefault();
            if (cell != null && GroundVision.Visible(side, cell)) squad.Attack(cell);
            else if (point != null) squad.MoveTo(Around(point.transform.position, 6f), true);
            else squad.MoveTo(battle.RandomPoint(), true);
            return;
        }

        float toObjective = target != null ? GroundBattleRules.FlatDistance(target.Position, squad.Position) : float.MaxValue;
        float toPoint = point != null ? GroundBattleRules.FlatDistance(point.transform.position, squad.Position) : float.MaxValue;
        bool siege = squad.Role == GroundRole.Artillery && toObjective < squad.type.range * 2.5f;

        if (target != null && (siege || toObjective <= toPoint * 0.8f || battle.Context.mission == GroundMission.Sabotage))
        {
            if (index % 3 == 1 && !flankers.Contains(squad) && toObjective > 50f)
            {
                flankers.Add(squad);
                Vector3 across = Vector3.Cross(Vector3.up, (target.Position - squad.Position).normalized);
                Vector3 flank = target.Position + across * FlankOffset * (Random.value < 0.5f ? -1f : 1f);
                squad.MoveTo(flank, true);
                return;
            }
            squad.Attack(target);
            return;
        }
        if (pad != null && (point == null || GroundBattleRules.FlatDistance(pad.Position, squad.Position) < toPoint))
        {
            squad.MoveTo(Around(pad.Position, GroundBattleRules.PadRadius * 0.5f), true);
            return;
        }
        if (point != null)
        {
            squad.MoveTo(Around(point.transform.position, 4f), true);
            return;
        }
        if (battle.Context.mission == GroundMission.Assault && index % 2 == 0 && StrategicPoint.All.Count > 0)
        {
            StrategicPoint hold = StrategicPoint.All[(index / 2) % StrategicPoint.All.Count];
            if (GroundBattleRules.FlatDistance(hold.transform.position, squad.Position) > 8f) squad.MoveTo(Around(hold.transform.position, 4f), true);
            return;
        }
        Squad enemy = NearestEnemy(squad);
        if (enemy != null) squad.Attack(enemy);
    }

    private void Defend(GroundBattleManager battle, Squad squad, int index)
    {
        if (squad.type.CanGarrison && !squad.Garrisoned && index % 4 == 2)
        {
            GroundGarrison post = GroundGarrison.All
                .Where(g => g.isActiveAndEnabled && !g.IsVehicle && g.Accepts(squad))
                .OrderBy(g => GroundBattleRules.FlatDistance(g.Position, squad.Position))
                .FirstOrDefault();
            if (post != null && GroundBattleRules.FlatDistance(post.Position, squad.Position) < 60f)
            {
                squad.Enter(post);
                return;
            }
        }
        if (squad.Garrisoned) return;

        ObjectiveStructure camp = battle.Camp;
        List<ObjectiveStructure> guarded = ObjectiveStructure.All.Where(o => o.Alive || o.kind == ObjectiveKind.LandingPad || o.kind == ObjectiveKind.Camp).ToList();
        if (camp != null && index % 2 == 0)
        {
            if (GroundBattleRules.FlatDistance(camp.Position, squad.Position) > GuardSpread * 1.5f) squad.MoveTo(Around(camp.Position, GuardSpread), true);
            return;
        }
        if (battle.Escort != null && battle.Escort.Alive)
        {
            squad.Attack(battle.Escort);
            return;
        }
        if (index % 3 == 0 && guarded.Count > 0)
        {
            ObjectiveStructure post = guarded.FirstOrDefault(o => o.marked) ?? guarded[(index / 3) % guarded.Count];
            if (GroundBattleRules.FlatDistance(post.Position, squad.Position) > GuardSpread * 1.5f)
                squad.MoveTo(Around(post.Position, GuardSpread), true);
            return;
        }

        StrategicPoint point = StrategicPoint.All
            .Where(p => p.Owner != side)
            .OrderBy(p => GroundBattleRules.FlatDistance(p.transform.position, squad.Position))
            .FirstOrDefault();
        if (point != null)
        {
            squad.MoveTo(Around(point.transform.position, 4f), true);
            return;
        }
        Squad enemy = NearestEnemy(squad);
        if (enemy != null && GroundVision.Visible(side, enemy)) squad.MoveTo(enemy.Position, true);
    }

    private Squad NearestEnemy(Squad squad) => Squad.All
        .Where(s => s.Alive && s.Side != side && s.Side != GroundBattleRules.Neutral)
        .OrderBy(s => GroundBattleRules.FlatDistance(s.Position, squad.Position))
        .FirstOrDefault();

    private bool TryFindCluster(float radius, int needed, out Vector3 at)
    {
        at = Vector3.zero;
        int best = needed - 1;
        foreach (Squad enemy in Squad.All)
        {
            if (!enemy.Alive || enemy.Side == side || enemy.Side == GroundBattleRules.Neutral || !GroundVision.Visible(side, enemy)) continue;
            int near = Squad.All.Count(s => s.Alive && s.Side == enemy.Side && GroundBattleRules.FlatDistance(s.Position, enemy.Position) < radius);
            bool friendly = Squad.All.Any(s => s.Alive && s.Side == side && GroundBattleRules.FlatDistance(s.Position, enemy.Position) < radius + 3f);
            if (friendly || near <= best) continue;
            best = near;
            at = enemy.Position;
        }
        return at != Vector3.zero;
    }

    private bool TryFindLine(out Vector3 from, out Vector3 to)
    {
        from = to = Vector3.zero;
        List<Squad> enemies = Squad.All.Where(s => s.Alive && s.Side != side && s.Side != GroundBattleRules.Neutral && GroundVision.Visible(side, s)).ToList();
        int best = 2;
        foreach (Squad a in enemies)
        {
            foreach (Squad b in enemies)
            {
                if (a == b) continue;
                Vector3 dir = b.Position - a.Position;
                dir.y = 0f;
                if (dir.sqrMagnitude < 25f) continue;
                Vector3 start = a.Position - dir.normalized * 6f;
                Vector3 end = GroundBattleManager.BombingEnd(start, b.Position);
                int hit = enemies.Count(e => DistanceToSegment(e.Position, start, end) <= GroundBattleRules.BombingRunWidth);
                bool friendly = Squad.All.Any(s => s.Alive && s.Side == side && DistanceToSegment(s.Position, start, end) <= GroundBattleRules.BombingRunWidth + 3f);
                if (friendly || hit <= best) continue;
                best = hit;
                from = start;
                to = b.Position;
            }
        }
        return from != Vector3.zero;
    }

    public static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector2 pp = new Vector2(p.x, p.z), aa = new Vector2(a.x, a.z), bb = new Vector2(b.x, b.z);
        Vector2 ab = bb - aa;
        float t = ab.sqrMagnitude > 0.001f ? Mathf.Clamp01(Vector2.Dot(pp - aa, ab) / ab.sqrMagnitude) : 0f;
        return Vector2.Distance(pp, aa + ab * t);
    }

    private static Vector3 Around(Vector3 centre, float spread)
    {
        Vector2 offset = Random.insideUnitCircle * spread;
        return centre + new Vector3(offset.x, 0f, offset.y);
    }
}
