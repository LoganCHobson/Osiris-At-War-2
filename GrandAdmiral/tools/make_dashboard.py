"""Writes k8s/grafana-dashboard.yaml: the Grand Admiral dashboard as a ConfigMap the homelab's Grafana
picks up by itself (label grafana_dashboard: "1"). Edit here and re-run, not the YAML.

    python GrandAdmiral/tools/make_dashboard.py

Prometheus panels read the exporter (server/app/metrics.py) and kube-state-metrics; Loki panels read
the self-play farm's per-battle GASTAT log lines (Assets/Scripts/Dev/DifficultySim.cs) and per-game
GALSTAT/GALSELF lines (Assets/Scripts/Dev/GalacticSelfPlay.cs). Two dashboards: Grand Admiral (battles)
and Grand Admiral - Galactic.
"""

import json
import pathlib
import re

NS = "oawga-machine-learning"
PROM = {"type": "prometheus", "uid": "prometheus"}
LOKI = {"type": "loki", "uid": "loki"}
GASTAT = f'{{namespace="{NS}", container="selfplay"}} |= "GASTAT " | regexp `GASTAT (?P<stat>\\{{.*\\}})` | line_format "{{{{.stat}}}}" | json'
GALSTAT = f'{{namespace="{NS}", container="selfplay"}} |= "GALSTAT " | regexp `GALSTAT (?P<stat>\\{{.*\\}})` | line_format "{{{{.stat}}}}" | json'
GALSELF = f'{{namespace="{NS}", container="selfplay"}} |= "GALSELF "'

panels = []
_id = [0]


def _next():
    _id[0] += 1
    return _id[0]


_GA_SELECTOR = re.compile(r"\b(ga_[a-z_]+)(\{[^}]*\})?")


def one_series(expr, source=PROM):
    """Prometheus tags every exporter series with pod/instance, so each time the metrics pod is replaced
    a raw ga_* query starts a new line (and a duplicate legend entry). Every ga_* selector is wrapped to
    drop those labels; max, not sum, so two pods overlapping during a rollout don't double count."""
    if source is not PROM:
        return expr
    return _GA_SELECTOR.sub(lambda m: f"max without (pod, instance) ({m.group(0)})", expr)


def row(title, y):
    panels.append({"type": "row", "title": title, "id": _next(), "collapsed": False,
                   "gridPos": {"h": 1, "w": 24, "x": 0, "y": y}})


def stat(title, expr, x, y, w=4, h=4, unit="short", source=PROM, decimals=None, description="", alert_above=None,
         no_value=None):
    """A single number. Plain counts and versions are blue (no good or bad value); alert_above makes it
    green up to that value and red above it."""
    if alert_above is None:
        color = {"color": {"mode": "fixed", "fixedColor": "blue"}}
    else:
        color = {"color": {"mode": "thresholds"},
                 "thresholds": {"mode": "absolute", "steps": [{"color": "green", "value": None},
                                                              {"color": "red", "value": alert_above}]}}
    p = {"type": "stat", "title": title, "id": _next(), "datasource": source, "description": description,
         "gridPos": {"h": h, "w": w, "x": x, "y": y},
         "fieldConfig": {"defaults": {"unit": unit, **color, **({"decimals": decimals} if decimals is not None else {}),
                                      **({"noValue": no_value} if no_value is not None else {})},
                         "overrides": []},
         "options": {"reduceOptions": {"calcs": ["lastNotNull"], "fields": "", "values": False},
                     "colorMode": "value", "graphMode": "area", "textMode": "auto"},
         "targets": [{"refId": "A", "expr": one_series(expr, source), "datasource": source, **({"queryType": "range"} if source is LOKI else {})}]}
    panels.append(p)


