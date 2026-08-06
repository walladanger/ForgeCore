from __future__ import annotations

import copy
import json
from pathlib import Path
from typing import Any


ALLOWED_PHORONIX_PROFILES = {
    "pts/askap",
    "pts/blender",
    "pts/compress-7zip",
    "pts/llama-cpp",
    "pts/openssl",
    "pts/ramspeed",
    "pts/stream",
}

BLOCKED_PROFILE_TERMS = {
    "bonnie",
    "dbench",
    "disk",
    "filesystem",
    "fio",
    "fs-mark",
    "iozone",
    "postmark",
    "storage",
}

PROFILES: dict[str, dict[str, Any]] = {
    "smoke": {
        "description": "Fast machine health check without external software.",
        "tests": ["cpu", "memory"],
        "overrides": {"native": {"cpu_rounds": 16, "memory_mib": 64, "memory_repeats": 3}},
    },
    "hardware": {
        "description": "CPU and RAM performance plus enabled Phoronix CPU/RAM profiles.",
        "tests": ["cpu", "memory", "phoronix-hardware"],
    },
    "graphics": {
        "description": "Blender in-memory rendering and ASKAP compute, with GPU telemetry.",
        "tests": ["blender", "phoronix-graphics"],
    },
    "llm-smoke": {
        "description": "Four single-client requests to validate an OpenAI-compatible server.",
        "tests": ["llm-serving"],
        "overrides": {"llm_workload": {"requests": 4, "concurrency": [1], "max_output_tokens": 64}},
    },
    "llm-serving": {
        "description": "Closed-loop concurrency sweep for latency and throughput.",
        "tests": ["llm-serving", "llama-cpp"],
    },
    "llm-context": {
        "description": "Long-context scaling and repeated-prefix KV-cache proxy.",
        "tests": ["llm-context", "llm-cache"],
    },
    "llm-reliability": {
        "description": "Tool-call schema reliability and deterministic task quality.",
        "tests": ["llm-tools", "llm-quality"],
    },
    "diffusion": {
        "description": "OllamaDiffuser image-generation latency and warmup behavior.",
        "tests": ["ollamadiffuser"],
    },
    "soak": {
        "description": "Sustained in-memory CPU/RAM stability and thermal observation.",
        "tests": ["stability"],
    },
    "full": {
        "description": "Every enabled CPU, RAM, graphics, LLM, diffusion, and stability lane.",
        "tests": [
            "cpu",
            "memory",
            "phoronix-hardware",
            "blender",
            "phoronix-graphics",
            "llm-serving",
            "llm-context",
            "llm-cache",
            "llm-tools",
            "llm-quality",
            "llama-cpp",
            "ollamadiffuser",
            "stability",
        ],
    },
}


