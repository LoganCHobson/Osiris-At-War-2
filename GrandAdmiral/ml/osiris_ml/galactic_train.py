import logging
import time
import zlib
from dataclasses import asdict, dataclass, field

import numpy as np

from . import galactic_spec as gspec
from .galactic_dataset import GDataset
from .galactic_model import GalacticNet
from .policy import masked_softmax

log = logging.getLogger("grand-admiral.galactic")

TRUNK_PARAMS = 4
VALUE_PARAMS = (2, 3)


@dataclass
class DistillConfig:
    steps: int = 1500
    learning_rate: float = 1e-2
    weight_decay: float = 1e-2
    holdout_share: float = 0.15
    min_agreement: float = 0.9
    ridge: float = 1.0
    seed: int = 0
    max_seconds: float = 3600


@dataclass
class GTrainConfig:
    steps: int = 400
    learning_rate: float = 2e-3
    clip: float = 1.0
    anchor: float = 5e-4
    max_kl: float = 0.04
    kl_check_every: int = 10
    min_head_rows: int = 200
    ridge: float = 1.0
    max_seconds: float = 3600
    seed: int = 0


@dataclass
class GGateConfig:
    min_segments: int = 100
    bootstrap: int = 400
    confidence: float = 0.95
    max_kl: float = 0.05
    require_gain: bool = True
    seed: int = 0


@dataclass
class GReport:
    passed: bool
    reasons: list = field(default_factory=list)
    metrics: dict = field(default_factory=dict)

    def to_dict(self):
        return asdict(self)


def holdout_segment(campaign_id, share):
    return (zlib.crc32(campaign_id.encode()) % 10000) / 10000.0 < share


class _Adam:
    def __init__(self, params, lr, b1=0.9, b2=0.999, eps=1e-8):
        self.lr, self.b1, self.b2, self.eps = lr, b1, b2, eps
        self.m = [np.zeros_like(p) for p in params]
        self.v = [np.zeros_like(p) for p in params]
        self.t = 0

    def step(self, params, grads):
        self.t += 1
        for p, g, m, v in zip(params, grads, self.m, self.v):
            m *= self.b1
            m += (1 - self.b1) * g
            v *= self.b2
            v += (1 - self.b2) * g * g
            mh = m / (1 - self.b1 ** self.t)
            vh = v / (1 - self.b2 ** self.t)
            p -= self.lr * mh / (np.sqrt(vh) + self.eps)


def head_probs(net, h, ds: GDataset, name, temperature=None, epsilon=None):
    head = ds.heads[name]
    if len(head.rows) == 0:
        return None
    hs = h[head.rows]
    scores, act = net.scorers[name].scores(head.cands, hs)
    t = (ds.temperature[head.rows] if temperature is None else np.full(len(head.rows), temperature))[:, None]
    e = (ds.epsilon[head.rows] if epsilon is None else np.full(len(head.rows), epsilon))[:, None]
    mixed, p = masked_softmax(scores, head.valid, t, e)
    return mixed, p, act, hs, t, e


def _log_prob_grad(mixed, p, a, valid, t, e):
    n = len(a)
    idx = np.arange(n)
    pa = p[idx, a]
    ma = np.maximum(mixed[idx, a], 1e-12)
    onehot = np.zeros_like(p)
    onehot[idx, a] = 1.0
    d = ((1.0 - e[:, 0]) * pa / ma)[:, None] * (onehot - p) / t
    return np.where(valid, d, 0.0), ma


def _backward(net, ds, name, act, hs, d_scores, d_h_rows):
    head = ds.heads[name]
    grads, d_h = net.scorers[name].backward(head.cands, hs, act, d_scores)
    np.add.at(d_h_rows, head.rows, d_h)
    return grads


