using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class GroundReinforcementPanel : MonoBehaviour
{
    public Transform iconContainer;
    public GroundReserveIcon iconPrefab;

    private readonly Dictionary<RegimentType, GroundReserveIcon> icons = new Dictionary<RegimentType, GroundReserveIcon>();
    private float nextRefresh;

    private void Update()
    {
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.25f;
        GroundBattleManager battle = GroundBattleManager.Instance;
        int side = battle != null ? battle.PlayerSide : -1;
        bool live = battle != null && side >= 0 && !battle.Over && !battle.Briefing && !battle.Replaying;
        List<IGrouping<RegimentType, GroundUnitToken>> groups = live
            ? battle.Reserves(side).Where(t => t.type != null).GroupBy(t => t.type).ToList()
            : new List<IGrouping<RegimentType, GroundUnitToken>>();

        foreach (RegimentType gone in icons.Keys.Where(k => groups.All(g => g.Key != k)).ToList())
        {
            if (icons[gone] != null) Destroy(icons[gone].gameObject);
            icons.Remove(gone);
        }
        foreach (IGrouping<RegimentType, GroundUnitToken> group in groups)
        {
            if (!icons.TryGetValue(group.Key, out GroundReserveIcon icon) || icon == null)
            {
                icon = Instantiate(iconPrefab, iconContainer, false);
                icon.type = group.Key;
                icons[group.Key] = icon;
            }
            icon.stack.Clear();
            icon.stack.AddRange(group);
            icon.Refresh(battle, side);
        }
    }
}
