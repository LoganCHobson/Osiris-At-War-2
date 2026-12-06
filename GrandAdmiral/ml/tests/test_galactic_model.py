import numpy as np
import pytest

from osiris_ml import galactic_policy, galactic_spec as gspec, spec
from osiris_ml.galactic_model import GalacticFormatError, GalacticNet
from osiris_ml.model import Model, ModelFormatError


def _model_with_galactic(seed=3):
    model = Model(n_hidden=16, version=9, seed=seed)
    model.galactic = GalacticNet(n_hidden=12, n_score=6, seed=seed)
    return model


def test_format_one_unchanged_without_galactic():
    model = Model(n_hidden=8, version=2, seed=1)
    data = model.to_bytes()
    assert int.from_bytes(data[4:6], "little") == spec.MODEL_FORMAT
    again = Model.from_bytes(data)
    assert again.galactic is None
    assert again.to_bytes() == data


def test_format_two_round_trip():
    model = _model_with_galactic().rounded()
    data = model.to_bytes()
    assert int.from_bytes(data[4:6], "little") == spec.GALACTIC_MODEL_FORMAT
    again = Model.from_bytes(data)
    assert again.to_bytes() == data
    x = np.random.default_rng(0).normal(size=gspec.N_FEATURES)
    for name in gspec.DECISIONS:
        c = np.random.default_rng(1).normal(size=(4, gspec.WIDTHS[name]))
        assert np.allclose(galactic_policy.evaluate(model.galactic, x, name, c),
                           galactic_policy.evaluate(again.galactic, x, name, c))


def test_format_two_rejects_damage():
    data = _model_with_galactic().to_bytes()
    with pytest.raises(ModelFormatError):
        Model.from_bytes(data[:-4])
    with pytest.raises(ModelFormatError):
        Model.from_bytes(data + b"\0\0\0\0")
    battle_only = Model(n_hidden=16, version=9, seed=3).to_bytes()
    with pytest.raises(ModelFormatError):
        Model.from_bytes(battle_only[:4] + (2).to_bytes(2, "little") + battle_only[6:])


def test_galactic_section_rejects_wrong_schema():
    section = bytearray(GalacticNet(n_hidden=4, n_score=3).to_bytes())
    section[4] = 99
    with pytest.raises(GalacticFormatError):
        GalacticNet.from_bytes(bytes(section))


def _loss(net, x, cands, weights):
    h, _ = net.trunk(x)
    total = float((net.value(h) * 0.3).sum())
    for name in gspec.DECISIONS:
        s, _ = net.scorers[name].scores(cands[name], h)
        total += float((s * weights[name]).sum())
    return total


def test_gradients_match_finite_differences():
    rng = np.random.default_rng(4)
    net = GalacticNet(n_hidden=5, n_score=4, seed=2)
    net.wv = rng.normal(size=5)
    x = rng.normal(size=(3, gspec.N_FEATURES))
    cands = {name: rng.normal(size=(3, 4, gspec.WIDTHS[name])) for name in gspec.DECISIONS}
    weights = {name: rng.normal(size=(3, 4)) for name in gspec.DECISIONS}

    h, z = net.trunk(x)
    grads = []
    d_h = np.zeros_like(h)
    scorer_grads = []
    for name in gspec.DECISIONS:
        s, a = net.scorers[name].scores(cands[name], h)
        g, dh = net.scorers[name].backward(cands[name], h, a, weights[name])
        scorer_grads.extend(g)
        d_h += dh
    grads = net.trunk_backward(z, h, d_h, np.full(3, 0.3)) + scorer_grads

    eps = 1e-6
    for param, grad in zip(net.params(), grads):
        flat = param.reshape(-1)
        for i in rng.choice(len(flat), size=min(6, len(flat)), replace=False):
            keep = flat[i]
            flat[i] = keep + eps
            up = _loss(net, x, cands, weights)
            flat[i] = keep - eps
            down = _loss(net, x, cands, weights)
            flat[i] = keep
            assert abs((up - down) / (2 * eps) - grad.reshape(-1)[i]) < 1e-5
