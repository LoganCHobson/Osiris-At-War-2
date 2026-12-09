"""One training round, as the nightly trainer CronJob runs it.

    1. Load every released model, checking each bundle's signature (the DB is not trusted either).
    2. Deep-check new uploads against the model version they claim; accept or reject each one.
       Installs whose uploads keep failing are blocked, and the API stops taking their data.
    3. Build the training pool (recent accepted battles from games at or above the balance floor),
       split train / held-out by battle id.
    4. Weight records so no install or network dominates; self-play installs are trusted.
    5. Train a candidate one conservative step on from the current release.
    6. Gate it (gate.py). Fail: keep it, with the report, for a human to read. Pass: sign and release
       it, or (require_arena) sign it as a *trial*: self-play plays trials, and a later round promotes
       the trial once it wins at least as often against Admiral as the release does, or fails it.
    7. Delete battle data older than the retention window.
"""

import dataclasses
import datetime as dt
import hashlib
import json
import logging
import re
from dataclasses import dataclass, field

import numpy as np
from sqlalchemy import and_, case, delete, func, select, update

from . import bundle, dataset, galactic_pipeline, gate, spec, storage, train
from .model import Model
from .records import BattleRecord

log = logging.getLogger("grand-admiral.trainer")

POOL_BATCH = 50  # training-pool payloads held at once while reading them


@dataclass
class RoundConfig:
    window_days: int = 30
    max_pool: int = 60000
    holdout_share: float = 0.2
    retention_days: int = 3
    # Rebalance guard: battles from game versions below this are never trained on (or gated against).
    # Raise it to the new game version whenever a release changes ship stats or combat rules.
    min_client_version: str = ""
    max_install_share: float = 0.02
    max_per_install: int = 40
    block_after: int = 10              # judge an install once it has this many checked uploads...
    block_reject_share: float = 0.5    # ...and block it if at least this share were rejected
    selfplay_installs: tuple = ()
    selfplay_exploration: float = 0.2
    min_arena_games: int = 40
    # Head to head (the default from the CLI): train only on battles the current release played (fresh,
    # on-policy games, not an archive of older models with 20% random moves), and judge a trial by a
    # match against the release played over the same period on the same game build - self-play plays
    # them 50/50 while a trial is pending. Released only if it wins clearly more often.
    head_to_head: bool = False
    min_fresh_battles: int = 3000       # the release's own battles needed before training from it
    h2h_min_games: int = 1500           # arena games each, trial and release, before judging...
    h2h_max_games: int = 4000           # ...and after this many each, a trial that hasn't shown it is better fails
    h2h_z: float = 1.2816               # one-sided 90%: the trial's lead must clear zero at this confidence
    training: train.TrainConfig = field(default_factory=train.TrainConfig)
    gating: gate.GateConfig = field(default_factory=gate.GateConfig)
    galactic: galactic_pipeline.GalacticConfig = field(default_factory=galactic_pipeline.GalacticConfig)
    train_battle: bool = True


def _holdout(battle_id, share):
    digest = hashlib.sha256(battle_id.encode()).digest()
    return digest[0] / 256.0 < share


# Every signed model anyone may have played: players run releases (and once ran revoked ones), self-play
# also runs trials and the trials that failed. Their battle records are all honest data.
PLAYED = ("released", "revoked", "trial", "failed")


def load_released(conn, public_keys, statuses=PLAYED):
    """Every signed model some game may have played, by version (the DB is not trusted: each is verified)."""
    models = {}
    rows = conn.execute(select(storage.models.c.version, storage.models.c.bundle)
                        .where(storage.models.c.status.in_(statuses))).all()
    for version, data in rows:
        model_bytes = bundle.verify(bytes(data), public_keys)  # Raises if anyone tampered with the DB.
        model = Model.from_bytes(model_bytes)
        if model.version != version:
            raise bundle.BundleError(f"model row {version} holds version {model.version}")
        models[version] = model
    return models


