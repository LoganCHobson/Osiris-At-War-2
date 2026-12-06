GALACTIC_SCHEMA = 1
CAMPAIGN_RECORD_SCHEMA = 1

FEATURES = (
    "log_power_ratio",
    "log_player_ratio",
    "power_share",
    "planet_share",
    "value_share",
    "log_income_ratio",
    "recent_losses",
    "raided",
    "raider_is_player",
    "border_pressure",
    "total_threat",
    "interior_share",
    "fleets",
    "idle_fleets",
    "transports",
    "regiments",
    "credits",
    "shipyard_share",
    "station_share",
    "lost_value",
    "time",
    "vs_player",
    "rivals",
    "pop_headroom",
    "yard_tier",
    "income",
    "frontier_share",
    "enemy_fleets_seen",
    "ground_contested",
    "sieges",
)
N_FEATURES = len(FEATURES)

FLEET_ORDERS = ("continue", "hold", "move", "attack", "detach", "merge")
FLEET_FEATURES = tuple(f"order_{o}" for o in FLEET_ORDERS) + (
    "fleet_power_share",
    "log_odds",
    "log_target_value",
    "hops",
    "threat_at_target",
    "friendly_inbound",
    "target_owner_player",
    "target_owner_raider",
    "target_was_ours",
    "target_chokepoint",
    "target_frontline",
    "target_owned",
    "transports_aboard",
    "ground_defenders",
    "fleet_health",
    "threat_here",
    "target_has_yard",
    "target_neutral",
)

BUILD_KINDS = ("save", "ship", "shipyard", "yard_upgrade", "station", "tax_office", "ground_building", "regiment", "probe")
ROLES = ("line", "screen", "carrier", "fighter", "interceptor", "bomber")
BUILD_FEATURES = tuple(f"kind_{k}" for k in BUILD_KINDS) + tuple(f"role_{r}" for r in ROLES) + (
    "cost_over_credits",
    "log_power_per_cost",
    "role_shortfall",
    "site_threat",
    "site_frontline",
    "income_gain",
    "site_value",
)

MISSIONS = ("wait", "assault", "raid", "sabotage", "rescue", "rescue_commander", "purge")
GROUND_FEATURES = tuple(f"mission_{m}" for m in MISSIONS) + (
    "log_odds",
    "region_value",
    "captives",
    "orbit_held",
    "committed_share",
    "log_planet_value",
    "region_is_capital",
)

DECISIONS = ("fleet", "build", "ground")
WIDTHS = {"fleet": len(FLEET_FEATURES), "build": len(BUILD_FEATURES), "ground": len(GROUND_FEATURES)}
RECORD_KEYS = {"fleet": "f", "build": "b", "ground": "g"}

MAX_FLEETS_PER_TICK = 8
MAX_CANDIDATES = {"fleet": 8, "build": 13, "ground": 11}
MAX_BUILD_PICKS = 3
MAX_TICKS = 20

HIDDEN = 64
SCORER_HIDDEN = 32

HEADS = DECISIONS