def _grads(net, z, h, ds, per_head_dscores):
    d_h = np.zeros_like(h)
    scorer_grads = {}
    for name in gspec.DECISIONS:
        item = per_head_dscores.get(name)
        if item is None:
            scorer_grads[name] = [np.zeros_like(p) for p in net.scorers[name].params()]
            continue
        act, hs, d_scores = item
        scorer_grads[name] = _backward(net, ds, name, act, hs, d_scores, d_h)
    trunk = net.trunk_backward(z, h, d_h, np.zeros(len(h)))
    out = list(trunk)
    for name in gspec.DECISIONS:
        out.extend(scorer_grads[name])
    return out


def fit_critic(net, ds: GDataset, ridge=1.0):
    if len(ds.x) == 0:
        return
    h, _ = net.trunk(ds.x)
    w = ds.weights
    X = np.hstack([h, np.ones((len(h), 1))])
    A = (X * w[:, None]).T @ X + ridge * np.eye(X.shape[1])
    A[-1, -1] -= ridge
    A[-1, -1] += 1e-6
    sol = np.linalg.solve(A, (X * w[:, None]).T @ ds.returns)
    net.wv = sol[:-1].copy()
    net.bv = np.array([sol[-1]])


def normalise_inputs(net, x):
    x = np.asarray(x, dtype=np.float64)
    if len(x) == 0:
        return
    net.in_mean = x.mean(axis=0)
    net.in_std = np.maximum(x.std(axis=0), 0.05)


def agreement(net, ds: GDataset):
    if len(ds.x) == 0:
        return {}
    h, _ = net.trunk(ds.x)
    out = {}
    for name in gspec.DECISIONS:
        head = ds.heads[name]
        if len(head.rows) == 0:
            continue
        scores, _ = net.scorers[name].scores(head.cands, h[head.rows])
        scores = np.where(head.valid, scores, -np.inf)
        out[name] = float(np.mean(np.argmax(scores, axis=1) == head.a))
    return out


def distill(ds: GDataset, holdout: GDataset, cfg: DistillConfig = DistillConfig(), net=None):
    net = net or GalacticNet(seed=cfg.seed)
    normalise_inputs(net, ds.x)
    params = net.params()
    opt = _Adam(params, cfg.learning_rate)
    started = time.time()
    for step in range(cfg.steps):
        h, z = net.trunk(ds.x)
        per_head = {}
        loss = 0.0
        for name in gspec.DECISIONS:
            terms = head_probs(net, h, ds, name, temperature=1.0, epsilon=0.0)
            if terms is None:
                continue
            mixed, p, act, hs, t, e = terms
            head = ds.heads[name]
            d_log, ma = _log_prob_grad(mixed, p, head.a, head.valid, t, e)
            w = ds.weights[head.rows]
            total = max(w.sum(), 1e-9)
            loss += float(-(w * np.log(ma)).sum() / total)
            per_head[name] = (act, hs, -(w / total)[:, None] * d_log)
        grads = _grads(net, z, h, ds, per_head)
        for i in VALUE_PARAMS:
            grads[i] = np.zeros_like(grads[i])
        for i, p in enumerate(params):
            if i not in VALUE_PARAMS:
                grads[i] = grads[i] + cfg.weight_decay * p
        opt.step(params, grads)
        if step % 100 == 0:
            log.info("distill step %d loss %.4f", step, loss)
        if cfg.max_seconds and time.time() - started > cfg.max_seconds:
            break
    fit_critic(net, ds, cfg.ridge)
    train_agree = agreement(net, ds)
    held = agreement(net, holdout)
    report = GReport(passed=True, metrics={"train_agreement": train_agree, "holdout_agreement": held,
                                           "picks": {n: int(len(ds.heads[n].rows)) for n in gspec.DECISIONS}})
    low = {k: v for k, v in held.items() if v < cfg.min_agreement}
    if not held:
        report.reasons.append("no held-out teacher decisions")
    if low:
        report.reasons.append(f"agreement with the teacher too low: {low}")
    if not net.is_finite():
        report.reasons.append("non-finite weights")
    report.passed = not report.reasons
    return net, report