def check_new(conn, models, cfg: RoundConfig, batch=5000):
    """Deep-check every 'new' upload. Returns (accepted, rejected) counts."""
    accepted = rejected = 0
    while True:
        rows = conn.execute(select(storage.battles.c.id, storage.battles.c.payload, storage.battles.c.install_id)
                            .where(storage.battles.c.status == "new").order_by(storage.battles.c.id).limit(batch)).all()
        if not rows:
            break
        for row_id, payload, install_id in rows:
            reason = None
            try:
                record = BattleRecord.model_validate_json(payload)
            except ValueError as exc:
                reason = f"schema: {str(exc)[:200]}"
            else:
                trusted = install_id in cfg.selfplay_installs
                reason = dataset.deep_check(record, models,
                                            extra_exploration=(cfg.selfplay_exploration,) if trusted else ())
            conn.execute(update(storage.battles).where(storage.battles.c.id == row_id)
                         .values(status="rejected" if reason else "accepted", reason=reason))
            if reason:
                rejected += 1
            else:
                accepted += 1
    block_bad_installs(conn, cfg)
    return accepted, rejected


def block_bad_installs(conn, cfg: RoundConfig):
    b = storage.battles.c
    counts = conn.execute(
        select(b.install_id, func.count(), func.sum(case((b.status == "rejected", 1), else_=0)))
        .where(b.status != "new").group_by(b.install_id)).all()
    blocked = []
    for install_id, total, bad in counts:
        if install_id in cfg.selfplay_installs:
            continue
        if total >= cfg.block_after and (bad or 0) / total >= cfg.block_reject_share:
            conn.execute(update(storage.installs).where(and_(storage.installs.c.id == install_id,
                                                             storage.installs.c.blocked.is_(False)))
                         .values(blocked=True, blocked_reason=f"{bad}/{total} uploads failed checks"))
            blocked.append(install_id)
    if blocked:
        log.warning("blocked %d installs", len(blocked))
    return blocked


def training_pool(conn, cfg: RoundConfig, version=None):
    """version: only battles that model played (head to head: the current release's own games)."""
    b = storage.battles.c
    since = storage.now() - dt.timedelta(days=cfg.window_days)
    played = b.model_version == version if version is not None else True
    # Streamed, and each record turned into arrays as it arrives: holding every payload and parsed
    # record at once ran the trainer out of its 3Gi at 3,500 battles.
    # Options on the statement, not the connection: Connection.execution_options() would make every
    # later statement on it (retention's DELETE) a server-side cursor too, which Postgres rejects.
    rows = conn.execute(
        select(b.payload, b.install_id, b.network)
        .where(and_(b.status == "accepted", b.received_at >= since, played))
        .order_by(b.id.desc()).limit(cfg.max_pool)
        .execution_options(stream_results=True, yield_per=POOL_BATCH))
    battles, installs_, networks = [], [], []
    floor = version_key(cfg.min_client_version) if cfg.min_client_version else None
    stale = 0
    for payload, install, network in rows:
        record = BattleRecord.model_validate_json(payload)
        if floor is not None and version_key(record.client_version) < floor:
            stale += 1  # Fought under an older balance: what worked then may not work now.
            continue
        battles.append(dataset.compact(record))
        installs_.append(install)
        networks.append(network)
    if stale:
        log.info("skipped %d battles from game versions below %s", stale, cfg.min_client_version)
    battles.reverse(); installs_.reverse(); networks.reverse()  # Oldest first, as before.
    return battles, installs_, networks


def version_key(version):
    """Orders game versions numerically: 0.10.0 > 0.9.2 > 0.9. A non-numeric piece (a suffix like
    '-beta') counts as 0, and a version that doesn't start with a number ('toy-1') sorts below every
    real version, so odd versions never sneak above the floor."""
    if not version[:1].isdigit():
        return (-1,)
    parts = []
    for piece in re.split(r"[.\-+]", version):
        parts.append(int(piece) if piece.isdigit() else 0)
    while len(parts) > 1 and parts[-1] == 0:
        parts.pop()
    return tuple(parts)


