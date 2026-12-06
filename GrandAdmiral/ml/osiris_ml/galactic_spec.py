GALACTIC_SCHEMA = 3
CAMPAIGN_RECORD_SCHEMA = 3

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
    "threat_line",
    "threat_screen",
    "threat_carrier",
    "threat_fighter",
    "threat_interceptor",
    "threat_bomber",
    "threat_known",
    "era",
    "heroes_alive",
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
    "order_transfer",
    "hero_aboard",
    "hero_rank",
    "hero_buff",
    "other_power",
    "other_busy",
    "preset_raiders",
    "preset_half",
    "preset_craft",
    "preset_line",
    "detach_share",
    "detach_counter",
)

BUILD_KINDS = ("save", "ship", "shipyard", "yard_upgrade", "station", "station_demolish", "tax_office",
               "ground_building", "regiment", "transport", "probe")
ROLES = ("line", "screen", "carrier", "fighter", "interceptor", "bomber")
GROUND_BUILDINGS = ("barracks", "vehicle_factory", "artillery_foundry", "command_academy", "munitions_plant",
                    "defense_battery", "spaceport", "airfield")
REGIMENT_ROLES = ("infantry", "armor", "artillery", "commander")
BUILD_FEATURES = tuple(f"kind_{k}" for k in BUILD_KINDS) + tuple(f"role_{r}" for r in ROLES)     + tuple(f"building_{b}" for b in GROUND_BUILDINGS) + tuple(f"regiment_{r}" for r in REGIMENT_ROLES) + (
    "cost_over_credits",
    "log_power_per_cost",
    "role_shortfall",
    "site_threat",
    "site_frontline",
    "income_gain",
    "site_value",
    "site_has_yard",
    "site_has_station",
    "site_buildings",
    "site_garrison",
    "site_contested",
    "unlocks_training",
    "transports_short",
    "armies_ready",
    "intel_age",
    "hops",
    "kind_minefield",
    "tier",
    "build_time",
    "counter_score",
    "site_attacks",
    "site_attack_power",
    "site_minefield",
    "yard_rank",
)

MISSIONS = ("wait", "assault", "raid", "sabotage", "rescue", "rescue_commander", "purge", "bombard")
GROUND_FEATURES = tuple(f"mission_{m}" for m in MISSIONS) + (
    "log_odds",
    "region_value",
    "captives",
    "orbit_held",
    "committed_share",
    "log_planet_value",
    "region_is_capital",
    "region_battery",
    "bombardment",
    "region_garrison",
)

DECISIONS = ("fleet", "build", "ground")
WIDTHS = {"fleet": len(FLEET_FEATURES), "build": len(BUILD_FEATURES), "ground": len(GROUND_FEATURES)}
RECORD_KEYS = {"fleet": "f", "build": "b", "ground": "g"}

MAX_FLEETS_PER_TICK = 8
MAX_CANDIDATES = {"fleet": 14, "build": 48, "ground": 12}
MAX_BUILD_PICKS = 6
MAX_GROUND_PICKS = 4
MAX_TICKS = 20

HIDDEN = 64
SCORER_HIDDEN = 32

HEADS = DECISIONS
