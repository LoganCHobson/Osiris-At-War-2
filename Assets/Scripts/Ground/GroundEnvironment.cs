using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public enum GroundWeather { Clear, Rain, Storm, DustStorm, Snow, AshFall, ToxicFog, Night }

public enum GroundHazard { None, Beasts, Eruptions, Lightning, Blizzard }

public static class GroundEnvironment
{
    public static bool AllowNight = true;

    public static GroundWeather PickWeather(PlanetArchetype look, int seed)
    {
        System.Random random = new System.Random(seed ^ 0x3EA7);
        double roll = random.NextDouble();
        if (roll < 0.12 && AllowNight) return GroundWeather.Night;
        roll = random.NextDouble();
        switch (look)
        {
            case PlanetArchetype.Terran:
            case PlanetArchetype.Jungle:
            case PlanetArchetype.Swamp:
                return roll < 0.35 ? GroundWeather.Rain : roll < 0.5 ? GroundWeather.Storm : GroundWeather.Clear;
            case PlanetArchetype.Ocean:
                return roll < 0.45 ? GroundWeather.Storm : roll < 0.7 ? GroundWeather.Rain : GroundWeather.Clear;
            case PlanetArchetype.Desert:
            case PlanetArchetype.Arid:
                return roll < 0.45 ? GroundWeather.DustStorm : GroundWeather.Clear;
            case PlanetArchetype.Tundra:
            case PlanetArchetype.Taiga:
                return roll < 0.55 ? GroundWeather.Snow : GroundWeather.Clear;
            case PlanetArchetype.Volcanic:
                return roll < 0.6 ? GroundWeather.AshFall : GroundWeather.Clear;
            case PlanetArchetype.Toxic:
                return roll < 0.6 ? GroundWeather.ToxicFog : GroundWeather.Clear;
            default:
                return GroundWeather.Clear;
        }
    }

    public static GroundHazard PickHazard(PlanetArchetype look, GroundWeather weather)
    {
        switch (look)
        {
            case PlanetArchetype.Jungle:
            case PlanetArchetype.Swamp:
            case PlanetArchetype.Terran:
            case PlanetArchetype.Taiga:
                return GroundHazard.Beasts;
            case PlanetArchetype.Volcanic:
                return GroundHazard.Eruptions;
            case PlanetArchetype.Tundra:
                return GroundHazard.Blizzard;
        }
        return weather == GroundWeather.Storm ? GroundHazard.Lightning : GroundHazard.None;
    }

    public static float Sight(GroundWeather weather) => weather switch
    {
        GroundWeather.Rain => 0.85f,
        GroundWeather.Storm => 0.75f,
        GroundWeather.DustStorm => 0.55f,
        GroundWeather.Snow => 0.7f,
        GroundWeather.AshFall => 0.65f,
        GroundWeather.ToxicFog => 0.6f,
        GroundWeather.Night => 0.6f,
        _ => 1f
    };

    public static float Accuracy(GroundWeather weather) => weather switch
    {
        GroundWeather.Storm => 0.9f,
        GroundWeather.DustStorm => 0.85f,
        GroundWeather.Snow => 0.92f,
        GroundWeather.Night => 0.9f,
        _ => 1f
    };

    public static float FogScale(GroundWeather weather) => weather switch
    {
        GroundWeather.Rain => 0.75f,
        GroundWeather.Storm => 0.6f,
        GroundWeather.DustStorm => 0.35f,
        GroundWeather.Snow => 0.5f,
        GroundWeather.AshFall => 0.45f,
        GroundWeather.ToxicFog => 0.4f,
        GroundWeather.Night => 0.8f,
        _ => 1f
    };

    public static Color FogTint(GroundWeather weather, Color fog) => weather switch
    {
        GroundWeather.DustStorm => Color.Lerp(fog, new Color(0.75f, 0.58f, 0.36f), 0.7f),
        GroundWeather.AshFall => Color.Lerp(fog, new Color(0.25f, 0.22f, 0.22f), 0.7f),
        GroundWeather.ToxicFog => Color.Lerp(fog, new Color(0.55f, 0.7f, 0.25f), 0.6f),
        GroundWeather.Snow => Color.Lerp(fog, new Color(0.9f, 0.93f, 0.97f), 0.6f),
        GroundWeather.Storm => Color.Lerp(fog, new Color(0.3f, 0.33f, 0.38f), 0.6f),
        GroundWeather.Night => Color.Lerp(fog, new Color(0.08f, 0.1f, 0.17f), 0.8f),
        _ => fog
    };

    public static float SunScale(GroundWeather weather) => weather switch
    {
        GroundWeather.Night => 0.38f,
        GroundWeather.Storm => 0.45f,
        GroundWeather.DustStorm => 0.6f,
        GroundWeather.AshFall => 0.45f,
        GroundWeather.Rain => 0.7f,
        GroundWeather.Snow => 0.8f,
        _ => 1f
    };