def weigh(installs_, networks, cfg: RoundConfig):
    """Per-record weights: the stricter of the per-install and per-network caps. Self-play data
    is trusted ground truth and gets full weight."""
    by_install = dataset.contribution_weights(installs_, cfg.max_install_share, cfg.max_per_install)
    by_network = dataset.contribution_weights(networks, cfg.max_install_share * 2, cfg.max_per_install * 3)
    weights = np.minimum(by_install, by_network)
    trusted = np.array([i in cfg.selfplay_installs for i in installs_], dtype=bool)
    weights[trusted] = 1.0
    return weights


def current_versions(conn):
    return [v for (v,) in conn.execute(select(storage.models.c.version).where(storage.models.c.status == "released"))]


def arena_for(conn, version, opponent="admiral"):
    a = storage.arena.c
    row = conn.execute(select(func.sum(a.games), func.sum(a.wins), func.sum(a.draws))
                       .where(and_(a.version == version, a.opponent == opponent))).one()
    games, wins, draws = row
    if not games:
        return None
    return (wins + 0.5 * (draws or 0)) / games


def arena_games(conn, version, opponent="admiral"):
    a = storage.arena.c
    return conn.execute(select(func.sum(a.games)).where(and_(a.version == version, a.opponent == opponent))).scalar() or 0


def arena_since(conn, version, since, opponent="admiral"):
    """(games, score) against Admiral from `since` on; a draw counts half."""
    a = storage.arena.c
    games, wins, draws = conn.execute(select(func.sum(a.games), func.sum(a.wins), func.sum(a.draws))
                                      .where(and_(a.version == version, a.opponent == opponent,
                                                  a.received_at >= since))).one()
    if not games:
        return 0, None
    return int(games), (wins + 0.5 * (draws or 0)) / games


def head_to_head(trial_games, trial_score, release_games, release_score, cfg: RoundConfig):
    """'promote', 'fail' or None (keep playing). The trial must beat the release: the lower end of a
    one-sided interval on the difference in win rate has to clear zero."""
    if min(trial_games, release_games) < cfg.h2h_min_games:
        return None
    diff = trial_score - release_score
    se = np.sqrt(max(trial_score * (1 - trial_score), 0.01) / trial_games
                 + max(release_score * (1 - release_score), 0.01) / release_games)
    if diff - cfg.h2h_z * se > 0:
        return "promote"
    if diff + cfg.h2h_z * se < 0 or min(trial_games, release_games) >= cfg.h2h_max_games:
        return "fail"
    return None


def _galactic_verdict(conn, current, trial_model, trial, started, cfg: RoundConfig):
    if trial_model is None or not galactic_pipeline.galactic_changed(current, trial_model):
        return "promote", ""
    tg, ts = arena_since(conn, trial, started, "galactic")
    rg, rs = arena_since(conn, current.version, started, "galactic")
    verdict = galactic_pipeline.arena_verdict(tg, ts or 0.0, rg, rs or 0.0, cfg.galactic)
    return verdict, f"; galactic v{trial} {ts or 0:.3f} over {tg} vs {rs or 0:.3f} over {rg}"


def _combine(battle, galactic):
    if "fail" in (battle, galactic):
        return "fail"
    if battle is None or galactic is None:
        return None
    return "promote"


def _judge_battle(current, trial_model):
    return trial_model is None or galactic_pipeline.battle_changed(current, trial_model)         or not galactic_pipeline.galactic_changed(current, trial_model)


def _resolve_head_to_head(conn, current, trial, cfg: RoundConfig, trial_model=None):
    m = storage.models.c
    started = conn.execute(select(m.created_at).where(m.version == trial)).scalar()
    tg, ts = arena_since(conn, trial, started)
    rg, rs = arena_since(conn, current.version, started)
    battle = head_to_head(tg, ts or 0.0, rg, rs or 0.0, cfg) if _judge_battle(current, trial_model) else "promote"
    galactic, galactic_match = _galactic_verdict(conn, current, trial_model, trial, started, cfg)
    verdict = _combine(battle, galactic)
    match = f"v{trial} {ts or 0:.3f} over {tg} games vs v{current.version} {rs or 0:.3f} over {rg}{galactic_match}"
    if verdict is None:
        return True, f"trial {match}: still playing (need {cfg.h2h_min_games} each and a clear result)"
    conn.execute(update(storage.models).where(m.version == trial)
                 .values(status="released" if verdict == "promote" else "failed"))
    return False, f"{'promoted' if verdict == 'promote' else 'failed'} trial {match}"


