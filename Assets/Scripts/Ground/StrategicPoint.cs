using System.Collections.Generic;
using UnityEngine;

public class StrategicPoint : MonoBehaviour
{
    public static readonly List<StrategicPoint> All = new List<StrategicPoint>();

    public Renderer[] paint;
    public Transform flag;
    public float flagLow = 0.8f;
    public float flagHigh = 4.2f;

    public float progress;
    public int Owner => progress >= 1f ? GroundBattleRules.Attacker : progress <= -1f ? GroundBattleRules.Defender : -1;

    private MaterialPropertyBlock block;

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public void Tick(float deltaTime)
    {
        int attackers = 0, defenders = 0;
        foreach (Squad squad in Squad.All)
        {
            if (!squad.Alive || !squad.Combatant || squad.Side > GroundBattleRules.Defender || squad.Broken) continue;
            if (GroundBattleRules.FlatDistance(squad.Position, transform.position) > GroundBattleRules.CaptureRadius) continue;
            if (squad.Side == GroundBattleRules.Attacker) attackers++;
            else defenders++;
        }
        if (attackers > 0 && defenders == 0) progress = Mathf.Min(1f, progress + GroundBattleRules.CaptureRate * Mathf.Sqrt(attackers) * deltaTime);
        else if (defenders > 0 && attackers == 0) progress = Mathf.Max(-1f, progress - GroundBattleRules.CaptureRate * Mathf.Sqrt(defenders) * deltaTime);
    }

    public void Show(Color attackerColor, Color defenderColor)
    {
        Color neutral = new Color(0.75f, 0.75f, 0.75f);
        Color color = progress >= 0f ? Color.Lerp(neutral, attackerColor, progress) : Color.Lerp(neutral, defenderColor, -progress);
        block ??= new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        if (paint != null) foreach (Renderer renderer in paint) if (renderer != null) renderer.SetPropertyBlock(block);
        if (flag != null)
        {
            Vector3 local = flag.localPosition;
            local.y = Mathf.Lerp(flagLow, flagHigh, Mathf.Abs(progress));
            flag.localPosition = local;
        }
    }
}