def series(title, targets, x, y, w=12, h=8, unit="short", source=PROM, stack=False, description="", bars=False):
    p = {"type": "timeseries", "title": title, "id": _next(), "datasource": source, "description": description,
         "gridPos": {"h": h, "w": w, "x": x, "y": y},
         "fieldConfig": {"defaults": {"unit": unit, "custom": {
             "drawStyle": "bars" if bars else "line", "fillOpacity": 25 if stack or bars else 8, "lineWidth": 2,
             "stacking": {"mode": "normal" if stack else "none", "group": "A"}, "showPoints": "never"}}, "overrides": []},
         "options": {"legend": {"displayMode": "list", "placement": "bottom"}, "tooltip": {"mode": "multi"}},
         "targets": [{"refId": chr(65 + i), "expr": one_series(expr, source), "legendFormat": legend, "datasource": source,
                      **({"queryType": "range"} if source is LOKI else {})}
                     for i, (expr, legend) in enumerate(targets)]}
    panels.append(p)


def bars(title, expr, legend, x, y, w=6, h=8, unit="percentunit", description=""):
    panels.append({"type": "bargauge", "title": title, "id": _next(), "datasource": PROM, "description": description,
                   "gridPos": {"h": h, "w": w, "x": x, "y": y},
                   "fieldConfig": {"defaults": {"unit": unit, "min": 0, "max": 1}, "overrides": []},
                   "options": {"orientation": "horizontal", "displayMode": "gradient", "showUnfilled": True,
                               "reduceOptions": {"calcs": ["lastNotNull"], "fields": "", "values": False}},
                   "targets": [{"refId": "A", "expr": one_series(expr), "legendFormat": legend, "datasource": PROM, "instant": True}]})


# ---- overview ----
row("Overview", 0)
stat("Battles, last hour", 'sum(ga_battles_received{window="1h"})', 0, 1)
stat("Battles, last 24h", 'sum(ga_battles_received{window="24h"})', 4, 1)
stat("Battles stored", "sum(ga_battles)", 8, 1)
stat("Released model", 'ga_model_latest_version{status="released"}', 12, 1, decimals=0)
stat("Trial in self-play", 'ga_model_latest_version{status="trial"}', 16, 1, decimals=0, no_value="none",
     description="A candidate that passed the offline checks and is being played by self-play before release.")
stat("Self-play pods", f'kube_deployment_status_replicas_available{{namespace="{NS}", deployment="grand-admiral-selfplay"}}', 20, 1,
     decimals=0)

# ---- self-play farm (Loki) ----
row("Self-play farm", 5)
series("Battles finished per hour", [(f"sum(count_over_time({GASTAT} [1h]))", "battles / h")], 0, 6, w=8, source=LOKI)
series("Real time per battle", [(f"avg(avg_over_time({GASTAT} | unwrap wall_seconds [30m]))", "mean"),
                                (f"max(quantile_over_time(0.9, {GASTAT} | unwrap wall_seconds [30m]))", "p90")],
       8, 6, w=8, unit="s", source=LOKI, description="Wall-clock seconds per self-play battle (at -simSpeed 6).")
series("Battle length in game time", [(f"avg(avg_over_time({GASTAT} | unwrap game_seconds [30m]))", "mean")],
       16, 6, w=8, unit="s", source=LOKI)
series("Results (Grand Admiral as Avanti vs Admiral, equal cost)",
       [(f"sum by (result) (count_over_time({GASTAT} [1h]))", "{{result}}")], 0, 14, w=8, source=LOKI, stack=True, bars=True)
series("Fleet left at the end", [(f"avg(avg_over_time({GASTAT} | unwrap ga_left [1h]))", "Grand Admiral"),
                                 (f"avg(avg_over_time({GASTAT} | unwrap admiral_left [1h]))", "Admiral")],
       8, 14, w=8, unit="percentunit", source=LOKI)
series("Farm CPU and memory", [
    (f'sum(rate(container_cpu_usage_seconds_total{{namespace="{NS}", container="selfplay"}}[5m]))', "CPU cores"),
    (f'sum(container_memory_working_set_bytes{{namespace="{NS}", container="selfplay"}}) / 1e9', "memory GB")],
    16, 14, w=8)

