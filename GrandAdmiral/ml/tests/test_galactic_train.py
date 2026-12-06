import uuid

import numpy as np

from osiris_ml import galactic_policy, galactic_spec as gspec
from osiris_ml.campaign_records import CampaignRecord
from osiris_ml.galactic_dataset import build
from osiris_ml.galactic_model import GalacticNet
from osiris_ml.galactic_train import (DistillConfig, GGateConfig, GTrainConfig, canary_scores, distill, gate,
                                      holdout_segment, train)

ODDS = gspec.FLEET_FEATURES.index("log_odds")
OWNED = gspec.FLEET_FEATURES.index("target_owned")
SHORT = gspec.BUILD_FEATURES.index("role_shortfall")
G_ODDS = gspec.GROUND_FEATURES.index("log_odds")


def _fleet_candidates(rng, n):
    rows = np.zeros((n, gspec.WIDTHS["fleet"]))
    rows[0, 0] = 1.0
    for i in range(1, n):
        rows[i, rng.choice([2, 3, 4, 5])] = 1.0
        rows[i, ODDS] = rng.normal(0.0, 1.0)
        rows[i, OWNED] = float(rng.random() < 0.4)
        rows[i, gspec.FLEET_FEATURES.index("hops")] = rng.integers(1, 5) / 10.0
    return np.round(rows, 4)


def _build_candidates(rng, n):
    rows = np.zeros((n, gspec.WIDTHS["build"]))
    rows[0, 0] = 1.0
    for i in range(1, n):
        rows[i, 1] = 1.0
        rows[i, gspec.BUILD_FEATURES.index("role_line") + rng.integers(0, 6)] = 1.0
        rows[i, SHORT] = rng.normal(0.0, 0.3)
        rows[i, gspec.BUILD_FEATURES.index("cost_over_credits")] = rng.random()
    return np.round(rows, 4)


def _ground_candidates(rng, n):
    rows = np.zeros((n, gspec.WIDTHS["ground"]))
    rows[0, 0] = 1.0
    for i in range(1, n):
        rows[i, rng.integers(1, 7)] = 1.0
        rows[i, G_ODDS] = rng.normal(0.0, 1.0)
    return np.round(rows, 4)


def teacher_rule(name, rows):
    if name == "fleet":
        score = rows[:, ODDS] + 0.5 * rows[:, OWNED]
        score[0] = 0.25
        return int(np.argmax(score))
    if name == "build":
        score = rows[:, SHORT].copy()
        score[0] = 0.1
        return int(np.argmax(score))
    score = rows[:, G_ODDS].copy()
    score[0] = 0.3
    return int(np.argmax(score))


def _record(ticks, teacher, ret=0.0, model_version=0, temperature=1.0, exploration=0.0):
    start = 0.5
    end = float(np.clip(start + ret / 3.0, 0.0, 1.0))
    return CampaignRecord.model_validate({
        "schema": gspec.CAMPAIGN_RECORD_SCHEMA, "galactic_schema": gspec.GALACTIC_SCHEMA,
        "campaign_id": str(uuid.uuid4()), "model_version": model_version, "client_version": "0.2.0",
        "teacher": teacher, "opponent": "ai", "game_time": 0.0, "duration": 200.0,
        "start_value_share": start, "end_value_share": end, "start_power_share": 0.5, "end_power_share": 0.5,
        "outcome": "ongoing", "temperature": temperature, "exploration": exploration, "ticks": ticks})


def teacher_records(n, seed=0):
    rng = np.random.default_rng(seed)
    out = []
    for _ in range(n):
        ticks = []
        for t in range(5):
            x = np.round(np.clip(rng.normal(0.0, 0.5, gspec.N_FEATURES), -3, 3), 4)
            tick = {"t": float(t * 10), "x": x.tolist(), "f": [], "b": []}
            for _ in range(rng.integers(1, 4)):
                rows = _fleet_candidates(rng, rng.integers(3, 8))
                tick["f"].append({"c": rows.tolist(), "a": teacher_rule("fleet", rows), "p": 1.0})
            rows = _build_candidates(rng, rng.integers(3, 10))
            tick["b"].append({"c": rows.tolist(), "a": teacher_rule("build", rows), "p": 1.0})
            if rng.random() < 0.5:
                rows = _ground_candidates(rng, rng.integers(2, 8))
                tick["g"] = [{"c": rows.tolist(), "a": teacher_rule("ground", rows), "p": 1.0}]
            ticks.append(tick)
        out.append(_record(ticks, True))
    return out


