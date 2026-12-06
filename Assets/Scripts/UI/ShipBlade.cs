using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ShipBlade : MonoBehaviour
{
    public const float HoverDelay = 0.6f;

    public const float Width = 400f;
    private const float SlideTime = 0.18f;
    private const float RefreshInterval = 0.2f;

    private static ShipBlade instance;

    public RectTransform panel;
    public TMP_Text title;
    public TMP_Text subtitle;
    public RectTransform hullRow;
    public RectTransform hullFill;
    public TMP_Text hullText;
    public RectTransform shieldRow;
    public RectTransform shieldFill;
    public TMP_Text shieldText;
    public TMP_Text body;
    public RectTransform heroRow;
    public Image heroPortrait;
    public TMP_Text heroText;

    private Ship ship;
    private UnitHealthManager live;
    private ShieldGenerator shield;
    private int startingHardpoints;
    private float shownAmount;
    private bool wanted;
    private float nextRefreshAt;

    public static void Show(Ship ship, UnitHealthManager live = null)
    {
        if (ship == null) return;
        if (instance == null) instance = UIPrefabs.Spawn<ShipBlade>("ShipBlade");
        if (instance != null) instance.Bind(ship, live);
    }

    public static void Hide()
    {
        if (instance != null) instance.wanted = false;
    }

    private void Awake()
    {
        panel.gameObject.SetActive(false);
    }

    private void Bind(Ship newShip, UnitHealthManager newLive)
    {
        if (newShip != ship || newLive != live)
        {
            ship = newShip;
            live = newLive;
            shield = live != null ? live.GetComponent<ShieldGenerator>() : null;
            HardpointManager hardpoints = live != null ? live.GetComponent<HardpointManager>() : null;
            startingHardpoints = hardpoints != null ? Mathf.Max(hardpoints.hardpoints.Count, ship.prefab.GetComponentsInChildren<HardpointHealth>(true).Length) : 0;
            Refresh();
        }
        wanted = true;
    }

    private void Update()
    {
        shownAmount = Mathf.MoveTowards(shownAmount, wanted ? 1f : 0f, Time.unscaledDeltaTime / SlideTime);
        float eased = 1f - (1f - shownAmount) * (1f - shownAmount);
        panel.anchoredPosition = new Vector2(Mathf.Lerp(Width + 24f, -16f, eased), 0f);
        panel.gameObject.SetActive(shownAmount > 0f);

        if (wanted && Time.unscaledTime >= nextRefreshAt)
        {
            nextRefreshAt = Time.unscaledTime + RefreshInterval;
            Refresh();
        }
    }

    private void Refresh()
    {
        if (ship == null) return;

        ShipEntry entry = live != null ? live.entry : null;
        HeroDefinition hero = entry != null ? entry.Hero : null;
        bool named = entry != null && !string.IsNullOrEmpty(entry.shipName);
        title.text = named ? entry.shipName : ShipInfo.Name(ship);
        if (entry != null && entry.Rank > Veterancy.Rank.Green)
        {
            title.text += $"  <size=60%><color=#{ColorUtility.ToHtmlStringRGB(UIKit.Accent)}>{Veterancy.Title(entry.Rank).ToUpperInvariant()}</color></size>";
        }

        heroRow.gameObject.SetActive(hero != null);
        if (hero != null)
        {
            heroPortrait.sprite = hero.Portrait;
            heroPortrait.enabled = hero.Portrait != null;
            string accent = "#" + ColorUtility.ToHtmlStringRGB(UIKit.Accent);
            heroText.text = $"<color={accent}><b>{hero.title} {hero.name}</b></color>\n<size=14>{hero.BuffSummary().Replace("\n", "   ")}</size>\n<size=13><color=#{ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor)}>Buffs every ship on this side while the flagship lives.</color></size>";
        }
        Faction faction = FactionOf();
        string side = faction != null ? (string.IsNullOrEmpty(faction.factionName) ? faction.name : faction.factionName).ToUpperInvariant() : "";
        string sideColor = faction != null ? "#" + ColorUtility.ToHtmlStringRGB(Color.Lerp(faction.color, Color.white, 0.25f)) : "#FFFFFF";
        string className = named ? $"{ShipInfo.Name(ship)}  ·  " : "";
        subtitle.text = (side.Length > 0 ? $"<color={sideColor}>{side}</color>   " : "") + $"{className}{ShipInfo.CategoryName(ShipInfo.CategoryOf(ship))}  ·  {ShipInfo.Role(ship)}";

        bool inBattle = live != null;
        hullRow.gameObject.SetActive(inBattle);
        shieldRow.gameObject.SetActive(inBattle && shield != null);
        if (inBattle)
        {
            float hull = live.maxHealth > 0f ? Mathf.Clamp01(live.currentHealth / live.maxHealth) : 0f;
            SetBar(hullFill, hullText, hull, live.IsDead ? "Destroyed" : $"{live.currentHealth:#,0} / {live.maxHealth:#,0}");
            if (shield != null)
            {
                SetBar(shieldFill, shieldText, shield.Fraction, shield.IsUp ? $"{shield.Current:#,0} / {shield.Capacity:#,0}" : "Down");
            }
        }

        body.text = Sheet();
    }

    private string Sheet()
    {
        ShipInfo.Sheet s = ShipInfo.Stats(ship);
        string muted = "#" + ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor);
        StringBuilder text = new StringBuilder();
        void Stat(string label, string value) => text.AppendLine($"<color={muted}>{label}</color><pos=46%>{value}");

        if (live != null)
        {
            if (live.TryGetComponent(out Squadron squadron))
            {
                Stat("Craft left", $"{squadron.fighters.Count(f => f != null && f.Alive)} / {s.craft}");
                if (squadron.CurrentTarget != null) Stat("Engaging", UnitName(squadron.CurrentTarget));
            }
            else if (live.TryGetComponent(out HardpointManager hardpoints))
            {
                Stat("Hardpoints", $"{hardpoints.hardpoints.Count} / {startingHardpoints}");
                if (live.TryGetComponent(out ShieldGenerator shield) && shield.Generator != null)
                    Stat("Shield generator", shield.GeneratorDestroyed ? "Destroyed - shield down for good" : "Online");
                UnitHealthManager target = CurrentTarget(live);
                if (target != null) Stat("Engaging", UnitName(target));
            }
            if (live.TryGetComponent(out ShipAltitude altitude))
            {
                string height = Mathf.Abs(altitude.Altitude) < 1f ? "On the plane" : altitude.Altitude.ToString("+0;-0");
                if (Mathf.Abs(altitude.TargetAltitude - altitude.Altitude) > 1f) height += $"  ->  {altitude.TargetAltitude:+0;-0;0}";
                Stat("Altitude", height);
                if (!altitude.Airborne) Stat("Angling", altitude.AutoAttitude ? "Automatic" : "Manual  (Home: auto)");
            }
            if (live.TryGetComponent(out ShipStance stance)) Stat("Stance", $"{stance.Current}  (Y)");
            if (live.TryGetComponent(out ShipAbility ability) && ability.kind != ShipAbility.Kind.None)
            {
                string state = ability.Active ? "<color=#8EE59A>ACTIVE</color>" : ability.Ready ? "Ready  (B)" : $"{Mathf.CeilToInt(ability.CooldownLeft)}s";
                Stat("Ability", $"{ability.Name}  ·  {state}");
            }
            text.AppendLine("<size=8> </size>");
        }

        if (s.craft > 0 && live == null) Stat("Craft", s.craft.ToString());
        Stat("Hull", s.hull.ToString("#,0"));
        if (s.shields > 0f) Stat("Shields", s.shields.ToString("#,0"));
        Stat("Firepower", s.firepower.ToString("#,0"));
        if (s.range > 0f) Stat("Range", s.range.ToString("0"));
        Stat("Speed", s.speed.ToString("0.#"));
        if (!string.IsNullOrEmpty(s.missiles)) Stat(s.missiles.Contains("torpedo") ? "Torpedoes" : "Missiles", s.missiles);
        if (s.pointDefence > 0) Stat("Point defence", s.pointDefence + (ship.GetComponent<ShieldGenerator>() != null ? " beams" : " CIWS"));
        if (s.squadrons > 0) Stat("Hangar", s.squadrons + " squadrons");
        text.AppendLine("<size=8> </size>");
        Stat("Cost", $"${ship.cost}  ·  {ship.populationCost} MP");
        return text.ToString().TrimEnd();
    }

    private static string UnitName(UnitHealthManager unit)
    {
        if (unit.isBattleStation) return "Battle Station";
        if (unit.isShipyardBonus) return "Shipyard";
        return unit.sourceShip != null ? ShipInfo.Name(unit.sourceShip) : unit.name.Replace("(Clone)", "");
    }

    private static UnitHealthManager CurrentTarget(UnitHealthManager unit)
    {
        foreach (TurretController gun in unit.GetComponentsInChildren<TurretController>())
        {
            if (gun.targetFilter == TurretController.TargetFilter.FightersOnly || gun.target == null) continue;
            UnitHealthManager target = gun.target.GetComponentInParent<UnitHealthManager>();
            if (target != null && !target.IsDead) return target;
        }
        return null;
    }

    private Faction FactionOf()
    {
        BattleContext context = BattleContext.Instance;
        if (live != null && context != null && context.hasPendingBattle)
        {
            return live.isAttackerSide ? context.attackerFaction : context.defenderFaction;
        }
        return null;
    }

    private static void SetBar(RectTransform fill, TMP_Text label, float fraction, string text)
    {
        fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
        label.text = text;
    }
}