def resolve_trial(conn, current, cfg: RoundConfig, models=None):
    """The pending trial's fate. Returns (still pending: bool, what happened) once self-play has played
    it enough: promoted to released if it wins at least as often against Admiral as the current
    release (within the arena tolerance), failed otherwise."""
    m = storage.models.c
    trial = conn.execute(select(m.version).where(m.status == "trial").order_by(m.version.desc()).limit(1)).scalar()
    if trial is None:
        return False, None
    trial_model = (models or {}).get(trial)
    if cfg.head_to_head:
        return _resolve_head_to_head(conn, current, trial, cfg, trial_model)
    battle_only = _judge_battle(current, trial_model)
    games = arena_games(conn, trial)
    if battle_only and games < cfg.min_arena_games:
        return True, f"trial v{trial} awaiting self-play ({games}/{cfg.min_arena_games} games)"
    if trial_model is not None and galactic_pipeline.galactic_changed(current, trial_model):
        g_games = arena_games(conn, trial, "galactic")
        if g_games < cfg.galactic.arena_min_games:
            return True, f"trial v{trial} awaiting galactic self-play ({g_games}/{cfg.galactic.arena_min_games} games)"
        g_trial, g_current = arena_for(conn, trial, "galactic"), arena_for(conn, current.version, "galactic")
        if g_current is not None and g_trial < g_current - cfg.gating.arena_tolerance:
            conn.execute(update(storage.models).where(m.version == trial).values(status="failed"))
            return False, f"failed trial v{trial} (galactic self-play {g_trial:.2f} vs v{current.version} {g_current:.2f})"
        if not battle_only:
            conn.execute(update(storage.models).where(m.version == trial).values(status="released"))
            return False, f"promoted trial v{trial} (galactic self-play {g_trial:.2f})"
    trial_score, current_score = arena_for(conn, trial), arena_for(conn, current.version)
    if current_score is None or trial_score >= current_score - cfg.gating.arena_tolerance:
        conn.execute(update(storage.models).where(m.version == trial).values(status="released"))
        return False, f"promoted trial v{trial} (self-play {trial_score:.2f} vs v{current.version} {current_score if current_score is not None else 'n/a'})"
    conn.execute(update(storage.models).where(m.version == trial).values(status="failed"))
    return False, f"failed trial v{trial} (self-play {trial_score:.2f} vs v{current.version} {current_score:.2f})"


def publish(conn, model, status, report, private_key=None, key_id=None):
    data = model.to_bytes()
    signed = bundle.sign(data, private_key, key_id) if private_key is not None else data
    conn.execute(storage.models.insert().values(
        version=model.version, created_at=storage.now(), status=status, bundle=signed,
        sha256=hashlib.sha256(signed).hexdigest(), report=json.dumps(report)))


def revert_if_regressed(conn, models, private_key, key_id, cfg: RoundConfig):
    """Self-play safety net. If the newest release wins fewer Unity AI-vs-AI battles against
    Admiral than the release before it, re-release the previous weights under a new version
    number (clients never accept an older version, so a rollback has to move forward)."""
    if cfg.head_to_head:
        return None  # Every release already beat its predecessor head to head, on the same build.
    released = sorted(current_versions(conn))
    if len(released) < 2:
        return None
    latest, previous = released[-1], released[-2]
    a = storage.arena.c
    games = conn.execute(select(func.sum(a.games)).where(a.version == latest)).scalar() or 0
    if games < cfg.min_arena_games:
        return None
    now_score, before = arena_for(conn, latest), arena_for(conn, previous)
    if before is None or now_score >= before - cfg.gating.arena_tolerance:
        return None
    restored = models[previous].copy()
    restored.version = (conn.execute(select(func.max(storage.models.c.version))).scalar() or latest) + 1
    conn.execute(update(storage.models).where(storage.models.c.version == latest).values(status="revoked"))
    publish(conn, restored, "released", {"reverted_from": latest, "restores": previous,
                                         "arena": {"latest": now_score, "previous": before}}, private_key, key_id)
    models[restored.version] = restored
    log.warning("v%d lost ground in self-play (%.2f vs %.2f): released v%d = v%d", latest, now_score, before,
                restored.version, previous)
    return restored.version


