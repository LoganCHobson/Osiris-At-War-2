import struct

import numpy as np

from . import galactic_spec as gspec

MAGIC = b"OGAG"
_HEADER = struct.Struct("<4sHHHHHHH")
MAX_HIDDEN = 256


class GalacticFormatError(ValueError):
    pass


class Scorer:
    NAMES = ("U", "V", "b", "v")

    def __init__(self, width, n_hidden, n_score, rng):
        self.U = rng.normal(0.0, 1.0 / np.sqrt(width), (n_score, width))
        self.V = rng.normal(0.0, 0.5 / np.sqrt(n_hidden), (n_score, n_hidden))
        self.b = np.zeros(n_score)
        self.v = rng.normal(0.0, 1.0 / np.sqrt(n_score), n_score)

    def params(self):
        return [self.U, self.V, self.b, self.v]

    def copy(self):
        clone = Scorer.__new__(Scorer)
        for name in self.NAMES:
            setattr(clone, name, getattr(self, name).copy())
        return clone

    def scores(self, c, h):
        pre = np.einsum("...nk,sk->...ns", c, self.U) + (h @ self.V.T)[..., None, :] + self.b
        a = np.tanh(pre)
        return a @ self.v, a

    def backward(self, c, h, a, d_scores):
        n_score = self.v.shape[0]
        d_pre = (d_scores[..., None] * self.v) * (1.0 - a * a)
        g_v = (d_scores[..., None] * a).reshape(-1, n_score).sum(axis=0)
        g_U = d_pre.reshape(-1, n_score).T @ np.asarray(c).reshape(-1, c.shape[-1])
        d_pre_sum = d_pre.sum(axis=-2)
        g_V = d_pre_sum.reshape(-1, n_score).T @ np.asarray(h).reshape(-1, h.shape[-1])
        g_b = d_pre_sum.reshape(-1, n_score).sum(axis=0)
        d_h = d_pre_sum @ self.V
        return [g_U, g_V, g_b, g_v], d_h


class GalacticNet:
    def __init__(self, n_hidden=gspec.HIDDEN, n_score=gspec.SCORER_HIDDEN, seed=0):
        rng = np.random.default_rng(seed)
        self.in_mean = np.zeros(gspec.N_FEATURES)
        self.in_std = np.ones(gspec.N_FEATURES)
        self.w1 = rng.normal(0.0, 1.0 / np.sqrt(gspec.N_FEATURES), (n_hidden, gspec.N_FEATURES))
        self.b1 = np.zeros(n_hidden)
        self.wv = np.zeros(n_hidden)
        self.bv = np.zeros(1)
        self.scorers = {name: Scorer(gspec.WIDTHS[name], n_hidden, n_score, rng) for name in gspec.DECISIONS}

    @property
    def n_hidden(self):
        return self.w1.shape[0]

    @property
    def n_score(self):
        return self.scorers["fleet"].U.shape[0]

    def params(self):
        out = [self.w1, self.b1, self.wv, self.bv]
        for name in gspec.DECISIONS:
            out.extend(self.scorers[name].params())
        return out

    def copy(self):
        clone = GalacticNet.__new__(GalacticNet)
        for name in ("in_mean", "in_std", "w1", "b1", "wv", "bv"):
            setattr(clone, name, getattr(self, name).copy())
        clone.scorers = {name: s.copy() for name, s in self.scorers.items()}
        return clone

    def trunk(self, x):
        x = np.atleast_2d(np.asarray(x, dtype=np.float64))
        z = (x - self.in_mean) / self.in_std
        h = np.tanh(z @ self.w1.T + self.b1)
        return h, z

    def value(self, h):
        return h @ self.wv + self.bv[0]

    def trunk_backward(self, z, h, d_h, d_value):
        d_h = d_h + d_value[:, None] * self.wv
        g_wv = d_value @ h
        g_bv = np.array([d_value.sum()])
        d_pre = d_h * (1.0 - h * h)
        g_w1 = d_pre.T @ z
        g_b1 = d_pre.sum(axis=0)
        return [g_w1, g_b1, g_wv, g_bv]

    def is_finite(self):
        return all(np.all(np.isfinite(p)) for p in self.params()) and np.all(np.isfinite(self.in_std))

    def to_bytes(self):
        widths = [gspec.WIDTHS[name] for name in gspec.DECISIONS]
        parts = [_HEADER.pack(MAGIC, gspec.GALACTIC_SCHEMA, gspec.N_FEATURES, self.n_hidden, self.n_score, *widths)]
        arrays = [self.in_mean, self.in_std, self.w1, self.b1, self.wv, self.bv]
        for name in gspec.DECISIONS:
            arrays.extend(self.scorers[name].params())
        for array in arrays:
            parts.append(np.asarray(array, dtype="<f4").tobytes(order="C"))
        return b"".join(parts)

    @staticmethod
    def float_count(n_in, n_hidden, n_score, widths):
        total = 2 * n_in + n_hidden * n_in + n_hidden + n_hidden + 1
        for w in widths:
            total += n_score * w + n_score * n_hidden + n_score + n_score
        return total

    @classmethod
    def from_bytes(cls, data):
        if len(data) < _HEADER.size:
            raise GalacticFormatError("truncated galactic section")
        magic, schema, n_in, n_hidden, n_score, *widths = _HEADER.unpack_from(data)
        if magic != MAGIC:
            raise GalacticFormatError("bad galactic magic")
        if schema != gspec.GALACTIC_SCHEMA or n_in != gspec.N_FEATURES \
                or widths != [gspec.WIDTHS[name] for name in gspec.DECISIONS]:
            raise GalacticFormatError(f"unsupported galactic schema {schema}")
        if not (1 <= n_hidden <= MAX_HIDDEN and 1 <= n_score <= MAX_HIDDEN):
            raise GalacticFormatError("implausible galactic dimensions")
        floats = cls.float_count(n_in, n_hidden, n_score, widths)
        if len(data) != _HEADER.size + floats * 4:
            raise GalacticFormatError("galactic section length mismatch")
        values = np.frombuffer(data, dtype="<f4", count=floats, offset=_HEADER.size).astype(np.float64)
        if not np.all(np.isfinite(values)):
            raise GalacticFormatError("non-finite galactic weights")
        cursor = 0

        def take(count, shape=None):
            nonlocal cursor
            chunk = values[cursor:cursor + count]
            cursor += count
            return chunk.reshape(shape).copy() if shape else chunk.copy()

        net = cls.__new__(cls)
        net.in_mean = take(n_in)
        net.in_std = take(n_in)
        if np.any(net.in_std <= 0):
            raise GalacticFormatError("non-positive galactic input scale")
        net.w1 = take(n_hidden * n_in, (n_hidden, n_in))
        net.b1 = take(n_hidden)
        net.wv = take(n_hidden)
        net.bv = take(1)
        net.scorers = {}
        for name, width in zip(gspec.DECISIONS, widths):
            s = Scorer.__new__(Scorer)
            s.U = take(n_score * width, (n_score, width))
            s.V = take(n_score * n_hidden, (n_score, n_hidden))
            s.b = take(n_score)
            s.v = take(n_score)
            net.scorers[name] = s
        return net
