import math
import re
from typing import List, Literal

from pydantic import BaseModel, ConfigDict, Field, field_validator, model_validator

from . import galactic_spec as gspec

MAX_DURATION = 1800.0
MAX_GAME_TIME = 86400.0
FEATURE_BOUND = 10.0
_UUID = re.compile(r"^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$")
_VERSION = re.compile(r"^[0-9A-Za-z.\-+]{1,32}$")

Prob = Field(gt=0.0, le=1.0, allow_inf_nan=False)
Share = Field(ge=0.0, le=1.0, allow_inf_nan=False)


class _Strict(BaseModel):
    model_config = ConfigDict(extra="forbid", strict=True, frozen=True)


def _rows(rows, width):
    for row in rows:
        if len(row) != width:
            raise ValueError("wrong candidate width")
        for value in row:
            if not math.isfinite(value) or abs(value) > FEATURE_BOUND:
                raise ValueError("candidate feature out of range")


class Pick(_Strict):
    c: List[List[float]] = Field(min_length=2, max_length=max(gspec.MAX_CANDIDATES.values()))
    a: int = Field(ge=0)
    p: float = Prob

    @model_validator(mode="after")
    def _in_range(self):
        if self.a >= len(self.c):
            raise ValueError("choice index out of range")
        return self


class Tick(_Strict):
    t: float = Field(ge=0.0, le=MAX_DURATION, allow_inf_nan=False)
    x: List[float] = Field(min_length=gspec.N_FEATURES, max_length=gspec.N_FEATURES)
    f: List[Pick] = Field(default_factory=list, max_length=gspec.MAX_FLEETS_PER_TICK)
    b: List[Pick] = Field(default_factory=list, max_length=gspec.MAX_BUILD_PICKS)
    g: List[Pick] = Field(default_factory=list, max_length=gspec.MAX_GROUND_PICKS)

    @field_validator("x")
    @classmethod
    def _features(cls, values):
        for value in values:
            if not math.isfinite(value) or abs(value) > FEATURE_BOUND:
                raise ValueError("feature out of range")
        return values

    @model_validator(mode="after")
    def _shapes(self):
        for name in gspec.DECISIONS:
            for pick in picks(self, name):
                if len(pick.c) > gspec.MAX_CANDIDATES[name]:
                    raise ValueError(f"too many {name} candidates")
                _rows(pick.c, gspec.WIDTHS[name])
        if not self.f and not self.b and not self.g:
            raise ValueError("empty tick")
        return self


def picks(tick, name):
    value = getattr(tick, gspec.RECORD_KEYS[name])
    if value is None:
        return []
    return value if isinstance(value, list) else [value]


class CampaignRecord(_Strict):
    schema_: int = Field(alias="schema", ge=gspec.CAMPAIGN_RECORD_SCHEMA, le=gspec.CAMPAIGN_RECORD_SCHEMA)
    galactic_schema: int = Field(ge=gspec.GALACTIC_SCHEMA, le=gspec.GALACTIC_SCHEMA)
    campaign_id: str
    model_version: int = Field(ge=0, le=2**31)
    client_version: str
    teacher: bool
    opponent: Literal["player", "ai"]
    game_time: float = Field(ge=0.0, le=MAX_GAME_TIME, allow_inf_nan=False)
    duration: float = Field(gt=0.0, le=MAX_DURATION, allow_inf_nan=False)
    start_value_share: float = Share
    end_value_share: float = Share
    start_power_share: float = Share
    end_power_share: float = Share
    outcome: Literal["ongoing", "won", "lost"]
    temperature: float = Field(ge=0.25, le=2.0, allow_inf_nan=False)
    exploration: float = Field(ge=0.0, le=0.2, allow_inf_nan=False)
    ticks: List[Tick] = Field(min_length=1, max_length=gspec.MAX_TICKS)

    model_config = ConfigDict(extra="forbid", strict=True, frozen=True, populate_by_name=True)

    @field_validator("campaign_id")
    @classmethod
    def _uuid(cls, value):
        if not _UUID.match(value):
            raise ValueError("campaign_id must be a lowercase v4 UUID")
        return value

    @field_validator("client_version")
    @classmethod
    def _client_version(cls, value):
        if not _VERSION.match(value):
            raise ValueError("bad client_version")
        return value

    @model_validator(mode="after")
    def _coherent(self):
        if self.outcome == "won" and self.end_value_share <= 0.0:
            raise ValueError("can't win holding nothing")
        last = -1.0
        for tick in self.ticks:
            if tick.t < last or tick.t > self.duration + 5.0:
                raise ValueError("tick times must be ordered and inside the segment")
            last = tick.t
        return self


def campaign_return(record):
    outcome = 0.5 if record.outcome == "won" else -0.5 if record.outcome == "lost" else 0.0
    value = 3.0 * (record.end_value_share - record.start_value_share) \
        + 1.5 * (record.end_power_share - record.start_power_share) + outcome
    return float(min(1.5, max(-1.5, value)))
