from __future__ import annotations

import statistics
import threading
import time
from dataclasses import dataclass, field
from datetime import datetime, timezone
from typing import Any

from .system import query_nvidia


def utc_now() -> str:
    return datetime.now(timezone.utc).isoformat()


@dataclass
class TelemetrySampler:
    interval_seconds: float = 1.0
    samples: list[dict[str, Any]] = field(default_factory=list)
    _stop: threading.Event = field(default_factory=threading.Event, init=False)
    _thread: threading.Thread | None = field(default=None, init=False)

    def start(self) -> "TelemetrySampler":
        self._stop.clear()
        self._thread = threading.Thread(target=self._loop, name="forgebench-telemetry", daemon=True)
        self._thread.start()
        return self

    def _loop(self) -> None:
        while not self._stop.is_set():
            gpus = query_nvidia()
            if gpus:
                self.samples.append({"timestamp": utc_now(), "gpus": gpus})
            self._stop.wait(max(0.01, self.interval_seconds))

    def stop(self) -> dict[str, Any]:
        self._stop.set()
        if self._thread:
            self._thread.join(timeout=max(2.0, self.interval_seconds * 2))
        return self.summary()

    def __enter__(self) -> "TelemetrySampler":
        return self.start()

    def __exit__(self, exc_type: object, exc: object, traceback: object) -> None:
        self.stop()

    def summary(self) -> dict[str, Any]:
        flattened = [gpu for sample in self.samples for gpu in sample.get("gpus", [])]
        if not flattened:
            return {"available": False, "sample_count": 0, "samples": []}

        def values(field: str) -> list[float]:
            return [float(item[field]) for item in flattened if isinstance(item.get(field), (int, float))]

        temp = values("temperature.gpu")
        power = values("power.draw")
        memory = values("memory.used")
        utilization = values("utilization.gpu")
        clocks = values("clocks.sm")
        return {
            "available": True,
            "sample_count": len(self.samples),
            "gpu_temperature_c_max": max(temp) if temp else None,
            "gpu_power_w_avg": statistics.fmean(power) if power else None,
            "gpu_power_w_max": max(power) if power else None,
            "gpu_memory_mib_peak": max(memory) if memory else None,
            "gpu_utilization_percent_avg": statistics.fmean(utilization) if utilization else None,
            "gpu_clock_mhz_avg": statistics.fmean(clocks) if clocks else None,
            "samples": self.samples,
        }


def percentile(values: list[float], pct: float) -> float | None:
    if not values:
        return None
    ordered = sorted(values)
    index = min(len(ordered) - 1, max(0, int(round((pct / 100.0) * (len(ordered) - 1)))))
    return ordered[index]


def round_interval_ms(value: float) -> int:
    if value <= 10:
        return max(1, int(round(value)))
    if value <= 100:
        return int(round(value / 5.0) * 5)
    if value <= 1000:
        return int(round(value / 25.0) * 25)
    return int(round(value / 100.0) * 100)


def build_sampling_tiers(finest_ms: int) -> list[int]:
    candidates = [
        finest_ms,
        finest_ms * 2,
        finest_ms * 4,
        100,
        250,
        500,
        1000,
        2000,
        5000,
    ]
    tiers: list[int] = []
    for candidate in candidates:
        rounded = round_interval_ms(float(candidate))
        if rounded >= finest_ms and rounded not in tiers:
            tiers.append(rounded)
    return sorted(tiers)[:8]


def calibrate_sampling(duration_seconds: float = 3.0) -> dict[str, Any]:
    duration_seconds = max(0.5, float(duration_seconds))
    deadline = time.perf_counter() + duration_seconds
    query_durations_ms: list[float] = []
    intervals_ms: list[float] = []
    gpu_counts: list[int] = []
    last_sample_started: float | None = None

    while time.perf_counter() < deadline:
        sample_started = time.perf_counter()
        gpus = query_nvidia()
        sample_finished = time.perf_counter()
        if last_sample_started is not None:
            intervals_ms.append((sample_started - last_sample_started) * 1000.0)
        last_sample_started = sample_started
        query_durations_ms.append((sample_finished - sample_started) * 1000.0)
        gpu_counts.append(len(gpus))

    sample_count = len(query_durations_ms)
    if sample_count == 0 or not any(gpu_counts):
        return {
            "available": False,
            "telemetry_backend": "nvidia-smi",
            "duration_seconds": duration_seconds,
            "sample_count": sample_count,
            "message": "NVIDIA telemetry was not available, so no real-time sampling calibration could be measured.",
            "recommended_intervals_ms": [1000, 2000, 5000],
        }

    observed_min = min(intervals_ms) if intervals_ms else min(query_durations_ms)
    observed_p50 = statistics.median(intervals_ms) if intervals_ms else statistics.median(query_durations_ms)
    observed_p95 = percentile(intervals_ms, 95) if intervals_ms else percentile(query_durations_ms, 95)
    query_p95 = percentile(query_durations_ms, 95) or observed_p95 or observed_min
    finest = round_interval_ms(max(observed_p95 or observed_min, query_p95) * 1.25)

    return {
        "available": True,
        "telemetry_backend": "nvidia-smi",
        "duration_seconds": duration_seconds,
        "sample_count": sample_count,
        "gpu_count_min": min(gpu_counts),
        "gpu_count_max": max(gpu_counts),
        "observed_min_interval_ms": round(observed_min, 2),
        "observed_p50_interval_ms": round(observed_p50, 2),
        "observed_p95_interval_ms": round(observed_p95 or observed_min, 2),
        "query_p95_ms": round(query_p95, 2),
        "finest_recommended_interval_ms": finest,
        "recommended_intervals_ms": build_sampling_tiers(finest),
        "message": "Use the finest recommended interval for short diagnostic captures; use slower tiers for long logs to reduce overhead and file size.",
    }