# ---- learning ----
row("Learning", 22)
series("Self-play win rate per model", [
    ('(ga_arena{result="wins"} + ignoring(result) 0.5 * ga_arena{result="draws"}) / ignoring(result) ga_arena{result="games"}', "v{{version}}")],
    0, 23, w=8, unit="percentunit", description="What the trainer compares: wins + half the draws, per model version.")
series("Self-play games per model", [('ga_arena{result="games"}', "v{{version}}")], 8, 23, w=8)
series("Gate: estimated improvement (lower bound)", [('ga_gate{metric="improvement_lower"}', "lower bound"),
                                                     ('ga_gate{metric="improvement"}', "estimate")],
       16, 23, w=8, description="The newest candidate's offline estimate. Above 0 = passes that check.")
series("Gate: step size per decision (KL)", [("ga_gate_kl", "{{head}}")], 0, 31, w=8,
       description="How far the newest candidate moved each decision from the release. Limit 0.05.")
series("Models by status", [("ga_models", "{{status}}")], 8, 31, w=8, stack=True)
series("Battles by status", [("sum by (status) (ga_battles)", "{{status}}")], 16, 31, w=8, stack=True)

# ---- behaviour ----
row("How Grand Admiral fights (recent battles)", 39)
for i, head in enumerate(("stance", "formation", "escort", "maneuver")):
    bars(f"{head.capitalize()} orders", f'ga_recent_order_share{{head="{head}"}}', "{{action}}", i * 6, 40)
for i, head in enumerate(("tempo", "commit")):
    bars(f"{head.capitalize()} orders", f'ga_recent_order_share{{head="{head}"}}', "{{action}}", i * 6, 48)
series("Decisions per battle", [("ga_recent_decisions_per_battle", "{{source}}")], 12, 48, w=6)
series("Battle length, recent uploads", [('ga_recent_battle_duration_seconds{stat="mean"}', "{{source}} mean"),
                                         ('ga_recent_battle_duration_seconds{stat="p90"}', "{{source}} p90")],
       18, 48, w=6, unit="s")

# ---- players ----
row("Players", 56)
stat("Installs", 'sum(ga_installs{blocked="false"})', 0, 57)
stat("Blocked installs", 'sum(ga_installs{blocked="true"})', 4, 57, alert_above=1,
     description="Installs cut off for sending forged or broken battle records. Red once any are.")
series("Player battles received", [('ga_battles_received{source="player", window="24h"}', "last 24h")], 8, 57, w=8)
series("Player outcomes (recent)", [('ga_recent_outcomes{source="player"}', "{{outcome}}")], 16, 57, w=8, stack=True)

# ---- the cluster's hardware, while the farm runs ----
NODE = 'on(instance) group_left(nodename) node_uname_info'
row("Cluster hardware", 65)
temps = series("CPU package temperature", [(f'node_thermal_zone_temp{{type="x86_pkg_temp"}} * {NODE}', "{{nodename}}")],
               0, 66, w=12, unit="celsius",
               description="Each node's CPU package. Yellow from 75 C, red from 85 C (most mini PCs throttle near 95-100 C).")
series("NVMe drive temperature", [(f'max by (instance) (node_hwmon_temp_celsius{{chip=~"nvme.*"}}) * {NODE}', "{{nodename}}")],
       12, 66, w=6, unit="celsius", description="Hottest sensor on each node's NVMe drive. Most drives throttle around 70-80 C.")
series("CPU busy", [(f'(1 - avg by (instance) (rate(node_cpu_seconds_total{{mode="idle"}}[5m]))) * {NODE}', "{{nodename}}")],
       18, 66, w=6, unit="percentunit")
for p in panels[-3:-1]:
    p["fieldConfig"]["defaults"]["thresholds"] = {"mode": "absolute", "steps": [
        {"color": "green", "value": None}, {"color": "yellow", "value": 75}, {"color": "red", "value": 85}]}
    p["fieldConfig"]["defaults"]["custom"]["thresholdsStyle"] = {"mode": "line"}

