from __future__ import annotations

import json
import math
import os
import re
import statistics
import time
from concurrent.futures import ThreadPoolExecutor, as_completed
from dataclasses import asdict, dataclass
from pathlib import Path
from typing import Any

from ..http import post_json, iter_sse
from ..models import BenchmarkResult, Metric
from ..telemetry import TelemetrySampler
from .base import Benchmark, utc_now


def percentile(values: list[float], percent: float) -> float | None:
    if not values:
        return None
    ordered = sorted(values)
    rank = (len(ordered) - 1) * percent / 100
    lower = math.floor(rank)
    upper = math.ceil(rank)
    if lower == upper:
        return ordered[lower]
    return ordered[lower] + (ordered[upper] - ordered[lower]) * (rank - lower)


def estimate_tokens(text: str) -> int:
    return max(1, len(re.findall(r"\w+|[^\w\s]", text, re.UNICODE)))


def chat_url(endpoint: str) -> str:
    base = endpoint.rstrip("/")
    if base.endswith("/chat/completions"):
        return base
    if base.endswith("/v1"):
        return base + "/chat/completions"
    return base + "/v1/chat/completions"


def request_headers(settings: dict[str, Any]) -> dict[str, str]:
    env_name = str(settings.get("api_key_env", "FORGEBENCH_API_KEY"))
    key = os.environ.get(env_name, "")
    return {"Authorization": f"Bearer {key}"} if key else {}


@dataclass(slots=True)
class LlmMeasurement:
    success: bool
    concurrency: int
    prompt_tokens: int
    output_tokens: int
    ttft_ms: float | None
    e2e_ms: float
    tpot_ms: float | None
    output_tok_s: float | None
    response_bytes: int
    token_count_estimated: bool
    error: str | None = None


def streaming_request(
    settings: dict[str, Any],
    prompt: str,
    max_output_tokens: int,
    concurrency: int,
) -> LlmMeasurement:
    started = time.perf_counter()
    first_token_at: float | None = None
    text_parts: list[str] = []
    response_bytes = 0
    usage: dict[str, Any] = {}
    payload = {
        "model": settings["model"],
        "messages": [{"role": "user", "content": prompt}],
        "max_tokens": max_output_tokens,
        "temperature": settings.get("temperature", 0),
        "stream": True,
        "stream_options": {"include_usage": True},
    }
    try:
        for event, event_bytes in iter_sse(
            chat_url(str(settings["endpoint"])),
            payload,
            request_headers(settings),
            float(settings.get("timeout_seconds", 120)),
        ):
            response_bytes += event_bytes
            if isinstance(event, dict) and isinstance(event.get("usage"), dict):
                usage = event["usage"]
            choices = event.get("choices", []) if isinstance(event, dict) else []
            if not choices:
                continue
            delta = choices[0].get("delta", {}) or {}
            content = delta.get("content")
            has_tool_delta = bool(delta.get("tool_calls"))
            if (content or has_tool_delta) and first_token_at is None:
                first_token_at = time.perf_counter()
            if isinstance(content, str):
                text_parts.append(content)
        finished = time.perf_counter()
        text = "".join(text_parts)
        output_tokens_raw = usage.get("completion_tokens")
        prompt_tokens_raw = usage.get("prompt_tokens")
        estimated = not isinstance(output_tokens_raw, int)
        output_tokens = int(output_tokens_raw) if isinstance(output_tokens_raw, int) else estimate_tokens(text)
        prompt_tokens = int(prompt_tokens_raw) if isinstance(prompt_tokens_raw, int) else estimate_tokens(prompt)
        ttft_ms = (first_token_at - started) * 1000 if first_token_at else None
        e2e_ms = (finished - started) * 1000
        decode_seconds = max(0.000001, finished - (first_token_at or started))
        output_rate = output_tokens / decode_seconds if output_tokens else None
        tpot = (decode_seconds * 1000 / max(1, output_tokens - 1)) if output_tokens > 1 else None
        success = output_tokens > 0 and e2e_ms > 0
        error = None
        if not success:
            error = "No streamed output token was observed"
        elif first_token_at is None:
            error = "No streamed content chunk was observed; TTFT is unavailable for this response"
        return LlmMeasurement(
            success=success,
            concurrency=concurrency,
            prompt_tokens=prompt_tokens,
            output_tokens=output_tokens,
            ttft_ms=ttft_ms,
            e2e_ms=e2e_ms,
            tpot_ms=tpot,
            output_tok_s=output_rate,
            response_bytes=response_bytes,
            token_count_estimated=estimated,
            error=error,
        )
    except Exception as exc:
        return LlmMeasurement(
            success=False,
            concurrency=concurrency,
            prompt_tokens=estimate_tokens(prompt),
            output_tokens=0,
            ttft_ms=None,
            e2e_ms=(time.perf_counter() - started) * 1000,
            tpot_ms=None,
            output_tok_s=None,
            response_bytes=response_bytes,
            token_count_estimated=True,
            error=f"{type(exc).__name__}: {exc}",
        )


