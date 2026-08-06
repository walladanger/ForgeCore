from __future__ import annotations

import json
import os
import re
import statistics
import time
from importlib.resources import files
from typing import Any

from ..config import ALLOWED_PHORONIX_PROFILES
from ..http import post_json
from ..models import BenchmarkResult, Metric
from ..system import find_blender_executable, find_executable, find_php_executable, find_phoronix_executable, run_process
from ..telemetry import TelemetrySampler
from .base import Benchmark, utc_now
from .llm import percentile


def clipped_output(text: str, limit: int = 12000) -> str:
    if len(text) <= limit:
        return text
    return text[-limit:]


class LlamaCppBenchmark(Benchmark):
    test_id = "llama-cpp"
    name = "llama.cpp prompt and decode throughput"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        settings = config["external"]["llama_cpp"]
        if not settings.get("enabled"):
            return self.skipped("llama.cpp adapter is disabled.")
        executable = find_executable(str(settings.get("executable", "llama-bench")))
        if not executable:
            return self.skipped("llama-bench was not found. Install it or configure its executable path.")
        model_path = str(settings.get("model_path", ""))
        if not model_path:
            return self.skipped("llama.cpp model_path is not configured.")

        prompt_tokens = ",".join(str(int(value)) for value in settings.get("prompt_tokens", [512]))
        generation_tokens = ",".join(str(int(value)) for value in settings.get("generation_tokens", [128]))
        context_depth = ",".join(str(int(value)) for value in settings.get("context_depth", [0]))
        gpu_layers = ",".join(str(int(value)) for value in settings.get("gpu_layers", [99]))
        args = [
            executable,
            "-m",
            model_path,
            "-p",
            prompt_tokens,
            "-n",
            generation_tokens,
            "-d",
            context_depth,
            "-ngl",
            gpu_layers,
            "-r",
            str(max(1, int(settings.get("repetitions", 3)))),
            "-o",
            "jsonl",
        ]
        args.extend(str(value) for value in settings.get("extra_args", []))
        started_at = utc_now()
        started = time.perf_counter()
        sampler = TelemetrySampler(float(config.get("telemetry_interval_seconds", 1))).start()
        try:
            process = run_process(args, timeout=float(settings.get("timeout_seconds", 3600)))
        finally:
            telemetry = sampler.stop()
        rows: list[dict[str, Any]] = []
        for line in process.stdout.splitlines():
            try:
                value = json.loads(line)
                if isinstance(value, dict) and "avg_ts" in value:
                    rows.append(value)
            except json.JSONDecodeError:
                continue
        prompt_rates = [
            float(row["avg_ts"])
            for row in rows
            if int(row.get("n_prompt", 0)) > 0 and int(row.get("n_gen", 0)) == 0
        ]
        decode_rates = [
            float(row["avg_ts"])
            for row in rows
            if int(row.get("n_gen", 0)) > 0 and int(row.get("n_prompt", 0)) == 0
        ]
        combined_rates = [
            float(row["avg_ts"])
            for row in rows
            if int(row.get("n_gen", 0)) > 0 and int(row.get("n_prompt", 0)) > 0
        ]
        status = "pass" if process.returncode == 0 and rows else "fail"
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status=status,
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "prompt_processing_tok_s_max": Metric(
                    "prompt_processing_tok_s_max", round(max(prompt_rates), 2) if prompt_rates else None, "tokens/s", "higher"
                ),
                "decode_tok_s_max": Metric("decode_tok_s_max", round(max(decode_rates), 2) if decode_rates else None, "tokens/s", "higher"),
                "combined_tok_s_max": Metric(
                    "combined_tok_s_max", round(max(combined_rates), 2) if combined_rates else None, "tokens/s", "higher"
                ),
                "result_rows": Metric("result_rows", len(rows), "configurations", "neutral"),
                "exit_code": Metric("exit_code", process.returncode, "", "lower"),
                "peak_vram_mib": Metric("peak_vram_mib", telemetry.get("gpu_memory_mib_peak"), "MiB", "lower"),
            },
            details={
                "command": args,
                "rows": rows,
                "telemetry": telemetry,
                "stderr": clipped_output(process.stderr),
                "note": "llama-bench excludes tokenization and sampling time; ForgeCore's HTTP lane measures end-to-end serving.",
            },
            message="llama-bench completed and JSONL results were parsed." if status == "pass" else "llama-bench failed or produced no JSONL results.",
            error=None if status == "pass" else clipped_output(process.stderr or process.stdout, 2000),
        )