def logs(title, expr, x, y, w=24, h=10, description=""):
    panels.append({"type": "logs", "title": title, "id": _next(), "datasource": LOKI, "description": description,
                   "gridPos": {"h": h, "w": w, "x": x, "y": y},
                   "options": {"showTime": True, "wrapLogMessage": True, "sortOrder": "Descending", "dedupStrategy": "none"},
                   "targets": [{"refId": "A", "expr": expr, "datasource": LOKI, "queryType": "range"}]})


def dashboard(uid, title, tags):
    return {"uid": uid, "title": title, "tags": tags, "timezone": "browser", "schemaVersion": 39, "version": 1,
            "refresh": "1m", "time": {"from": "now-24h", "to": "now"}, "panels": list(panels)}


battle = dashboard("grand-admiral", "Grand Admiral", ["osiris", "grand-admiral"])
battle_count = len(panels)
panels.clear()
_id[0] = 0

FARM = f'kube_deployment_status_replicas_available{{namespace="{NS}", deployment="grand-admiral-selfplay"}}'

# ---- galactic overview ----
row("Overview", 0)
stat("Segments, last hour", 'sum(ga_campaigns_received{window="1h"})', 0, 1,
     description="Campaign segments uploaded (200 s of galactic time each), teacher and network together.")
stat("Segments, last 24h", 'sum(ga_campaigns_received{window="24h"})', 4, 1)
stat("Teacher segments kept", 'sum(ga_campaigns{kind="teacher", status="accepted"})', 8, 1,
     description="Admiral's labelled decisions. The bootstrap network is distilled once there are 3000.")
stat("Network segments kept", 'sum(ga_campaigns{kind="network", status="accepted"})', 12, 1,
     description="Segments the galactic network played itself. Training beyond Admiral needs 500.")
stat("Galactic network", 'ga_galactic_gate{metric="version"}', 16, 1, decimals=0, no_value="not yet",
     description="Newest model version carrying a galactic network (bootstrap or trained).")
stat("Self-play pods", FARM, 20, 1, decimals=0)

# ---- galactic farm (Loki) ----
row("Galactic self-play farm", 5)
series("Games finished per hour", [(f"sum by (teacher) (count_over_time({GALSTAT} [1h]))", "teacher={{teacher}}")],
       0, 6, w=8, source=LOKI, stack=True, bars=True,
       description="teacher=true: every faction is Admiral and GA records Admiral's choices. false: the network plays.")
series("Real time per game", [(f"avg(avg_over_time({GALSTAT} | unwrap wall_seconds [30m]))", "mean"),
                              (f"max(quantile_over_time(0.9, {GALSTAT} | unwrap wall_seconds [30m]))", "p90")],
       8, 6, w=8, unit="s", source=LOKI, description="Wall-clock seconds per galactic game (at -galSpeed 20).")
series("Game length in galactic time", [(f"avg(avg_over_time({GALSTAT} | unwrap galactic_seconds [30m]))", "mean")],
       16, 6, w=8, unit="s", source=LOKI)
NETWORK_GAMES = GALSTAT + ' | teacher="false"'
series("Galaxy share at the end (network games)", [
    (f"avg(avg_over_time({NETWORK_GAMES} | unwrap ga_value_share [1h]))", "Grand Admiral"),
    (f"avg(avg_over_time({NETWORK_GAMES} | unwrap best_rival_share [1h]))", "best rival")],
    0, 14, w=8, unit="percentunit", source=LOKI,
    description="Share of the galaxy's planet value the network's factions hold when the game ends, against the strongest rival. "
                "Teacher games are left out: there every faction plays as Admiral.")
series("Results (network games)", [(f"sum by (result) (count_over_time({NETWORK_GAMES} [1h]))", "{{result}}")],
       8, 14, w=8, source=LOKI, stack=True, bars=True)
series("Fleet moves and captures per game", [
    (f"avg(avg_over_time({GALSTAT} | unwrap moves [1h]))", "fleet moves"),
    (f"avg(avg_over_time({GALSTAT} | unwrap captures [1h]))", "planets captured")],
    16, 14, w=8, source=LOKI)