def require_llm(config: dict[str, Any], benchmark: Benchmark) -> BenchmarkResult | None:
    settings = config["llm"]
    if not settings.get("endpoint"):
        return benchmark.skipped("LLM endpoint is not configured.")
    if not settings.get("model"):
        return benchmark.skipped("LLM model is not configured. Set llm.model or pass --model.")
    return None


def measurement_metrics(events: list[LlmMeasurement], wall_seconds_by_level: dict[int, float]) -> dict[str, Metric]:
    successful = [event for event in events if event.success]
    ttft = [event.ttft_ms for event in successful if event.ttft_ms is not None]
    e2e = [event.e2e_ms for event in successful]
    tpot = [event.tpot_ms for event in successful if event.tpot_ms is not None]
    rates = [event.output_tok_s for event in successful if event.output_tok_s is not None]
    ttft_observed = len(ttft) / len(successful) if successful else 0
    level_throughput: list[float] = []
    for concurrency, wall in wall_seconds_by_level.items():
        tokens = sum(event.output_tokens for event in successful if event.concurrency == concurrency)
        if wall > 0:
            level_throughput.append(tokens / wall)
    return {
        "success_rate": Metric("success_rate", len(successful) / len(events) if events else 0, "ratio", "higher"),
        "ttft_ms_p50": Metric("ttft_ms_p50", round(percentile(ttft, 50) or 0, 2), "ms", "lower"),
        "ttft_ms_p95": Metric("ttft_ms_p95", round(percentile(ttft, 95) or 0, 2), "ms", "lower"),
        "ttft_ms_p99": Metric("ttft_ms_p99", round(percentile(ttft, 99) or 0, 2), "ms", "lower"),
        "ttft_observed_rate": Metric("ttft_observed_rate", round(ttft_observed, 4), "ratio", "higher"),
        "e2e_ms_p95": Metric("e2e_ms_p95", round(percentile(e2e, 95) or 0, 2), "ms", "lower"),
        "tpot_ms_p50": Metric("tpot_ms_p50", round(percentile(tpot, 50) or 0, 2), "ms/token", "lower"),
        "mean_request_output_tok_s": Metric(
            "mean_request_output_tok_s", round(statistics.fmean(rates), 2) if rates else 0, "tokens/s", "higher"
        ),
        "peak_output_tok_s": Metric(
            "peak_output_tok_s", round(max(level_throughput), 2) if level_throughput else 0, "tokens/s", "higher"
        ),
        "request_count": Metric("request_count", len(events), "requests", "neutral"),
    }


