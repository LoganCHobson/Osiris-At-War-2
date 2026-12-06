import numpy as np

from . import policy


def distribution(scores, temperature, epsilon):
    scores = np.asarray(scores, dtype=np.float64)
    return policy.masked_softmax(scores, np.ones(scores.shape, dtype=bool), temperature, epsilon)[0]


def evaluate(net, x, name, candidates):
    h, _ = net.trunk(np.asarray(x, dtype=np.float64)[None])
    scores, _ = net.scorers[name].scores(np.asarray(candidates, dtype=np.float64), h[0])
    return scores


def decide(net, x, name, candidates, temperature, epsilon):
    return distribution(evaluate(net, x, name, candidates), temperature, epsilon)
