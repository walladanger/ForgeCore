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
            self._stop.wait(max(0.1, self.interval_seconds))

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

