import math
from dataclasses import dataclass

import numpy as np

from . import galactic_policy, galactic_spec as gspec
from .campaign_records import CampaignRecord, campaign_return, picks

LOG_TOLERANCE = 0.05
MIN_MATCHING_SHARE = 0.9


def deep_check(record: CampaignRecord, models, extra_exploration=()):
    if record.teacher:
        return "teacher records are not policy data"
    model = models.get(record.model_version)
    if model is None:
        return "unknown model version"
    if model.galactic is None:
        return "that model has no galactic network"
    if abs(record.temperature - model.knob("temperature")) > 1e-3:
        return "temperature doesn't match the model"
    allowed = (model.knob("exploration"),) + tuple(extra_exploration)
    if all(abs(record.exploration - e) > 1e-3 for e in allowed):
        return "exploration doesn't match the model"
    net = model.galactic
    checked = matching = 0
    for tick in record.ticks:
        for name in gspec.DECISIONS:
            for pick in picks(tick, name):
                p = galactic_policy.decide(net, tick.x, name, pick.c, record.temperature, record.exploration)
                checked += 1
                if p[pick.a] > 0 and abs(math.log(pick.p) - math.log(p[pick.a])) <= LOG_TOLERANCE:
                    matching += 1
    if checked == 0:
        return "no decisions"
    if matching / checked < MIN_MATCHING_SHARE:
        return f"only {matching}/{checked} logged probabilities match model v{record.model_version}"
    return None


@dataclass
class Head:
    rows: np.ndarray
    cands: np.ndarray
    valid: np.ndarray
    a: np.ndarray
    mu: np.ndarray

    def take(self, keep_rows, remap):
        selected = keep_rows[self.rows] if len(self.rows) else np.zeros(0, bool)
        return Head(remap[self.rows[selected]], self.cands[selected], self.valid[selected], self.a[selected], self.mu[selected])


@dataclass
class GDataset:
    x: np.ndarray
    returns: np.ndarray
    weights: np.ndarray
    segment: np.ndarray
    temperature: np.ndarray
    epsilon: np.ndarray
    heads: dict
    n_segments: int
    teacher: np.ndarray

    def subset(self, segments):
        keep = np.isin(self.segment, np.asarray(sorted(segments)))
        index = np.flatnonzero(keep)
        remap = -np.ones(len(self.x), dtype=np.int64)
        remap[index] = np.arange(len(index))
        heads = {name: h.take(keep, remap) for name, h in self.heads.items()}
        return GDataset(self.x[index], self.returns[index], self.weights[index], self.segment[index],
                        self.temperature[index], self.epsilon[index], heads, len(set(segments)), self.teacher[index])


def build(records, record_weights=None):
    xs, returns, weights, segment, temps, eps, teacher = [], [], [], [], [], [], []
    parts = {name: {"rows": [], "cands": [], "a": [], "mu": []} for name in gspec.DECISIONS}
    for s, record in enumerate(records):
        reward = campaign_return(record)
        weight = 1.0 if record_weights is None else float(record_weights[s])
        for tick in record.ticks:
            row = len(xs)
            xs.append(tick.x)
            returns.append(reward)
            weights.append(weight)
            segment.append(s)
            temps.append(record.temperature)
            eps.append(record.exploration)
            teacher.append(record.teacher)
            for name in gspec.DECISIONS:
                for pick in picks(tick, name):
                    part = parts[name]
                    part["rows"].append(row)
                    part["cands"].append(pick.c)
                    part["a"].append(pick.a)
                    part["mu"].append(pick.p)
    heads = {}
    for name, part in parts.items():
        n, width, cap = len(part["rows"]), gspec.WIDTHS[name], gspec.MAX_CANDIDATES[name]
        cands = np.zeros((n, cap, width))
        valid = np.zeros((n, cap), dtype=bool)
        for i, rows in enumerate(part["cands"]):
            cands[i, :len(rows)] = rows
            valid[i, :len(rows)] = True
        heads[name] = Head(np.asarray(part["rows"], dtype=np.int64), cands, valid,
                           np.asarray(part["a"], dtype=np.int64), np.asarray(part["mu"], dtype=np.float64))
    return GDataset(np.asarray(xs, dtype=np.float64).reshape(-1, gspec.N_FEATURES), np.asarray(returns, dtype=np.float64),
                    np.asarray(weights, dtype=np.float64), np.asarray(segment, dtype=np.int64),
                    np.asarray(temps, dtype=np.float64), np.asarray(eps, dtype=np.float64), heads, len(records),
                    np.asarray(teacher, dtype=bool))