def run_round(engine, private_key, key_id, public_keys, cfg: RoundConfig = RoundConfig()):
    """Returns a summary dict (also logged)."""
    summary = {}
    with engine.begin() as conn:
        models = load_released(conn, public_keys)
        if not models:
            raise RuntimeError("no released model: run `osiris-ml bootstrap` first")
        reverted = revert_if_regressed(conn, models, private_key, key_id, cfg)
        if reverted:
            summary["reverted"] = reverted
        current = models[max(current_versions(conn))]
        summary["accepted"], summary["rejected"] = check_new(conn, models, cfg)
        summary["campaigns_accepted"], summary["campaigns_rejected"] = galactic_pipeline.check_new_campaigns(
            conn, models, cfg.selfplay_installs, cfg.galactic)
        pending, trial = resolve_trial(conn, current, cfg, models)
        if trial:
            summary["trial"] = trial
        current = models[max(current_versions(conn))]  # A promoted trial is now the release to train from.
        summary["current"] = current.version

    if pending:
        summary["result"] = "waiting for self-play"
        log.info("round: %s", summary)
        with engine.begin() as conn:
            _retention(conn, cfg)
        return summary
    if not cfg.train_battle:
        summary["result"] = "galactic only"
        with engine.begin() as conn:
            _galactic_only(conn, current, models, summary, cfg, private_key, key_id)
            _retention(conn, cfg)
        log.info("round: %s", summary)
        return summary
    if cfg.head_to_head:
        with engine.connect() as conn:
            fresh = conn.execute(select(func.count()).select_from(storage.battles).where(and_(
                storage.battles.c.status == "accepted", storage.battles.c.model_version == current.version))).scalar()
        summary["fresh_battles"] = int(fresh)
        if fresh < cfg.min_fresh_battles:
            summary["result"] = f"waiting for fresh games on v{current.version} ({fresh}/{cfg.min_fresh_battles})"
            with engine.begin() as conn:
                _galactic_only(conn, current, models, summary, cfg, private_key, key_id)
                _retention(conn, cfg)
            log.info("round: %s", summary)
            return summary
    elif cfg.gating.require_arena and arena_games_for(engine, current.version) < cfg.min_arena_games:
        # A trial is judged against the release's own self-play record, so that has to exist first.
        summary["result"] = f"waiting for self-play on v{current.version}"
        log.info("round: %s", summary)
        with engine.begin() as conn:
            _retention(conn, cfg)
        return summary

    with engine.begin() as conn:
        records, install_ids, networks = training_pool(conn, cfg, current.version if cfg.head_to_head else None)
        weights = weigh(install_ids, networks, cfg)
        held = np.array([_holdout(r.battle_id, cfg.holdout_share) for r in records], dtype=bool)
        train_records = [r for r, h in zip(records, held) if not h]
        hold_records = [r for r, h in zip(records, held) if h]
        summary["pool"] = len(records)
        summary["installs"] = len(set(i for i in install_ids if i not in cfg.selfplay_installs))  # players
        summary["selfplay_battles"] = sum(1 for i in install_ids if i in cfg.selfplay_installs)

        if len(train_records) < cfg.gating.min_battles * (1 - cfg.holdout_share):
            summary["result"] = "waiting for data"
            _galactic_only(conn, current, models, summary, cfg, private_key, key_id)
            log.info("round: %s", summary)
            _retention(conn, cfg)
            return summary

        # Each battle's arrays are dropped as they're merged, so the pool is held once, not twice.
        train_ds = dataset.merge(train_records, weights[~held], consume=True)
        hold_ds = dataset.merge(hold_records, weights[held], consume=True)
        del records, train_records, hold_records
        candidate = train.train(current, train_ds, cfg.training)
        del train_ds
        galactic_net, summary["galactic"] = galactic_pipeline.improve(
            conn, current, cfg.selfplay_installs, cfg.galactic, current.version if cfg.head_to_head else None)
        if galactic_net is not None:
            candidate.galactic = galactic_net
        candidate = candidate.rounded()
        candidate.version = max(models) + 1
        latest = conn.execute(select(func.max(storage.models.c.version))).scalar() or 0
        candidate.version = max(candidate.version, latest + 1)

        offline = dataclasses.replace(cfg.gating, require_arena=False)  # Self-play judges trials later.
        if cfg.head_to_head:
            # The match decides; offline, only refuse a candidate that is clearly worse (or unsafe).
            offline = dataclasses.replace(offline, require_gain=False)
        report = gate.evaluate(current, candidate, hold_ds,
                               installs=summary["installs"], cfg=offline,
                               trusted_battles=summary["selfplay_battles"])
        summary["gate"] = report.to_dict()
        if report.passed and cfg.gating.require_arena:
            publish(conn, candidate, "trial", report.to_dict(), private_key, key_id)
            summary["result"] = f"trial v{candidate.version} sent to self-play"
        elif report.passed:
            publish(conn, candidate, "released", report.to_dict(), private_key, key_id)
            summary["result"] = f"released v{candidate.version}"
        else:
            publish(conn, candidate, "rejected", report.to_dict())  # Unsigned: can never be served.
            summary["result"] = "candidate rejected: " + "; ".join(report.reasons)
            if galactic_net is not None:
                _publish_galactic(conn, current, galactic_net, summary, cfg, private_key, key_id)
        _retention(conn, cfg)
    log.info("round: %s", summary)
    return summary