class BlenderBenchmark(Benchmark):
    test_id = "blender"
    name = "Blender Cycles in-memory render"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        settings = config["external"]["blender"]
        if not settings.get("enabled"):
            return self.skipped("Blender adapter is disabled.")
        executable = find_blender_executable(str(settings.get("executable", "blender")))
        if not executable:
            return self.skipped("Blender was not found. Install it or configure its executable path.")
        script = files("forgecore_bench").joinpath("resources/blender_scene.py")
        env = os.environ.copy()
        env["FORGEBENCH_BLENDER_DEVICE"] = str(settings.get("device", "GPU")).upper()
        env["FORGEBENCH_BLENDER_SAMPLES"] = str(max(1, int(settings.get("samples", 64))))
        env["FORGEBENCH_BLENDER_RESOLUTION"] = str(max(64, int(settings.get("resolution", 512))))
        args = [executable, "--background", "--factory-startup", "--python", str(script)]
        started_at = utc_now()
        started = time.perf_counter()
        sampler = TelemetrySampler(float(config.get("telemetry_interval_seconds", 1))).start()
        try:
            process = run_process(args, timeout=float(settings.get("timeout_seconds", 900)), env=env)
        finally:
            telemetry = sampler.stop()
        result_data: dict[str, Any] | None = None
        for line in process.stdout.splitlines():
            if line.startswith("FORGEBENCH_JSON="):
                try:
                    result_data = json.loads(line.split("=", 1)[1])
                except json.JSONDecodeError:
                    pass
        status = "pass" if process.returncode == 0 and result_data else "fail"
        render_seconds = float(result_data["render_seconds"]) if result_data else None
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status=status,
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "render_seconds": Metric("render_seconds", round(render_seconds, 3) if render_seconds else None, "s", "lower"),
                "samples_per_second": Metric(
                    "samples_per_second",
                    round(float(settings.get("samples", 64)) / render_seconds, 3) if render_seconds else None,
                    "samples/s",
                    "higher",
                ),
                "gpu_temperature_c_max": Metric("gpu_temperature_c_max", telemetry.get("gpu_temperature_c_max"), "C", "lower"),
                "gpu_power_w_avg": Metric("gpu_power_w_avg", telemetry.get("gpu_power_w_avg"), "W", "lower"),
                "peak_vram_mib": Metric("peak_vram_mib", telemetry.get("gpu_memory_mib_peak"), "MiB", "lower"),
            },
            details={
                "render": result_data,
                "telemetry": telemetry,
                "command": args,
                "stderr": clipped_output(process.stderr),
                "scene_version": 1,
                "file_output": False,
            },
            message="Procedural Cycles scene rendered in memory." if status == "pass" else "Blender did not complete the procedural render.",
            error=None if status == "pass" else clipped_output(process.stderr or process.stdout, 2000),
        )


class PhoronixBenchmark(Benchmark):
    group: str

    def __init__(self, group: str) -> None:
        self.group = group
        self.test_id = f"phoronix-{group}"
        self.name = f"Phoronix {group} profiles"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        settings = config["external"]["phoronix"]
        if not settings.get("enabled"):
            return self.skipped("Phoronix adapter is disabled.")
        executable = find_phoronix_executable(str(settings.get("executable", "phoronix-test-suite")))
        if not executable:
            return self.skipped("Phoronix Test Suite was not found. Install it or configure its executable path.")
        php_executable = find_php_executable(str(settings.get("php_executable", "php")))
        if not php_executable:
            return self.skipped("PHP CLI was not found. Install PHP or configure external.phoronix.php_executable.")
        selected = []
        for profile in settings.get("profiles", []):
            normalized = str(profile).lower().strip()
            if normalized not in ALLOWED_PHORONIX_PROFILES:
                continue
            is_graphics = normalized in {"pts/askap", "pts/blender", "pts/llama-cpp"}
            if (self.group == "graphics" and is_graphics) or (self.group == "hardware" and not is_graphics):
                selected.append(normalized)
        if not selected:
            return self.skipped(f"No allowlisted Phoronix {self.group} profiles are enabled.")

        started_at = utc_now()
        started = time.perf_counter()
        rows: list[dict[str, Any]] = []
        sampler = TelemetrySampler(float(config.get("telemetry_interval_seconds", 1))).start()
        try:
            for profile in selected:
                profile_started = time.perf_counter()
                env = os.environ.copy()
                env["PHP_BIN"] = php_executable
                process = run_process(
                    [executable, "batch-run", profile],
                    timeout=float(settings.get("timeout_seconds", 7200)),
                    env=env,
                    cwd=str(os.path.dirname(executable)),
                )
                rows.append(
                    {
                        "profile": profile,
                        "exit_code": process.returncode,
                        "duration_seconds": time.perf_counter() - profile_started,
                        "stdout": clipped_output(process.stdout),
                        "stderr": clipped_output(process.stderr),
                    }
                )
        finally:
            telemetry = sampler.stop()
        completed = sum(row["exit_code"] == 0 for row in rows)
        status = "pass" if completed == len(rows) else ("warn" if completed else "fail")
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status=status,
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "completed_profiles": Metric("completed_profiles", completed, "profiles", "higher"),
                "failed_profiles": Metric("failed_profiles", len(rows) - completed, "profiles", "lower"),
                "gpu_temperature_c_max": Metric("gpu_temperature_c_max", telemetry.get("gpu_temperature_c_max"), "C", "lower"),
            },
            details={
                "profiles": rows,
                "telemetry": telemetry,
                "result_upload": "not requested",
                "note": "Native Phoronix output is preserved verbatim for later structured ingestion.",
            },
            message=f"Completed {completed} of {len(rows)} allowlisted Phoronix profiles.",
        )