    public static string Describe(GroundWeather weather) => weather switch
    {
        GroundWeather.Rain => "Rain: sight reduced",
        GroundWeather.Storm => "Storm: sight and accuracy reduced, lightning",
        GroundWeather.DustStorm => "Dust storm: sight badly reduced",
        GroundWeather.Snow => "Snow: sight reduced",
        GroundWeather.AshFall => "Ash fall: sight reduced",
        GroundWeather.ToxicFog => "Toxic fog: sight badly reduced",
        GroundWeather.Night => "Night: sight and accuracy reduced",
        _ => "Clear skies"
    };

    public static string Describe(GroundHazard hazard) => hazard switch
    {
        GroundHazard.Beasts => "Native predators hunt anyone near their nests",
        GroundHazard.Eruptions => "Eruptions: watch for warning rings",
        GroundHazard.Lightning => "Lightning strikes",
        GroundHazard.Blizzard => "Whiteouts blind both sides",
        _ => "No natural hazards"
    };
}

public class GroundHazards
{
    private const float EruptionMin = 35f;
    private const float EruptionMax = 70f;
    private const float EruptionWarning = 3f;
    private const float EruptionRadius = 8f;
    private const float EruptionDamage = 320f;
    private const float LightningMin = 12f;
    private const float LightningMax = 30f;
    private const float LightningDamage = 180f;
    private const float BlizzardMin = 50f;
    private const float BlizzardMax = 90f;
    private const float BlizzardLength = 18f;
    private const float BeastAggro = 22f;
    private const float BeastLeash = 30f;

    public GroundHazard Kind { get; }
    public bool Whiteout => Time.time < whiteoutUntil;

    private float timer;
    private float whiteoutUntil;

    public GroundHazards(GroundHazard kind)
    {
        Kind = kind;
        timer = Next();
    }

    private float Next() => Kind switch
    {
        GroundHazard.Eruptions => Random.Range(EruptionMin, EruptionMax),
        GroundHazard.Lightning => Random.Range(LightningMin, LightningMax),
        GroundHazard.Blizzard => Random.Range(BlizzardMin, BlizzardMax),
        _ => 2f
    };

    public void SpawnBeasts(GroundBattleManager battle)
    {
        if (Kind != GroundHazard.Beasts || GroundRoster.Beasts == null) return;
        int nests = Random.Range(2, 4);
        for (int i = 0; i < nests; i++)
        {
            if (!battle.RandomOpenGround(28f, out Vector3 at)) continue;
            GroundUnitToken token = new GroundUnitToken { type = GroundRoster.Beasts, armyName = "Native predators", strength = 1f, result = 1f };
            Squad pack = battle.SpawnSquad(GroundBattleRules.Neutral, token, at, null);
            if (pack != null) pack.home = at;
        }
    }

    public void Tick(GroundBattleManager battle, float deltaTime)
    {
        if (Kind == GroundHazard.Beasts)
        {
            BeastTick(deltaTime);
            return;
        }
        if (Kind == GroundHazard.None) return;
        timer -= deltaTime;
        if (timer > 0f) return;
        timer = Next();

        switch (Kind)
        {
            case GroundHazard.Eruptions:
                if (battle.RandomOpenGround(20f, out Vector3 vent))
                {
                    GroundFx.Instance?.Warning(vent, EruptionRadius, EruptionWarning + 0.5f);
                    battle.Explode(GroundBattleRules.Neutral, vent, EruptionRadius, EruptionDamage, GroundRole.Artillery, EruptionWarning, null);
                }
                break;
            case GroundHazard.Lightning:
                Squad struck = Squad.All.Where(s => s.Alive && s.Side != GroundBattleRules.Neutral).OrderBy(_ => Random.value).FirstOrDefault();
                Vector3 bolt = struck != null && Random.value < 0.5f ? struck.Position + Random.insideUnitSphere * 6f : battle.RandomPoint();
                bolt.y = GroundBattleManager.GroundHeight(bolt);
                GroundFx.Instance?.Lightning(bolt);
                battle.Explode(GroundBattleRules.Neutral, bolt, 4f, LightningDamage, GroundRole.Artillery, 0f, null);
                break;
            case GroundHazard.Blizzard:
                whiteoutUntil = Time.time + BlizzardLength;
                break;
        }
    }

    private float beastTimer;

    private void BeastTick(float deltaTime)
    {
        beastTimer -= deltaTime;
        if (beastTimer > 0f) return;
        beastTimer = 1f;
        foreach (Squad beast in Squad.All.Where(s => s.Alive && s.Side == GroundBattleRules.Neutral).ToList())
        {
            Squad prey = Squad.All
                .Where(s => s.Alive && s.Side != GroundBattleRules.Neutral && GroundBattleRules.FlatDistance(s.Position, beast.home) < BeastAggro)
                .OrderBy(s => GroundBattleRules.FlatDistance(s.Position, beast.Position))
                .FirstOrDefault();
            if (prey != null) beast.Attack(prey);
            else if (GroundBattleRules.FlatDistance(beast.Position, beast.home) > BeastLeash || beast.Idle)
            {
                Vector2 wander = Random.insideUnitCircle * 8f;
                beast.MoveTo(beast.home + new Vector3(wander.x, 0f, wander.y), false);
            }
        }
    }
}
