using System.Collections.Generic;
using UnityEngine;

public static class GroundVision
{
    private static readonly HashSet<Squad>[] seen = { new HashSet<Squad>(), new HashSet<Squad>(), new HashSet<Squad>() };
    private static float timer;

    public static bool Enabled { get; set; } = true;
    public static float SightMultiplier { get; set; } = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        foreach (HashSet<Squad> set in seen) set.Clear();
        timer = 0f;
        Enabled = true;
        SightMultiplier = 1f;
    }

    public static void Reset()
    {
        foreach (HashSet<Squad> set in seen) set.Clear();
        timer = 0f;
    }

    public static bool Visible(int viewer, IGroundTarget target)
    {
        if (!Enabled || target == null || viewer < 0 || viewer > 2) return true;
        if (!(target is Squad squad)) return true;
        if (squad.Side == viewer) return true;
        return seen[viewer].Contains(squad);
    }

    public static void Tick(float deltaTime, int playerSide)
    {
        timer -= deltaTime;
        if (timer > 0f) return;
        timer = GroundBattleRules.SightTick;

        for (int viewer = 0; viewer < 3; viewer++)
        {
            HashSet<Squad> set = seen[viewer];
            set.Clear();
            foreach (Squad target in Squad.All)
            {
                if (!target.Alive || target.Side == viewer) continue;
                if (SeenBy(viewer, target)) set.Add(target);
            }
        }

        foreach (Squad squad in Squad.All)
        {
            bool shown = playerSide < 0 || !Enabled || squad.Side == playerSide || seen[playerSide].Contains(squad);
            squad.SetShown(shown);
        }
    }

    private static bool SeenBy(int viewer, Squad target)
    {
        foreach (Squad eye in Squad.All)
        {
            if (!eye.Alive || eye.Side != viewer) continue;
            float sight = eye.Sight * SightMultiplier;
            float eyeHeight = eye.Position.y + 1.8f;
            sight += Mathf.Max(0f, eyeHeight - target.Position.y) * GroundBattleRules.SightPerHeight;
            if (target.Concealed) sight *= 0.5f;
            float distance = GroundBattleRules.FlatDistance(eye.Position, target.Position);
            if (distance > sight) continue;
            if (distance < 8f || LineOfSight(eye.Position + Vector3.up * 1.8f, target.Position + Vector3.up * 1.2f)) return true;
        }
        return false;
    }

    public static bool LineOfSight(Vector3 from, Vector3 to)
    {
        if (GroundSmoke.Blocks(from, to)) return false;
        GroundBattleManager battle = GroundBattleManager.Instance;
        if (battle == null || battle.Region == null) return true;
        const int samples = 8;
        for (int i = 1; i < samples; i++)
        {
            float t = i / (float)samples;
            Vector3 p = Vector3.Lerp(from, to, t);
            if (battle.Region.Height(p.x, p.z) > p.y + 0.4f) return false;
        }
        return true;
    }
}