def _split(records, share=0.2):
    train_r = [r for r in records if not holdout_segment(r.campaign_id, share)]
    held_r = [r for r in records if holdout_segment(r.campaign_id, share)]
    return build(train_r), build(held_r)


def test_distillation_copies_the_teacher():
    ds, held = _split(teacher_records(700))
    net, report = distill(ds, held, DistillConfig(steps=400, seed=1))
    assert report.passed, report.reasons
    assert all(v >= 0.9 for v in report.metrics["holdout_agreement"].values())


def toy_reward(rows, a):
    return float(rows[a, ODDS]) if rows[a, 0] == 0 else 0.0


def played_records(net, n, seed, temperature=1.0, exploration=0.2):
    rng = np.random.default_rng(seed)
    out = []
    for _ in range(n):
        ticks = []
        total = 0.0
        for t in range(4):
            x = np.round(np.clip(rng.normal(0.0, 0.5, gspec.N_FEATURES), -3, 3), 4)
            tick = {"t": float(t * 10), "x": x.tolist(), "f": [], "b": []}
            for _ in range(2):
                rows = _fleet_candidates(rng, 5)
                p = galactic_policy.decide(net, x, "fleet", rows, temperature, exploration)
                a = int(rng.choice(len(p), p=p))
                total += toy_reward(rows, a)
                tick["f"].append({"c": rows.tolist(), "a": a, "p": float(p[a])})
            ticks.append(tick)
        ret = float(np.clip(total / 8.0, -1.5, 1.5))
        out.append(_record(ticks, False, ret, model_version=1, temperature=temperature, exploration=exploration))
    return out


def expected_reward(net, seed=99, n=400):
    rng = np.random.default_rng(seed)
    total = 0.0
    for _ in range(n):
        x = np.round(np.clip(rng.normal(0.0, 0.5, gspec.N_FEATURES), -3, 3), 4)
        rows = _fleet_candidates(rng, 5)
        p = galactic_policy.decide(net, x, "fleet", rows, 1.0, 0.0)
        total += sum(p[i] * toy_reward(rows, i) for i in range(len(p)))
    return total / n


def test_ppo_improves_on_toy_campaigns_and_gate_tells_better_from_worse():
    base = GalacticNet(seed=5)
    records = played_records(base, 600, seed=2)
    ds, held = _split(records, 0.3)
    better, info = train(base, ds, GTrainConfig(steps=200, max_kl=0.2, min_head_rows=50))
    assert info["steps"] > 0
    assert expected_reward(better) > expected_reward(base) + 0.02

    worse_ds, _ = _split(played_records(base, 600, seed=2), 0.3)
    worse_ds.returns = -worse_ds.returns
    worse, _ = train(base, worse_ds, GTrainConfig(steps=200, max_kl=0.2, min_head_rows=50))
    assert expected_reward(worse) < expected_reward(base)

    cfg = GGateConfig(min_segments=50, max_kl=0.5)
    good_report = gate(base, better, held, cfg, min_canary=0.0)
    bad_report = gate(base, worse, held, cfg, min_canary=0.0)
    assert good_report.metrics["improvement"] > 0
    assert not bad_report.passed
    assert bad_report.metrics["improvement"] < good_report.metrics["improvement"]


def test_kl_early_stop_keeps_the_step_small():
    base = GalacticNet(seed=7)
    ds, _ = _split(played_records(base, 300, seed=3), 0.2)
    _, info = train(base, ds, GTrainConfig(steps=400, learning_rate=2e-2, max_kl=0.01, kl_check_every=5, min_head_rows=10))
    assert info["stopped"] == "kl"
    assert all(v <= 0.01 for v in info["kl"].values())


def test_canaries_report_probabilities():
    scores = canary_scores(GalacticNet(seed=1))
    assert set(scores) == {"press_weak_neighbour", "spare_crippled_fleet"}
    assert all(0.0 <= v <= 1.0 for v in scores.values())