DEFAULT_CONFIG: dict[str, Any] = {
    "schema_version": 1,
    "output_dir": "forgebench-runs",
    "telemetry_interval_seconds": 1.0,
    "native": {
        "cpu_rounds": 128,
        "cpu_max_workers": 8,
        "memory_mib": 256,
        "memory_repeats": 8,
        "soak_seconds": 300,
        "max_gpu_temperature_c": 90,
    },
    "llm": {
        "endpoint": "http://127.0.0.1:8000/v1",
        "model": "",
        "api_key_env": "FORGEBENCH_API_KEY",
        "timeout_seconds": 120,
        "temperature": 0,
        "max_output_tokens": 128,
    },
    "llm_workload": {
        "requests": 20,
        "concurrency": [1, 2, 4, 8],
        "prompt": "Explain one practical way to make an LLM service reliable.",
        "max_output_tokens": 128,
        "context_tokens": [512, 2048, 8192],
        "context_requests": 3,
        "cache_requests": 4,
        "tool_requests": 10,
        "quality_cases_path": "",
    },
    "external": {
        "llama_cpp": {
            "enabled": False,
            "executable": "llama-bench",
            "model_path": "",
            "prompt_tokens": [128, 512, 2048],
            "generation_tokens": [128],
            "context_depth": [0, 4096],
            "gpu_layers": [0, 99],
            "repetitions": 3,
            "timeout_seconds": 3600,
            "extra_args": [],
        },
        "blender": {
            "enabled": False,
            "executable": "blender",
            "setup_url": "https://projects.blender.org/blender/blender/",
            "device": "GPU",
            "samples": 64,
            "resolution": 512,
            "timeout_seconds": 900,
        },
        "phoronix": {
            "enabled": False,
            "executable": "phoronix-test-suite",
            "php_executable": "php",
            "setup_url": "https://github.com/phoronix-test-suite/phoronix-test-suite/",
            "profiles": [
                "pts/openssl",
                "pts/compress-7zip",
                "pts/stream",
                "pts/ramspeed",
                "pts/askap",
            ],
            "timeout_seconds": 7200,
        },
        "ollamadiffuser": {
            "enabled": False,
            "endpoint": "http://127.0.0.1:8000/api/generate",
            "prompt": "A precision-machined copper robot on a neutral studio background",
            "width": 512,
            "height": 512,
            "steps": 20,
            "repetitions": 3,
            "timeout_seconds": 900,
        },
    },
    "rules": [
        {"test": "llm-serving", "metric": "success_rate", "op": ">=", "value": 0.99, "severity": "fail"},
        {"test": "llm-serving", "metric": "ttft_ms_p95", "op": "<=", "value": 2000, "severity": "warn"},
        {"test": "llm-tools", "metric": "tool_call_success_rate", "op": ">=", "value": 0.95, "severity": "warn"},
        {"test": "stability", "metric": "error_count", "op": "==", "value": 0, "severity": "fail"},
    ],
}


def deep_merge(base: dict[str, Any], update: dict[str, Any]) -> dict[str, Any]:
    merged = copy.deepcopy(base)
    for key, value in update.items():
        if isinstance(value, dict) and isinstance(merged.get(key), dict):
            merged[key] = deep_merge(merged[key], value)
        else:
            merged[key] = copy.deepcopy(value)
    return merged


def load_config(path: str | Path | None = None) -> dict[str, Any]:
    config = copy.deepcopy(DEFAULT_CONFIG)
    if path:
        config_path = Path(path)
        if not config_path.exists():
            raise FileNotFoundError(f"Configuration file not found: {config_path}")
        user_config = json.loads(config_path.read_text(encoding="utf-8"))
        if user_config.get("schema_version", 1) != 1:
            raise ValueError("Only configuration schema_version 1 is supported")
        config = deep_merge(config, user_config)
    validate_config(config)
    return config


def validate_config(config: dict[str, Any]) -> None:
    phoronix = config.get("external", {}).get("phoronix", {})
    for profile in phoronix.get("profiles", []):
        normalized = str(profile).lower().strip()
        if any(term in normalized for term in BLOCKED_PROFILE_TERMS):
            raise ValueError(f"Storage/filesystem benchmark is prohibited: {profile}")
        if normalized not in ALLOWED_PHORONIX_PROFILES:
            allowed = ", ".join(sorted(ALLOWED_PHORONIX_PROFILES))
            raise ValueError(f"Phoronix profile is not allowlisted: {profile}. Allowed: {allowed}")


def profile_config(config: dict[str, Any], profile: str) -> tuple[dict[str, Any], list[str]]:
    if profile not in PROFILES:
        raise KeyError(f"Unknown profile: {profile}")
    definition = PROFILES[profile]
    merged = deep_merge(config, definition.get("overrides", {}))
    return merged, list(definition["tests"])


def write_default_config(path: str | Path, overwrite: bool = False) -> Path:
    target = Path(path)
    if target.exists() and not overwrite:
        raise FileExistsError(f"Refusing to overwrite existing configuration: {target}")
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(json.dumps(DEFAULT_CONFIG, indent=2) + "\n", encoding="utf-8")
    return target


def sanitized_config(config: dict[str, Any]) -> dict[str, Any]:
    safe = copy.deepcopy(config)
    llm = safe.get("llm", {})
    llm.pop("api_key", None)
    return safe

