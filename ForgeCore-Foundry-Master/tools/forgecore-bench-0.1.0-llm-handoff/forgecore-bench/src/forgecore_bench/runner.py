from __future__ import annotations

import json
import time
import uuid
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Callable

from . import __version__
from .benchmarks.base import Benchmark
from .benchmarks.external import BlenderBenchmark, LlamaCppBenchmark, OllamaDiffuserBenchmark, PhoronixBenchmark
from .benchmarks.llm import (
    LlmCacheBenchmark,
    LlmContextBenchmark,
    LlmQualityBenchmark,
    LlmServingBenchmark,
    LlmToolBenchmark,
)
from .benchmarks.native import CpuBenchmark, MemoryBenchmark, StabilityBenchmark
from .config import profile_config, sanitized_config
from .models import RunResult
from .report import write_report
from .scoring import apply_rules, overall_status, suite_score
from .system import collect_inventory


ProgressCallback = Callable[[str, str], None]


def utc_now() -> str:
    return datetime.now(timezone.utc).isoformat()


def registry() -> dict[str, Benchmark]:
    benchmarks: list[Benchmark] = [
        CpuBenchmark(),
        MemoryBenchmark(),
        StabilityBenchmark(),
        LlmServingBenchmark(),
        LlmContextBenchmark(),
        LlmCacheBenchmark(),
        LlmToolBenchmark(),
        LlmQualityBenchmark(),
        LlamaCppBenchmark(),
        BlenderBenchmark(),
        PhoronixBenchmark("hardware"),
        PhoronixBenchmark("graphics"),
        OllamaDiffuserBenchmark(),
    ]
    return {benchmark.test_id: benchmark for benchmark in benchmarks}


def run_profile(
    config: dict[str, Any],
    profile: str,
    *,
    progress: ProgressCallback | None = None,
) -> tuple[RunResult, Path, Path]:
    effective, test_ids = profile_config(config, profile)
    available = registry()
    unknown = [test_id for test_id in test_ids if test_id not in available]
    if unknown:
        raise KeyError(f"Profile references unknown benchmarks: {', '.join(unknown)}")
    run_id = str(uuid.uuid4())
    started_at = utc_now()
    started = time.perf_counter()
    host = collect_inventory()
    results = []
    for test_id in test_ids:
        benchmark = available[test_id]
        if progress:
            progress("start", benchmark.name)
        result = benchmark.execute(effective)
        results.append(result)
        if progress:
            progress(result.status, benchmark.name)
    rule_outcomes = apply_rules(results, effective.get("rules", []))
    status = overall_status(results)
    finished_at = utc_now()
    run = RunResult(
        schema_version="1.0",
        run_id=run_id,
        profile=profile,
        package_version=__version__,
        started_at=started_at,
        finished_at=finished_at,
        duration_seconds=time.perf_counter() - started,
        status=status,
        host=host,
        config=sanitized_config(effective),
        results=results,
        rule_outcomes=rule_outcomes,
        score=suite_score(results),
    )
    output_root = Path(str(effective.get("output_dir", "forgebench-runs"))).expanduser()
    run_dir = output_root / f"{started_at[:10]}_{run_id[:8]}_{profile}"
    run_dir.mkdir(parents=True, exist_ok=False)
    run_json = run_dir / "run.json"
    report_html = run_dir / "report.html"
    payload = run.to_dict()
    run_json.write_text(json.dumps(payload, indent=2, ensure_ascii=True) + "\n", encoding="utf-8")
    write_report(payload, report_html)
    return run, run_json, report_html