class OllamaDiffuserBenchmark(Benchmark):
    test_id = "ollamadiffuser"
    name = "OllamaDiffuser image-generation API"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        settings = config["external"]["ollamadiffuser"]
        if not settings.get("enabled"):
            return self.skipped("OllamaDiffuser adapter is disabled.")
        endpoint = str(settings.get("endpoint", ""))
        if not endpoint:
            return self.skipped("OllamaDiffuser endpoint is not configured.")
        repetitions = max(1, int(settings.get("repetitions", 3)))
        payload = {
            "prompt": str(settings.get("prompt", "A copper robot")),
            "width": int(settings.get("width", 512)),
            "height": int(settings.get("height", 512)),
            "num_inference_steps": int(settings.get("steps", 20)),
            "seed": 12345,
            "response_format": "b64_json",
        }
        rows: list[dict[str, Any]] = []
        started_at = utc_now()
        started = time.perf_counter()
        sampler = TelemetrySampler(float(config.get("telemetry_interval_seconds", 1))).start()
        try:
            for index in range(repetitions):
                request_started = time.perf_counter()
                try:
                    response, response_bytes = post_json(endpoint, payload, {}, float(settings.get("timeout_seconds", 900)))
                    valid = isinstance(response, dict) and bool(response.get("image") or response.get("images") or response.get("data"))
                    rows.append(
                        {
                            "index": index,
                            "success": valid,
                            "latency_seconds": time.perf_counter() - request_started,
                            "response_bytes": response_bytes,
                            "error": None if valid else "Response contained no image payload",
                        }
                    )
                    del response
                except Exception as exc:
                    rows.append(
                        {
                            "index": index,
                            "success": False,
                            "latency_seconds": time.perf_counter() - request_started,
                            "response_bytes": 0,
                            "error": f"{type(exc).__name__}: {exc}",
                        }
                    )
        finally:
            telemetry = sampler.stop()
        successful = [row for row in rows if row["success"]]
        latencies = [float(row["latency_seconds"]) for row in successful]
        cold = latencies[0] if latencies else None
        warm = statistics.median(latencies[1:]) if len(latencies) > 1 else None
        success_rate = len(successful) / len(rows)
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="pass" if success_rate == 1 else ("warn" if success_rate >= 0.8 else "fail"),
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "success_rate": Metric("success_rate", success_rate, "ratio", "higher"),
                "cold_generation_seconds": Metric("cold_generation_seconds", round(cold, 3) if cold else None, "s", "lower"),
                "warm_generation_seconds_median": Metric(
                    "warm_generation_seconds_median", round(warm, 3) if warm else None, "s", "lower"
                ),
                "generation_seconds_p95": Metric(
                    "generation_seconds_p95", round(percentile(latencies, 95) or 0, 3), "s", "lower"
                ),
                "images_per_minute": Metric(
                    "images_per_minute", round(60 / statistics.fmean(latencies), 3) if latencies else 0, "images/min", "higher"
                ),
                "peak_vram_mib": Metric("peak_vram_mib", telemetry.get("gpu_memory_mib_peak"), "MiB", "lower"),
            },
            details={"requests": rows, "telemetry": telemetry, "response_format": "base64 JSON; no image file is written"},
            message=f"Completed {len(successful)} of {len(rows)} image generations.",
        )

