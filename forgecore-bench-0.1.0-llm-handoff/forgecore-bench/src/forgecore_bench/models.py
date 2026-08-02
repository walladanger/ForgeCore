from __future__ import annotations

from dataclasses import asdict, dataclass, field
from typing import Any, Literal


Status = Literal["pass", "warn", "fail", "skipped", "error"]


@dataclass(slots=True)
class Metric:
    name: str
    value: float | int | str | bool | None
    unit: str = ""
    direction: Literal["higher", "lower", "neutral"] = "neutral"
    estimated: bool = False
    description: str = ""


@dataclass(slots=True)
class BenchmarkResult:
    test_id: str
    name: str
    status: Status
    started_at: str
    duration_seconds: float
    metrics: dict[str, Metric] = field(default_factory=dict)
    details: dict[str, Any] = field(default_factory=dict)
    message: str = ""
    error: str | None = None

    def to_dict(self) -> dict[str, Any]:
        return asdict(self)


@dataclass(slots=True)
class RuleOutcome:
    test: str
    metric: str
    op: str
    expected: float
    actual: float | int | None
    severity: str
    passed: bool
    message: str


@dataclass(slots=True)
class RunResult:
    schema_version: str
    run_id: str
    profile: str
    package_version: str
    started_at: str
    finished_at: str
    duration_seconds: float
    status: Status
    host: dict[str, Any]
    config: dict[str, Any]
    results: list[BenchmarkResult]
    rule_outcomes: list[RuleOutcome] = field(default_factory=list)
    score: float | None = None

    def to_dict(self) -> dict[str, Any]:
        return asdict(self)