class LlmServingBenchmark(Benchmark):
    test_id = "llm-serving"
    name = "LLM serving latency and throughput"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        missing = require_llm(config, self)
        if missing:
            return missing
        settings = config["llm"]
        workload = config["llm_workload"]
        prompt = str(workload.get("prompt", "Explain reliable LLM serving."))
        requests_per_level = max(1, int(workload.get("requests", 20)))
        levels = sorted({max(1, int(value)) for value in workload.get("concurrency", [1, 2, 4, 8])})
        max_tokens = int(workload.get("max_output_tokens", settings.get("max_output_tokens", 128)))
        started_at = utc_now()
        started = time.perf_counter()
        events: list[LlmMeasurement] = []
        wall_by_level: dict[int, float] = {}
        sampler = TelemetrySampler(float(config.get("telemetry_interval_seconds", 1))).start()
        try:
            for concurrency in levels:
                level_started = time.perf_counter()
                with ThreadPoolExecutor(max_workers=concurrency) as pool:
                    futures = [
                        pool.submit(streaming_request, settings, prompt, max_tokens, concurrency)
                        for _ in range(requests_per_level)
                    ]
                    for future in as_completed(futures):
                        events.append(future.result())
                wall_by_level[concurrency] = time.perf_counter() - level_started
        finally:
            telemetry = sampler.stop()

        metrics = measurement_metrics(events, wall_by_level)
        success_rate = float(metrics["success_rate"].value or 0)
        estimated_count = sum(event.token_count_estimated for event in events)
        per_level = []
        for level in levels:
            selected = [event for event in events if event.concurrency == level]
            level_success = [event for event in selected if event.success]
            output_tokens = sum(event.output_tokens for event in level_success)
            per_level.append(
                {
                    "concurrency": level,
                    "requests": len(selected),
                    "success_rate": len(level_success) / len(selected) if selected else 0,
                    "wall_seconds": wall_by_level[level],
                    "output_tok_s": output_tokens / wall_by_level[level] if wall_by_level[level] else 0,
                    "ttft_ms_p95": percentile([event.ttft_ms for event in level_success if event.ttft_ms is not None], 95),
                    "e2e_ms_p95": percentile([event.e2e_ms for event in level_success], 95),
                }
            )
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="pass" if success_rate == 1 else ("warn" if success_rate >= 0.95 else "fail"),
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics=metrics,
            details={
                "concurrency_levels": per_level,
                "events": [asdict(event) for event in events],
                "telemetry": telemetry,
                "token_counts_estimated_for_requests": estimated_count,
                "traffic_model": "closed-loop",
            },
            message=f"Completed {len(events)} requests across {len(levels)} concurrency levels.",
        )


def prompt_for_target_tokens(target: int, suffix: str = "") -> str:
    prefix = "Evidence token " * max(1, target - 20)
    return prefix + "\nUsing the context above, respond with exactly: context accepted. " + suffix


class LlmContextBenchmark(Benchmark):
    test_id = "llm-context"
    name = "LLM context-length scaling"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        missing = require_llm(config, self)
        if missing:
            return missing
        settings = config["llm"]
        workload = config["llm_workload"]
        targets = [int(value) for value in workload.get("context_tokens", [512, 2048, 8192])]
        repetitions = max(1, int(workload.get("context_requests", 3)))
        max_tokens = min(32, int(workload.get("max_output_tokens", 128)))
        started_at = utc_now()
        started = time.perf_counter()
        rows: list[dict[str, Any]] = []
        all_events: list[LlmMeasurement] = []
        sampler = TelemetrySampler(float(config.get("telemetry_interval_seconds", 1))).start()
        try:
            for target in targets:
                prompt = prompt_for_target_tokens(target)
                events = [streaming_request(settings, prompt, max_tokens, 1) for _ in range(repetitions)]
                all_events.extend(events)
                success = [event for event in events if event.success]
                rows.append(
                    {
                        "target_tokens": target,
                        "measured_prompt_tokens": statistics.fmean([event.prompt_tokens for event in success]) if success else None,
                        "success_rate": len(success) / len(events),
                        "ttft_ms_p50": percentile([event.ttft_ms for event in success if event.ttft_ms is not None], 50),
                        "ttft_ms_p95": percentile([event.ttft_ms for event in success if event.ttft_ms is not None], 95),
                        "peak_vram_mib": None,
                    }
                )
        finally:
            telemetry = sampler.stop()
        if rows and telemetry.get("gpu_memory_mib_peak") is not None:
            rows[-1]["peak_vram_mib"] = telemetry["gpu_memory_mib_peak"]
        success_rate = sum(event.success for event in all_events) / len(all_events) if all_events else 0
        valid_ttft = [event.ttft_ms for event in all_events if event.success and event.ttft_ms is not None]
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="pass" if success_rate == 1 else ("warn" if success_rate >= 0.9 else "fail"),
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "success_rate": Metric("success_rate", success_rate, "ratio", "higher"),
                "max_context_tested": Metric("max_context_tested", max(targets), "estimated tokens", "higher", estimated=True),
                "ttft_ms_p95": Metric("ttft_ms_p95", round(percentile(valid_ttft, 95) or 0, 2), "ms", "lower"),
                "peak_vram_mib": Metric("peak_vram_mib", telemetry.get("gpu_memory_mib_peak"), "MiB", "lower"),
            },
            details={"context_results": rows, "events": [asdict(event) for event in all_events], "telemetry": telemetry},
            message="Context scaling sweep completed.",
        )


