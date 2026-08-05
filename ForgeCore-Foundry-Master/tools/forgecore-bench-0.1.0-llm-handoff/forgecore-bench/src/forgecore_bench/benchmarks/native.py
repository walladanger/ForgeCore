from __future__ import annotations

import hashlib
import os
import time
from concurrent.futures import ProcessPoolExecutor
from typing import Any

from ..models import BenchmarkResult, Metric
from ..system import total_memory_bytes
from ..telemetry import TelemetrySampler
from .base import Benchmark, utc_now


MIB = 1024 * 1024


def _hash_worker(rounds: int, payload_mib: int = 1) -> tuple[int, str]:
    payload = b"ForgeCore-Bench\x00" * ((payload_mib * MIB // 16) + 1)
    payload = payload[: payload_mib * MIB]
    digest = b""
    for _ in range(rounds):
        digest = hashlib.sha256(payload).digest()
    return rounds * payload_mib, digest.hex()


class CpuBenchmark(Benchmark):
    test_id = "cpu"
    name = "CPU compute"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        settings = config["native"]
        rounds = max(1, int(settings.get("cpu_rounds", 128)))
        logical = max(1, os.cpu_count() or 1)
        workers = max(1, min(logical, int(settings.get("cpu_max_workers", 8))))
        started_at = utc_now()
        total_started = time.perf_counter()

        single_started = time.perf_counter()
        single_mib, single_digest = _hash_worker(rounds)
        single_seconds = time.perf_counter() - single_started

        with ProcessPoolExecutor(max_workers=workers) as pool:
            # Start workers before timing so Windows process creation does not distort scaling.
            warmups = [pool.submit(_hash_worker, 1) for _ in range(workers)]
            for warmup in warmups:
                warmup.result()
            multi_started = time.perf_counter()
            futures = [pool.submit(_hash_worker, rounds) for _ in range(workers)]
            outputs = [future.result() for future in futures]
            multi_seconds = time.perf_counter() - multi_started
        multi_mib = sum(output[0] for output in outputs)

        single_rate = single_mib / single_seconds
        multi_rate = multi_mib / multi_seconds
        scaling = multi_rate / single_rate if single_rate else 0
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="pass",
            started_at=started_at,
            duration_seconds=time.perf_counter() - total_started,
            metrics={
                "single_process_mib_s": Metric(
                    "single_process_mib_s", round(single_rate, 2), "MiB/s", "higher", description="SHA-256 throughput using one process"
                ),
                "multi_process_mib_s": Metric(
                    "multi_process_mib_s", round(multi_rate, 2), "MiB/s", "higher", description="Aggregate SHA-256 throughput"
                ),
                "multi_process_scaling": Metric(
                    "multi_process_scaling", round(scaling, 2), "x", "higher", description="Multi-process speedup over one process"
                ),
                "workers": Metric("workers", workers, "processes", "neutral"),
            },
            details={
                "algorithm": "SHA-256 over a fixed 1 MiB in-memory buffer",
                "rounds_per_worker": rounds,
                "logical_cores": logical,
                "validation_digest": single_digest,
            },
            message="CPU single-process and multi-process checks completed.",
        )


class MemoryBenchmark(Benchmark):
    test_id = "memory"
    name = "RAM bandwidth"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        settings = config["native"]
        requested_mib = max(8, int(settings.get("memory_mib", 256)))
        total = total_memory_bytes()
        safe_limit_mib = int(total / MIB / 8) if total else requested_mib
        size_mib = max(8, min(requested_mib, safe_limit_mib))
        repeats = max(1, int(settings.get("memory_repeats", 8)))
        started_at = utc_now()
        started = time.perf_counter()

        source = b"\xA5" * (size_mib * MIB)
        target = bytearray(size_mib * MIB)
        copy_started = time.perf_counter()
        for _ in range(repeats):
            target[:] = source
        elapsed = time.perf_counter() - copy_started
        transferred_mib = size_mib * repeats * 2  # One read and one write per copy.
        bandwidth = transferred_mib / elapsed
        valid = bool(target) and target[-1] == 0xA5
        del source
        del target

        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="pass" if valid else "fail",
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "memory_copy_mib_s": Metric(
                    "memory_copy_mib_s", round(bandwidth, 2), "MiB/s", "higher", description="Combined in-memory read and write bandwidth"
                ),
                "allocation_mib": Metric("allocation_mib", size_mib * 2, "MiB", "neutral"),
                "integrity_ok": Metric("integrity_ok", valid, "", "neutral"),
            },
            details={
                "buffer_mib": size_mib,
                "repeats": repeats,
                "method": "bytearray slice copy; no files are read or written",
            },
            message="In-memory bandwidth and integrity check completed." if valid else "Memory copy integrity check failed.",
        )


class StabilityBenchmark(Benchmark):
    test_id = "stability"
    name = "CPU and RAM stability soak"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        settings = config["native"]
        duration_target = max(1, int(settings.get("soak_seconds", 300)))
        max_temperature = float(settings.get("max_gpu_temperature_c", 90))
        interval = float(config.get("telemetry_interval_seconds", 1.0))
        started_at = utc_now()
        started = time.perf_counter()
        deadline = started + duration_target
        payload = b"ForgeCore soak payload\x00" * 65536
        memory_source = b"\x5A" * (32 * MIB)
        memory_target = bytearray(32 * MIB)
        iterations = 0
        errors = 0
        digest = b""
        sampler = TelemetrySampler(interval).start()
        try:
            while time.perf_counter() < deadline:
                digest = hashlib.sha256(payload).digest()
                memory_target[:] = memory_source
                if memory_target[-1] != 0x5A or not digest:
                    errors += 1
                iterations += 1
        finally:
            telemetry = sampler.stop()

        observed_temp = telemetry.get("gpu_temperature_c_max")
        thermal_ok = observed_temp is None or float(observed_temp) <= max_temperature
        status = "pass" if errors == 0 and thermal_ok else "fail"
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status=status,
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "error_count": Metric("error_count", errors, "errors", "lower"),
                "iterations": Metric("iterations", iterations, "iterations", "higher"),
                "gpu_temperature_c_max": Metric(
                    "gpu_temperature_c_max", observed_temp, "C", "lower", description="Null when GPU telemetry is unavailable"
                ),
            },
            details={"telemetry": telemetry, "target_seconds": duration_target, "thermal_limit_c": max_temperature},
            message="Soak completed without errors." if status == "pass" else "Soak failed an integrity or thermal limit.",
        )