def head_kls(old, new, ds: GDataset):
    if len(ds.x) == 0:
        return {}
    h_old, _ = old.trunk(ds.x)
    h_new, _ = new.trunk(ds.x)
    out = {}
    for name in gspec.DECISIONS:
        a = head_probs(old, h_old, ds, name)
        b = head_probs(new, h_new, ds, name)
        if a is None:
            continue
        p, q = a[0], b[0]
        valid = ds.heads[name].valid
        kl = np.where(valid & (p > 0), p * (np.log(np.maximum(p, 1e-12)) - np.log(np.maximum(q, 1e-12))), 0.0).sum(axis=1)
        out[name] = float(kl.mean())
    return out


def advantages(net, ds: GDataset):
    h, _ = net.trunk(ds.x)
    return ds.returns - net.value(h)


def train(released: GalacticNet, ds: GDataset, cfg: GTrainConfig = GTrainConfig()):
    net = released.copy()
    fit_critic(net, ds, cfg.ridge)
    adv = advantages(net, ds)
    anchor = [p.copy() for p in net.params()]
    params = net.params()
    opt = _Adam(params, cfg.learning_rate)
    trainable = {name for name in gspec.DECISIONS if len(ds.heads[name].rows) >= cfg.min_head_rows}
    started = time.time()
    checkpoint = net.copy()
    steps = 0
    stopped = "steps"
    for step in range(cfg.steps):
        h, z = net.trunk(ds.x)
        per_head = {}
        for name in trainable:
            mixed, p, act, hs, t, e = head_probs(net, h, ds, name)
            head = ds.heads[name]
            d_log, ma = _log_prob_grad(mixed, p, head.a, head.valid, t, e)
            r = ma / head.mu
            A = adv[head.rows]
            clipped = ((A > 0) & (r > 1 + cfg.clip)) | ((A < 0) & (r < 1 - cfg.clip))
            w = ds.weights[head.rows]
            coef = np.where(clipped, 0.0, -w * A * r) / max(w.sum(), 1e-9)
            per_head[name] = (act, hs, coef[:, None] * d_log)
        grads = _grads(net, z, h, ds, per_head)
        for i in VALUE_PARAMS:
            grads[i] = np.zeros_like(grads[i])
        for i, (p, p0) in enumerate(zip(params, anchor)):
            if i not in VALUE_PARAMS:
                grads[i] = grads[i] + cfg.anchor * (p - p0)
        opt.step(params, grads)
        steps = step + 1
        if steps % cfg.kl_check_every == 0:
            kl = head_kls(released, net, ds)
            if any(v > cfg.max_kl for v in kl.values()):
                net = checkpoint
                stopped = "kl"
                break
            checkpoint = net.copy()
        if cfg.max_seconds and time.time() - started > cfg.max_seconds:
            stopped = "time"
            break
    net.in_mean = released.in_mean.copy()
    net.in_std = released.in_std.copy()
    fit_critic(net, ds, cfg.ridge)
    return net, {"steps": steps, "stopped": stopped, "trained_heads": sorted(trainable), "kl": head_kls(released, net, ds)}


def _per_segment_gain(old, new, ds: GDataset):
    adv = advantages(new, ds)
    h_old, _ = old.trunk(ds.x)
    h_new, _ = new.trunk(ds.x)
    log_new = np.zeros(len(ds.x))
    log_old = np.zeros(len(ds.x))
    used = np.zeros(len(ds.x), dtype=bool)
    for name in gspec.DECISIONS:
        a = head_probs(old, h_old, ds, name)
        if a is None:
            continue
        b = head_probs(new, h_new, ds, name)
        head = ds.heads[name]
        idx = np.arange(len(head.a))
        np.add.at(log_old, head.rows, np.log(np.maximum(a[0][idx, head.a], 1e-12) / head.mu))
        np.add.at(log_new, head.rows, np.log(np.maximum(b[0][idx, head.a], 1e-12) / head.mu))
        used[head.rows] = True
    rows = np.flatnonzero(used)
    gain = np.zeros(ds.n_segments)
    weight = np.zeros(ds.n_segments)
    if len(rows):
        segs, seg_index = np.unique(ds.segment, return_inverse=True)
        gain = np.zeros(len(segs))
        weight = np.zeros(len(segs))
        delta = (np.minimum(np.exp(log_new[rows]), 3.0) - np.minimum(np.exp(log_old[rows]), 3.0)) * adv[rows]
        np.add.at(gain, seg_index[rows], delta * ds.weights[rows])
        np.add.at(weight, seg_index, ds.weights)
        counts = np.bincount(seg_index, minlength=len(segs))
        weight = weight / np.maximum(counts, 1)
    return gain, weight