class LlmCacheBenchmark(Benchmark):
    test_id = "llm-cache"
    name = "LLM repeated-prefix cache proxy"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        missing = require_llm(config, self)
        if missing:
            return missing
        settings = config["llm"]
        workload = config["llm_workload"]
        repeats = max(2, int(workload.get("cache_requests", 4)))
        target = max(int(value) for value in workload.get("context_tokens", [2048]))
        started_at = utc_now()
        started = time.perf_counter()
        events = [
            streaming_request(settings, prompt_for_target_tokens(target, f"Request {index}."), 16, 1)
            for index in range(repeats)
        ]
        successful = [event for event in events if event.success and event.ttft_ms is not None]
        cold = successful[0].ttft_ms if successful else None
        warm_values = [event.ttft_ms for event in successful[1:] if event.ttft_ms is not None]
        warm = statistics.median(warm_values) if warm_values else None
        speedup = cold / warm if cold and warm else None
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="pass" if len(successful) == repeats else "warn",
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "cold_ttft_ms": Metric("cold_ttft_ms", round(cold, 2) if cold else None, "ms", "lower"),
                "warm_ttft_ms_median": Metric("warm_ttft_ms_median", round(warm, 2) if warm else None, "ms", "lower"),
                "prefix_reuse_speedup": Metric("prefix_reuse_speedup", round(speedup, 2) if speedup else None, "x", "higher"),
                "success_rate": Metric("success_rate", len(successful) / repeats, "ratio", "higher"),
            },
            details={
                "events": [asdict(event) for event in events],
                "note": "This is an observed TTFT proxy. It does not claim a server-side KV-cache hit unless server telemetry confirms one.",
            },
            message="Repeated-prefix comparison completed.",
        )


class LlmToolBenchmark(Benchmark):
    test_id = "llm-tools"
    name = "LLM tool-call reliability"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        missing = require_llm(config, self)
        if missing:
            return missing
        settings = config["llm"]
        attempts = max(1, int(config["llm_workload"].get("tool_requests", 10)))
        tool = {
            "type": "function",
            "function": {
                "name": "lookup_weather",
                "description": "Return weather for a city.",
                "parameters": {
                    "type": "object",
                    "properties": {
                        "city": {"type": "string"},
                        "unit": {"type": "string", "enum": ["celsius", "fahrenheit"]},
                    },
                    "required": ["city", "unit"],
                    "additionalProperties": False,
                },
            },
        }
        rows: list[dict[str, Any]] = []
        started_at = utc_now()
        started = time.perf_counter()
        for _ in range(attempts):
            payload = {
                "model": settings["model"],
                "messages": [{"role": "user", "content": "Use the weather tool for Boston in celsius. Do not answer directly."}],
                "tools": [tool],
                "tool_choice": {"type": "function", "function": {"name": "lookup_weather"}},
                "temperature": 0,
                "max_tokens": 128,
            }
            call_started = time.perf_counter()
            try:
                response, response_bytes = post_json(
                    chat_url(str(settings["endpoint"])), payload, request_headers(settings), float(settings.get("timeout_seconds", 120))
                )
                message = response.get("choices", [{}])[0].get("message", {})
                calls = message.get("tool_calls", [])
                function = calls[0].get("function", {}) if calls else {}
                arguments = json.loads(function.get("arguments", "{}"))
                valid = (
                    function.get("name") == "lookup_weather"
                    and str(arguments.get("city", "")).lower() == "boston"
                    and arguments.get("unit") == "celsius"
                )
                rows.append(
                    {
                        "success": valid,
                        "latency_ms": (time.perf_counter() - call_started) * 1000,
                        "response_bytes": response_bytes,
                        "error": None if valid else "Tool name or arguments did not match the schema",
                    }
                )
            except Exception as exc:
                rows.append(
                    {
                        "success": False,
                        "latency_ms": (time.perf_counter() - call_started) * 1000,
                        "response_bytes": 0,
                        "error": f"{type(exc).__name__}: {exc}",
                    }
                )
        success_rate = sum(bool(row["success"]) for row in rows) / len(rows)
        latencies = [float(row["latency_ms"]) for row in rows]
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="pass" if success_rate >= 0.95 else ("warn" if success_rate >= 0.8 else "fail"),
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "tool_call_success_rate": Metric("tool_call_success_rate", success_rate, "ratio", "higher"),
                "tool_call_latency_ms_p95": Metric("tool_call_latency_ms_p95", round(percentile(latencies, 95) or 0, 2), "ms", "lower"),
                "attempts": Metric("attempts", attempts, "requests", "neutral"),
            },
            details={"attempts": rows},
            message=f"{sum(bool(row['success']) for row in rows)} of {attempts} tool calls matched the required schema.",
        )


