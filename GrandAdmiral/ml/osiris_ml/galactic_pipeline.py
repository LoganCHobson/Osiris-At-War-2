import dataclasses
import datetime as dt
import logging
from dataclasses import dataclass, field

import numpy as np
from sqlalchemy import and_, delete, select, update

from . import galactic_train, storage
from .campaign_records import CampaignRecord
from .galactic_dataset import build, deep_check

log = logging.getLogger("grand-admiral.galactic")

POOL_BATCH = 50


@dataclass
class GalacticConfig:
    window_days: int = 30
    max_pool: int = 20000
    holdout_share: float = 0.2
    min_segments: int = 500
    min_teacher_segments: int = 3000
    selfplay_exploration: float = 0.2
    arena_min_games: int = 100
    arena_max_games: int = 600
    arena_z: float = 1.2816
    training: galactic_train.GTrainConfig = field(default_factory=galactic_train.GTrainConfig)
    gating: galactic_train.GGateConfig = field(default_factory=galactic_train.GGateConfig)
    distilling: galactic_train.DistillConfig = field(default_factory=galactic_train.DistillConfig)


def check_new_campaigns(conn, models, selfplay_installs, cfg: GalacticConfig, batch=2000):
    c = storage.campaigns.c
    accepted = rejected = 0
    while True:
        rows = conn.execute(select(c.id, c.payload, c.install_id).where(c.status == "new").order_by(c.id).limit(batch)).all()
        if not rows:
            break
        for row_id, payload, install_id in rows:
            trusted = install_id in selfplay_installs
            try:
                record = CampaignRecord.model_validate_json(payload)
            except ValueError as exc:
                reason = f"schema: {str(exc)[:200]}"
            else:
                if record.teacher:
                    reason = None if trusted else "teacher record from an untrusted install"
                else:
                    reason = deep_check(record, models, extra_exploration=(cfg.selfplay_exploration,) if trusted else ())
            conn.execute(update(storage.campaigns).where(c.id == row_id)
                         .values(status="rejected" if reason else "accepted", reason=reason))
            if reason:
                rejected += 1
            else:
                accepted += 1
    return accepted, rejected


def campaign_pool(conn, cfg: GalacticConfig, teacher=False, version=None):
    c = storage.campaigns.c
    since = storage.now() - dt.timedelta(days=cfg.window_days)
    played = c.model_version == version if version is not None else True
    rows = conn.execute(
        select(c.payload, c.install_id)
        .where(and_(c.status == "accepted", c.teacher.is_(teacher), c.received_at >= since, played))
        .order_by(c.id.desc()).limit(cfg.max_pool)
        .execution_options(stream_results=True, yield_per=POOL_BATCH))
    records, installs = [], []
    for payload, install in rows:
        records.append(CampaignRecord.model_validate_json(payload))
        installs.append(install)
    records.reverse()
    installs.reverse()
    return records, installs


def split(records, weights, share):
    held = np.array([galactic_train.holdout_segment(r.campaign_id, share) for r in records], dtype=bool)
    weights = np.asarray(weights, dtype=np.float64)
    train_r = [r for r, h in zip(records, held) if not h]
    hold_r = [r for r, h in zip(records, held) if h]
    return build(train_r, weights[~held]), build(hold_r, weights[held])


def campaign_weights(installs, selfplay_installs, max_per_install=200):
    counts = {}
    for i in installs:
        counts[i] = counts.get(i, 0) + 1
    out = np.ones(len(installs))
    for k, i in enumerate(installs):
        if i not in selfplay_installs and counts[i] > max_per_install:
            out[k] = max_per_install / counts[i]
    return out


def improve(conn, current, selfplay_installs, cfg: GalacticConfig, version=None):
    if current.galactic is None:
        return None, {"result": "no galactic network yet (run distill-galactic)"}
    records, installs = campaign_pool(conn, cfg, teacher=False, version=version)
    if len(records) < cfg.min_segments:
        return None, {"result": f"waiting for campaign data ({len(records)}/{cfg.min_segments})", "pool": len(records)}
    train_ds, hold_ds = split(records, campaign_weights(installs, selfplay_installs), cfg.holdout_share)
    net, info = galactic_train.train(current.galactic, train_ds, cfg.training)
    report = galactic_train.gate(current.galactic, net, hold_ds, cfg.gating)
    summary = {"pool": len(records), "training": info, "gate": report.to_dict()}
    if not report.passed:
        summary["result"] = "galactic candidate rejected: " + "; ".join(report.reasons)
        return None, summary
    summary["result"] = "galactic candidate passed"
    return net, summary


def bootstrap_net(conn, cfg: GalacticConfig):
    records, _ = campaign_pool(conn, cfg, teacher=True)
    if len(records) < cfg.min_teacher_segments:
        return None, {"result": f"waiting for teacher data ({len(records)}/{cfg.min_teacher_segments})", "pool": len(records)}
    train_ds, hold_ds = split(records, np.ones(len(records)), cfg.holdout_share)
    net, report = galactic_train.distill(train_ds, hold_ds, cfg.distilling)
    canary = galactic_train.canary_scores(net)
    report.metrics["canary"] = canary
    bad = {k: v for k, v in canary.items() if v < 0.5}
    if bad:
        report.reasons.append(f"failed galactic canaries: {bad}")
        report.passed = False
    summary = {"pool": len(records), "distill": report.to_dict()}
    summary["result"] = "bootstrap network ready" if report.passed else "bootstrap rejected: " + "; ".join(report.reasons)
    return (net if report.passed else None), summary


def galactic_changed(old, new):
    if (old.galactic is None) != (new.galactic is None):
        return True
    if old.galactic is None:
        return False
    return any(not np.array_equal(a, b) for a, b in zip(old.galactic.params(), new.galactic.params())) \
        or not np.array_equal(old.galactic.in_mean, new.galactic.in_mean)


def battle_changed(old, new):
    return any(not np.array_equal(getattr(old, n), getattr(new, n)) for n in ("in_mean", "in_std", "w1", "b1", "w2", "b2")) \
        or old.knobs != new.knobs


def arena_verdict(trial_games, trial_score, release_games, release_score, cfg: GalacticConfig):
    if min(trial_games, release_games) < cfg.arena_min_games:
        return None
    se = np.sqrt(max(trial_score * (1 - trial_score), 0.01) / trial_games
                 + max(release_score * (1 - release_score), 0.01) / release_games)
    diff = trial_score - release_score
    if diff + cfg.arena_z * se < 0:
        return "fail"
    if diff - cfg.arena_z * se > 0 or min(trial_games, release_games) >= cfg.arena_max_games:
        return "promote"
    return None


REJECTED_GRACE = dt.timedelta(hours=1)


def retention(conn, days, keep_per_pool=None):
    c = storage.campaigns.c
    now = storage.now()
    conn.execute(delete(storage.campaigns).where(c.received_at < now - dt.timedelta(days=days)))
    conn.execute(delete(storage.campaigns).where(and_(c.status == "rejected", c.received_at < now - REJECTED_GRACE)))
    if not keep_per_pool:
        return
    for teacher in (True, False):
        pool = and_(c.status == "accepted", c.teacher.is_(teacher))
        oldest_kept = conn.execute(select(c.id).where(pool).order_by(c.id.desc()).offset(keep_per_pool - 1).limit(1)).scalar()
        if oldest_kept is not None:
            conn.execute(delete(storage.campaigns).where(and_(pool, c.id < oldest_kept)))