series("Farm CPU and memory", [
    (f'sum(rate(container_cpu_usage_seconds_total{{namespace="{NS}", container="selfplay"}}[5m]))', "CPU cores"),
    (f'sum(container_memory_working_set_bytes{{namespace="{NS}", container="selfplay"}}) / 1e9', "memory GB")],
    0, 22, w=8)
series("Self-play pods", [(FARM, "available")], 8, 22, w=8)
series("Segments received per hour", [('ga_campaigns_received{window="1h"}', "{{kind}}")], 16, 22, w=8, stack=True)

# ---- copying Admiral ----
row("Copying Admiral (bootstrap)", 30)
series("Teacher data toward the bootstrap", [('sum(ga_campaigns{kind="teacher", status="accepted"})', "teacher segments"),
                                             ("vector(3000)", "needed")], 0, 31, w=8,
       description="The trainer distils the first galactic network once 3000 teacher segments are kept.")
bars("Agreement with Admiral (held out)", 'ga_galactic_agreement{split="holdout"}', "{{head}}", 8, 31, w=8,
     description="How often the distilled network makes Admiral's choice on segments it never trained on. Needs 90%.")
bars("Canaries", "ga_galactic_canary", "{{canary}}", 16, 31, w=8,
     description="Hand-made situations with an obvious answer: attack a weak neighbour, spare a crippled fleet. Needs 0.5.")

# ---- learning beyond Admiral ----
row("Learning beyond Admiral", 39)
series("Galactic self-play score per model", [
    ('(ga_galactic_arena{result="wins"} + ignoring(result) 0.5 * ga_galactic_arena{result="draws"}) / ignoring(result) ga_galactic_arena{result="games"}',
     "v{{version}}")], 0, 40, w=8, unit="percentunit",
    description="Wins + half the draws in galactic self-play, per model version. A trial must not be clearly worse than the release.")
series("Galactic games per model", [('ga_galactic_arena{result="games"}', "v{{version}}")], 8, 40, w=8)
series("Gate: estimated improvement", [('ga_galactic_gate{metric="improvement_lower"}', "lower bound"),
                                       ('ga_galactic_gate{metric="improvement"}', "estimate"),
                                       ('ga_galactic_gate{metric="improvement_upper"}', "upper bound")],
       16, 40, w=8, description="The newest galactic candidate's offline estimate on held-out segments. Above 0 = passes.")
series("Gate: step size per decision (KL)", [("ga_galactic_gate_kl", "{{head}}")], 0, 48, w=8,
       description="How far the newest candidate moved each decision (fleet, build, ground) from the release. Limit 0.05.")
series("Segments by status", [("ga_campaigns", "{{kind}} {{status}}")], 8, 48, w=8, stack=True)
series("Training pool", [('ga_galactic_gate{metric="pool"}', "segments"), ('ga_galactic_gate{metric="segments"}', "held out")],
       16, 48, w=8)

# ---- live games ----
row("Live games", 56)
logs("Galactic self-play progress", GALSELF, 0, 57,
     description="GALSELF lines: each farm pod's game clock and every faction's galaxy share.")

galactic = dashboard("grand-admiral-galactic", "Grand Admiral - Galactic", ["osiris", "grand-admiral", "galactic"])

out = pathlib.Path(__file__).resolve().parents[1] / "k8s" / "grafana-dashboard.yaml"


def block(name, board):
    body = json.dumps(board, indent=1)
    return f"  {name}: |\n" + "\n".join("    " + line for line in body.splitlines()) + "\n"


out.write_text(
    "# Generated by GrandAdmiral/tools/make_dashboard.py - edit that and re-run.\n"
    "apiVersion: v1\nkind: ConfigMap\nmetadata:\n  name: grand-admiral-dashboard\n"
    "  labels: { grafana_dashboard: \"1\" }\n  annotations: { grafana_folder: Osiris }\n"
    "data:\n" + block("grand-admiral.json", battle) + block("grand-admiral-galactic.json", galactic),
    encoding="utf-8", newline="\n")
print(f"wrote {out} ({battle_count} + {len(panels)} panels)")