BUILTIN_QUALITY_CASES = [
    {"id": "arithmetic", "prompt": "Return only the number: 17 + 25", "match": "exact", "answers": ["42"]},
    {"id": "instruction", "prompt": "Return only the lowercase word requested: the color of a clear daytime sky.", "match": "exact", "answers": ["blue"]},
    {"id": "containment", "prompt": "In one short sentence, state which planet is known as the Red Planet.", "match": "contains", "answers": ["mars"]},
]


def load_quality_cases(path: str) -> list[dict[str, Any]]:
    if not path:
        return BUILTIN_QUALITY_CASES
    raw = Path(path).read_text(encoding="utf-8")
    if path.lower().endswith(".jsonl"):
        return [json.loads(line) for line in raw.splitlines() if line.strip()]
    parsed = json.loads(raw)
    if not isinstance(parsed, list):
        raise ValueError("Quality case file must contain a JSON array or JSONL objects")
    return parsed


class LlmQualityBenchmark(Benchmark):
    test_id = "llm-quality"
    name = "LLM deterministic task quality"

    def run(self, config: dict[str, Any]) -> BenchmarkResult:
        missing = require_llm(config, self)
        if missing:
            return missing
        settings = config["llm"]
        cases = load_quality_cases(str(config["llm_workload"].get("quality_cases_path", "")))
        rows: list[dict[str, Any]] = []
        started_at = utc_now()
        started = time.perf_counter()
        for case in cases:
            payload = {
                "model": settings["model"],
                "messages": [{"role": "user", "content": str(case["prompt"])}],
                "temperature": 0,
                "max_tokens": 64,
            }
            try:
                response, _ = post_json(
                    chat_url(str(settings["endpoint"])), payload, request_headers(settings), float(settings.get("timeout_seconds", 120))
                )
                content = str(response.get("choices", [{}])[0].get("message", {}).get("content", "")).strip()
                normalized = content.lower().strip().rstrip(".")
                answers = [str(answer).lower().strip().rstrip(".") for answer in case.get("answers", [])]
                match_type = case.get("match", "exact")
                passed = normalized in answers if match_type == "exact" else any(answer in normalized for answer in answers)
                rows.append({"id": case.get("id"), "passed": passed, "response": content, "error": None})
            except Exception as exc:
                rows.append({"id": case.get("id"), "passed": False, "response": "", "error": f"{type(exc).__name__}: {exc}"})
        accuracy = sum(bool(row["passed"]) for row in rows) / len(rows) if rows else 0
        return BenchmarkResult(
            test_id=self.test_id,
            name=self.name,
            status="pass" if accuracy == 1 else ("warn" if accuracy >= 0.8 else "fail"),
            started_at=started_at,
            duration_seconds=time.perf_counter() - started,
            metrics={
                "quality_accuracy": Metric("quality_accuracy", accuracy, "ratio", "higher"),
                "case_count": Metric("case_count", len(rows), "cases", "neutral"),
            },
            details={"cases": rows, "evaluation": "deterministic exact/contains matching"},
            message=f"{sum(bool(row['passed']) for row in rows)} of {len(rows)} quality cases passed.",
        )