def arena_games_for(engine, version):
    with engine.connect() as conn:
        return arena_games(conn, version)


def _publish_galactic(conn, current, net, summary, cfg: RoundConfig, private_key, key_id):
    candidate = current.copy()
    candidate.galactic = net
    candidate = candidate.rounded()
    latest = conn.execute(select(func.max(storage.models.c.version))).scalar() or 0
    candidate.version = latest + 1
    report = {"galactic": summary.get("galactic"), "sections": {"battle": False, "galactic": True}}
    status = "trial" if cfg.gating.require_arena else "released"
    publish(conn, candidate, status, report, private_key, key_id)
    summary["galactic_result"] = f"{'trial' if status == 'trial' else 'released'} v{candidate.version} (galactic only)"
    return candidate.version


def _galactic_only(conn, current, models, summary, cfg: RoundConfig, private_key, key_id):
    if current.galactic is None:
        net, summary["galactic"] = galactic_pipeline.bootstrap_net(conn, cfg.galactic)
        if net is not None:
            candidate = current.copy()
            candidate.galactic = net
            candidate = candidate.rounded()
            candidate.version = (conn.execute(select(func.max(storage.models.c.version))).scalar() or 0) + 1
            publish(conn, candidate, "released", {"galactic_bootstrap": summary["galactic"]}, private_key, key_id)
            summary["galactic_result"] = f"released v{candidate.version} (galactic bootstrap from Admiral)"
        return
    net, summary["galactic"] = galactic_pipeline.improve(
        conn, current, cfg.selfplay_installs, cfg.galactic, current.version if cfg.head_to_head else None)
    if net is not None:
        _publish_galactic(conn, current, net, summary, cfg, private_key, key_id)


def _retention(conn, cfg: RoundConfig):
    galactic_pipeline.retention(conn, cfg.retention_days, cfg.galactic.max_pool * 2)
    cutoff = storage.now() - dt.timedelta(days=cfg.retention_days)
    conn.execute(delete(storage.battles).where(storage.battles.c.received_at < cutoff))
    conn.execute(delete(storage.arena).where(storage.arena.c.received_at < cutoff))
