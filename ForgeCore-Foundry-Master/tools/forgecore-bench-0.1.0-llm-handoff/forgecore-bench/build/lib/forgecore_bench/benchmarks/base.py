from __future__ import annotations

import time
from abc import ABC, abstractmethod
from datetime import datetime, timezone
from typing import Any

from ..models import BenchmarkResult


def utc_now() -> str:
    return datetime.now(timezone.utc).isoformat()


class Benchmark(ABC):
    test_id: str
    name: str

    @abstractmethod
    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        raise NotImplementedError

    def skipped(self, message: str) -> BenchmarkResult:
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="skipped",
            started_at=utc_now(),
            duration_seconds=0,
            message=message,
        )

    def execute(self, config: dict[str, Any]) -> BenchmarkResult:
        started_at = utc_now()
        started = time.perf_counter()
        try:
            result = self.run(config)
            if not result.started_at:
                result.started_at = started_at
            if result.duration_seconds < 0:
                result.duration_seconds = time.perf_counter() - started
            return result
        except Exception as exc:  # A benchmark failure must not abort the suite.
            return BenchmarkResult(
                test_id=self.test_id,
                name=self.name,
                status="error",
                started_at=started_at,
                duration_seconds=time.perf_counter() - started,
                message="Benchmark raised an unexpected error.",
                error=f"{type(exc).__name__}: {exc}",
            )

