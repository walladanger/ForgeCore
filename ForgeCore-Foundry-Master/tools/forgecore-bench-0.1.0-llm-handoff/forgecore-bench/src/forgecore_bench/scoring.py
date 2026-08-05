from __future__ import annotations

import operator
from typing import Any, Callable

from .models import BenchmarkResult, RuleOutcome, Status


OPERATORS: dict[str, Callable[[float, float], bool]] = {
    "<": operator.lt,
    "<=": operator.le,
    ">": operator.gt,
    ">=": operator.ge,
    "==": operator.eq,
    "!=": operator.ne,
}


def apply_rules(results: list[BenchmarkResult], rules: list[dict[str, Any]]) -> list[RuleOutcome]:
    by_id = {result.test_id: result for result in results}
    outcomes: list[RuleOutcome] = []
    for rule in rules:
        test_id = str(rule.get("test", ""))
        metric_name = str(rule.get("metric", ""))
        operation = str(rule.get("op", ""))
        expected = float(rule.get("value", 0))
        severity = str(rule.get("severity", "fail")).lower()
        result = by_id.get(test_id)
        metric = result.metrics.get(metric_name) if result else None
        actual_raw = metric.value if metric else None
        if result is None or result.status == "skipped" or not isinstance(actual_raw, (int, float)):
            continue
        if operation not in OPERATORS:
            raise ValueError(f"Unsupported rule operator: {operation}")
        passed = OPERATORS[operation](float(actual_raw), expected)
        outcomes.append(
            RuleOutcome(
                test=test_id,
                metric=metric_name,
                op=operation,
                expected=expected,
                actual=actual_raw,
                severity=severity,
                passed=passed,
                message=(
                    f"{test_id}.{metric_name} is {actual_raw}; expected {operation} {expected}."
                    if not passed
                    else f"{test_id}.{metric_name} met its gate."
                ),
            )
        )
        if not passed and result.status not in {"error", "fail"}:
            result.status = "fail" if severity == "fail" else "warn"
    return outcomes


def overall_status(results: list[BenchmarkResult]) -> Status:
    active = [result for result in results if result.status != "skipped"]
    if not active:
        return "skipped"
    if any(result.status in {"error", "fail"} for result in active):
        return "fail"
    if any(result.status == "warn" for result in active):
        return "warn"
    return "pass"


def suite_score(results: list[BenchmarkResult]) -> float | None:
    active = [result for result in results if result.status != "skipped"]
    if not active:
        return None
    points = {"pass": 100.0, "warn": 70.0, "fail": 0.0, "error": 0.0}
    return round(sum(points.get(result.status, 0) for result in active) / len(active), 1)
