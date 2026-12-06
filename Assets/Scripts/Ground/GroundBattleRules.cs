using System.Collections.Generic;
using UnityEngine;

public interface IGroundTarget
{
    int Side { get; }
    bool Alive { get; }
    Vector3 Position { get; }
    float Radius { get; }
    void TakeDamage(float amount, GroundRole source);
}

public enum GroundStrike { Lance, BombingRun, Bombardment, Strafe }

public static class GroundBattleRules
{
    public const int Attacker = 0;
    public const int Defender = 1;
    public const int Neutral = 2;
    public const int DefaultInitialWave = 3;
    public static int InitialWave = DefaultInitialWave;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => InitialWave = DefaultInitialWave;
    public const float StartRequisition = 120f;
    public const float BaseIncome = 1f;
    public const float IncomePerPoint = 1.6f;
    public const float CapitalIncomeBonus = 0.3f;
    public const float ReinforceBaseCost = 60f;
    public const float ReinforceCostPerPower = 0.4f;
    public const float MunitionsDiscount = 0.25f;
    public const float UnsuppliedSurcharge = 0.5f;
    public const float DropPodDelay = 2.2f;
    public const float SpaceportPodFactor = 0.5f;
    public const float OrbitalStrikeCooldown = 60f;
    public const float OrbitalStrikeDelay = 2.5f;
    public const float OrbitalStrikeRadius = 10f;
    public const float OrbitalStrikeDamage = 1400f;
    public const float OrbitalStrikeDuration = 2.8f;
    public const int OrbitalStrikeBolts = 26;
    public const float OrbitalBoltRadius = 3.5f;
    public const float OrbitalBoltShare = 0.2f;
    public const float BombingRunCooldown = 75f;
    public const float BombingRunLength = 64f;
    public const float BombingRunWidth = 6f;
    public const float BombingRunDelay = 2f;
    public const float BombingRunDuration = 2.4f;
    public const int BombingRunBombs = 12;
    public const float BombingRunAltitude = 24f;
    public const float BombingRunFall = 1.1f;
    public const float BombingRunDamage = 420f;
    public const float StrafeCooldown = 40f;
    public const float StrafeLength = 48f;
    public const float StrafeWidth = 3.5f;
    public const float StrafeDuration = 1.6f;
    public const int StrafeHits = 20;
    public const float StrafeDamage = 90f;
    public const float AntiAirPerSite = 0.25f;
    public const float AntiAirCap = 0.6f;
    public const float BombardmentCooldown = 120f;
    public const float BombardmentRadius = 22f;
    public const float BombardmentDuration = 8f;
    public const int BombardmentShells = 28;
    public const float BombardmentDamage = 260f;
    public const float BombardmentShellRadius = 4.5f;
    public const float PadHoldSeconds = 90f;
    public const float PadRadius = 14f;
    public const float CampRadius = 12f;
    public const float CaptureRadius = 10f;
    public const float CaptureRate = 0.12f;
    public const float LightCover = 0.35f;
    public const float HeavyCover = 0.6f;
    public const float EntrenchCover = 0.45f;
    public const float CoverReach = 1.6f;
    public const float RetreatPenalty = 0.75f;
    public const float TimeLimit = 1200f;
    public const float StructureHealth = 1600f;
    public const float HeadquartersHealth = 3200f;
    public const float ExtractRadius = 24f;

    public const float SuppressionPerHit = 3f;
    public const float SuppressionDecay = 0.18f;
    public const float PinnedAt = 0.6f;
    public const float PinnedSpeed = 0.35f;
    public const float PinnedFireRate = 1.6f;
    public const float MoralePerHit = 1.2f;
    public const float MoralePerModel = 0.07f;
    public const float MoraleNearbyDeath = 0.15f;
    public const float MoraleRegen = 0.05f;
    public const float BrokenAt = 0.12f;
    public const float RalliedAt = 0.5f;
    public const float AvantiResolve = 0.6f;

