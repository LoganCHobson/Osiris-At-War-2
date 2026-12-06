import json
import uuid

import pytest
from sqlalchemy import select

from osiris_ml import galactic_pipeline, pipeline, storage
from osiris_ml.galactic_model import GalacticNet
from osiris_ml.model import Model
from tests.test_galactic_train import played_records, teacher_records

SELFPLAY = str(uuid.UUID(int=7, version=4))
PLAYER = str(uuid.UUID(int=8, version=4))


@pytest.fixture
def db(tmp_path, baseline, signing_key):
    engine = storage.engine_for(f"sqlite:///{tmp_path / 'ga.db'}")
    storage.create_all(engine)
    with engine.begin() as conn:
        pipeline.publish(conn, baseline, "released", {"bootstrap": True}, signing_key, 1)
    return engine


def _keys(signing_key):
    return {1: signing_key.public_key()}


def _insert(engine, record, install):
    with engine.begin() as conn:
        conn.execute(storage.campaigns.insert().values(
            campaign_id=record.campaign_id, install_id=install, network=install, received_at=storage.now(),
            model_version=record.model_version, opponent=record.opponent, teacher=record.teacher, status="new",
            payload=json.dumps(record.model_dump(by_alias=True))))


def _statuses(engine):
    with engine.connect() as conn:
        return [(r.install_id, r.status, r.reason) for r in conn.execute(select(storage.campaigns))]


def test_teacher_campaigns_count_only_from_self_play(db, signing_key):
    records = teacher_records(2, seed=4)
    _insert(db, records[0], SELFPLAY)
    _insert(db, records[1], PLAYER)
    with db.begin() as conn:
        models = pipeline.load_released(conn, _keys(signing_key))
        accepted, rejected = galactic_pipeline.check_new_campaigns(conn, models, (SELFPLAY,), galactic_pipeline.GalacticConfig())
    assert (accepted, rejected) == (1, 1)
    assert dict((i, s) for i, s, _ in _statuses(db)) == {SELFPLAY: "accepted", PLAYER: "rejected"}


def test_campaigns_claiming_a_model_without_galactic_network_are_rejected(db, signing_key, baseline):
    record = played_records(GalacticNet(seed=1), 1, seed=1)[0]
    _insert(db, record, PLAYER)
    with db.begin() as conn:
        models = pipeline.load_released(conn, _keys(signing_key))
        galactic_pipeline.check_new_campaigns(conn, models, (), galactic_pipeline.GalacticConfig())
    (_, status, reason), = _statuses(db)
    assert status == "rejected" and "galactic" in reason


def test_bootstrap_distils_teacher_campaigns(db, signing_key):
    for record in teacher_records(500, seed=6):
        _insert(db, record, SELFPLAY)
    cfg = galactic_pipeline.GalacticConfig(min_teacher_segments=100)
    cfg.distilling.steps = 300
    with db.begin() as conn:
        models = pipeline.load_released(conn, _keys(signing_key))
        galactic_pipeline.check_new_campaigns(conn, models, (SELFPLAY,), cfg)
        net, summary = galactic_pipeline.bootstrap_net(conn, cfg)
    assert net is not None, summary
    assert all(v >= 0.9 for v in summary["distill"]["metrics"]["holdout_agreement"].values())


def test_round_trains_the_galactic_network_on_its_own(db, signing_key, baseline):
    with_galactic = baseline.copy()
    with_galactic.galactic = GalacticNet(seed=5)
    with_galactic = with_galactic.rounded()
    with_galactic.version = 2
    with db.begin() as conn:
        pipeline.publish(conn, with_galactic, "released", {}, signing_key, 1)
    net = Model.from_bytes(with_galactic.to_bytes()).galactic
    temperature = with_galactic.knob("temperature")
    for record in played_records(net, 300, seed=9, temperature=temperature):
        record = record.model_copy(update={"model_version": 2})
        _insert(db, record, SELFPLAY)

    cfg = pipeline.RoundConfig(selfplay_installs=(SELFPLAY,))
    cfg.galactic.min_segments = 100
    cfg.galactic.gating.min_segments = 20
    cfg.galactic.training.steps = 60
    cfg.galactic.training.min_head_rows = 20
    summary = pipeline.run_round(db, signing_key, 1, _keys(signing_key), cfg)
    assert summary["campaigns_accepted"] == 300, summary
    assert summary["result"] == "waiting for data"
    assert "gate" in summary["galactic"]
    with db.connect() as conn:
        versions = [v for (v,) in conn.execute(select(storage.models.c.version))]
    if "galactic_result" in summary:
        assert max(versions) == 3


def test_galactic_only_rounds_skip_battle_training(db, signing_key):
    cfg = pipeline.RoundConfig(train_battle=False)
    summary = pipeline.run_round(db, signing_key, 1, _keys(signing_key), cfg)
    assert summary["result"] == "galactic only"
    assert "waiting for teacher data" in summary["galactic"]["result"]


def test_galactic_only_round_bootstraps_from_teacher_games(db, signing_key):
    for record in teacher_records(400, seed=12):
        _insert(db, record, SELFPLAY)
    cfg = pipeline.RoundConfig(train_battle=False, selfplay_installs=(SELFPLAY,))
    cfg.galactic.min_teacher_segments = 100
    cfg.galactic.distilling.steps = 300
    summary = pipeline.run_round(db, signing_key, 1, _keys(signing_key), cfg)
    assert summary["galactic_result"].startswith("released v2"), summary
    with db.connect() as conn:
        models = pipeline.load_released(conn, _keys(signing_key))
    assert models[2].galactic is not None