CANARY_STATE = np.zeros(gspec.N_FEATURES)


def _fleet_row(order, **values):
    row = np.zeros(gspec.WIDTHS["fleet"])
    row[gspec.FLEET_FEATURES.index(f"order_{order}")] = 1.0
    for key, value in values.items():
        row[gspec.FLEET_FEATURES.index(key)] = value
    return row


CANARIES = {
    "press_weak_neighbour": (
        [_fleet_row("continue", fleet_power_share=0.5, log_odds=0.0, target_owned=1.0),
         _fleet_row("attack", fleet_power_share=0.5, log_odds=np.log(3.0), hops=0.1, log_target_value=1.5, target_neutral=1.0)],
        1),
    "spare_crippled_fleet": (
        [_fleet_row("continue", fleet_power_share=0.1, log_odds=0.0, target_owned=1.0, fleet_health=0.2),
         _fleet_row("attack", fleet_power_share=0.1, log_odds=-2.5, hops=0.1, log_target_value=1.5, fleet_health=0.2, target_has_yard=1.0)],
        0),
}


def canary_scores(net, temperature=1.0):
    h, _ = net.trunk(CANARY_STATE[None])
    out = {}
    for name, (rows, right) in CANARIES.items():
        scores, _ = net.scorers["fleet"].scores(np.asarray(rows)[None], h)
        p, _ = masked_softmax(scores, np.ones(scores.shape, bool), temperature, 0.0)
        out[name] = float(p[0, right])
    return out


def gate(old: GalacticNet, new: GalacticNet, holdout: GDataset, cfg: GGateConfig = GGateConfig(), min_canary=0.5):
    report = GReport(passed=True)
    m = report.metrics
    m["segments"] = int(holdout.n_segments)
    if not new.is_finite():
        report.reasons.append("candidate has non-finite weights")
    if holdout.n_segments < cfg.min_segments:
        report.reasons.append(f"not enough held-out campaign segments ({holdout.n_segments})")
    if len(holdout.x) and new.is_finite():
        gain, weight = _per_segment_gain(old, new, holdout)
        rng = np.random.default_rng(cfg.seed)
        n = len(gain)
        samples = []
        for _ in range(cfg.bootstrap):
            pick = rng.integers(0, n, n)
            w = weight[pick].sum()
            samples.append(gain[pick].sum() / w if w > 0 else 0.0)
        lower = float(np.quantile(samples, 1 - cfg.confidence))
        upper = float(np.quantile(samples, cfg.confidence))
        m["improvement"] = float(gain.sum() / max(weight.sum(), 1e-9))
        m["improvement_lower"] = lower
        m["improvement_upper"] = upper
        if cfg.require_gain and lower <= 0:
            report.reasons.append(f"galactic improvement not significant (lower bound {lower:.4f})")
        elif not cfg.require_gain and upper < 0:
            report.reasons.append(f"galactic play clearly worse offline (upper bound {upper:.4f})")
        kl = head_kls(old, new, holdout)
        m["kl"] = kl
        too_far = {k: v for k, v in kl.items() if v > cfg.max_kl}
        if too_far:
            report.reasons.append(f"galactic policy moved too far: {too_far}")
    if new.is_finite():
        canary = canary_scores(new)
        m["canary"] = canary
        bad = {k: v for k, v in canary.items() if v < min_canary}
        if bad:
            report.reasons.append(f"failed galactic canaries: {bad}")
    report.passed = not report.reasons
    return report