    public const float SightTick = 0.25f;
    public const float SightPerHeight = 0.8f;
    public const float GarrisonRange = 1.15f;
    public const float GarrisonProtection = 0.7f;
    public const float CarrierProtection = 0.9f;
    public const float EjectDamage = 0.3f;
    public const int BunkerCapacity = 2;
    public const float StructureGarrisonProtection = 0.8f;
    public const float FlushChance = 0.45f;
    public const float FlushDamage = 0.15f;
    public const float CoverHealth = 600f;
    public const float HeavyCoverHealth = 1400f;
    public const int LiquidArea = 4;

    public static int Enemy(int side) => side == Attacker ? Defender : Attacker;
    public static bool Hostile(int a, int b) => a != b;

    public static float StrikeCooldown(GroundStrike strike) => strike switch
    {
        GroundStrike.BombingRun => BombingRunCooldown,
        GroundStrike.Strafe => StrafeCooldown,
        GroundStrike.Bombardment => BombardmentCooldown,
        _ => OrbitalStrikeCooldown
    };

    public static string StrikeName(GroundStrike strike) => strike switch
    {
        GroundStrike.BombingRun => "Bombing run",
        GroundStrike.Strafe => "Strafing run",
        GroundStrike.Bombardment => "Orbital bombardment",
        _ => "Orbital strike"
    };

    public static bool IsAirRun(GroundStrike strike) => strike == GroundStrike.BombingRun || strike == GroundStrike.Strafe;

    public static float RunLength(GroundStrike strike) => strike == GroundStrike.Strafe ? StrafeLength : BombingRunLength;

    public static float ReinforceCost(GroundUnitToken token) =>
        token == null ? 0f : ReinforceBaseCost + token.Power * ReinforceCostPerPower;

    public static float StructureFactor(GroundRole role)
    {
        switch (role)
        {
            case GroundRole.Artillery: return 1.6f;
            case GroundRole.Armor: return 1.2f;
            default: return 0.6f;
        }
    }

    public static float Damage(RegimentType type, GroundRole targetRole, bool structure) =>
        structure ? StructureFactor(type.role) : GroundWar.CounterOf(type.role, targetRole);

    public static IGroundTarget Nearest(Vector3 from, int enemySide, float range, IEnumerable<IGroundTarget> candidates)
    {
        IGroundTarget best = null;
        float bestDistance = range;
        foreach (IGroundTarget target in candidates)
        {
            if (target == null || !target.Alive || target.Side != enemySide) continue;
            float distance = FlatDistance(from, target.Position) - target.Radius;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = target;
            }
        }
        return best;
    }

    public static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    public static float AbilityCooldown(GroundAbility ability) => ability switch
    {
        GroundAbility.Grenade => 25f,
        GroundAbility.Smoke => 35f,
        GroundAbility.Entrench => 15f,
        GroundAbility.Overcharge => 40f,
        GroundAbility.Barrage => 45f,
        GroundAbility.Charge => 30f,
        GroundAbility.Repair => 50f,
        GroundAbility.Emp => 40f,
        GroundAbility.Rally => 45f,
        GroundAbility.Unload => 2f,
        _ => 0f
    };

    public static float AbilityRange(GroundAbility ability, RegimentType type) => ability switch
    {
        GroundAbility.Grenade => 16f,
        GroundAbility.Smoke => 22f,
        GroundAbility.Barrage => type != null ? type.range : 40f,
        GroundAbility.Emp => 18f,
        _ => 0f
    };

    public static bool Targeted(GroundAbility ability) =>
        ability == GroundAbility.Grenade || ability == GroundAbility.Smoke || ability == GroundAbility.Barrage || ability == GroundAbility.Emp;

    public static string AbilityName(GroundAbility ability) => ability switch
    {
        GroundAbility.Grenade => "Grenades",
        GroundAbility.Smoke => "Smoke",
        GroundAbility.Entrench => "Entrench",
        GroundAbility.Overcharge => "Overcharge",
        GroundAbility.Barrage => "Barrage",
        GroundAbility.Charge => "Charge",
        GroundAbility.Repair => "Field repair",
        GroundAbility.Emp => "Ion pulse",
        GroundAbility.Rally => "Rally",
        GroundAbility.Unload => "Unload",
        _ => ""
    };
}
