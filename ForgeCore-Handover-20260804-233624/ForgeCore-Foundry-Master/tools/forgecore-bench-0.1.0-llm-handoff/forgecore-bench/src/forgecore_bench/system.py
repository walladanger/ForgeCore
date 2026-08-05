from __future__ import annotations

import ctypes
import json
import os
import platform
import shutil
import socket
import subprocess
import sys
from pathlib import Path
from typing import Any
from urllib.parse import urlparse


CREATE_NO_WINDOW = 0x08000000 if os.name == "nt" else 0


def run_process(
    args: list[str],
    *,
    timeout: float | None = None,
    env: dict[str, str] | None = None,
    cwd: str | Path | None = None,
) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        args,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        timeout=timeout,
        env=env,
        cwd=cwd,
        shell=False,
        creationflags=CREATE_NO_WINDOW,
        check=False,
    )


def find_executable(name_or_path: str) -> str | None:
    candidate = Path(name_or_path).expanduser()
    if candidate.is_file():
        return str(candidate.resolve())
    found = shutil.which(name_or_path)
    if found:
        return found
    if name_or_path.lower() in {"nvidia-smi", "nvidia-smi.exe"} and os.name == "nt":
        common = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "NVIDIA Corporation/NVSMI/nvidia-smi.exe"
        if common.is_file():
            return str(common)
    return None


def total_memory_bytes() -> int | None:
    if os.name == "nt":
        class MemoryStatus(ctypes.Structure):
            _fields_ = [
                ("dwLength", ctypes.c_ulong),
                ("dwMemoryLoad", ctypes.c_ulong),
                ("ullTotalPhys", ctypes.c_ulonglong),
                ("ullAvailPhys", ctypes.c_ulonglong),
                ("ullTotalPageFile", ctypes.c_ulonglong),
                ("ullAvailPageFile", ctypes.c_ulonglong),
                ("ullTotalVirtual", ctypes.c_ulonglong),
                ("ullAvailVirtual", ctypes.c_ulonglong),
                ("sullAvailExtendedVirtual", ctypes.c_ulonglong),
            ]

        status = MemoryStatus()
        status.dwLength = ctypes.sizeof(status)
        if ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(status)):
            return int(status.ullTotalPhys)
        return None
    if hasattr(os, "sysconf"):
        try:
            return int(os.sysconf("SC_PAGE_SIZE") * os.sysconf("SC_PHYS_PAGES"))
        except (ValueError, OSError, TypeError):
            pass
    if sys.platform == "darwin":
        result = run_process(["sysctl", "-n", "hw.memsize"], timeout=5)
        if result.returncode == 0:
            return int(result.stdout.strip())
    return None


def cpu_model() -> str:
    model = platform.processor().strip()
    if model:
        return model
    if sys.platform.startswith("linux"):
        try:
            for line in Path("/proc/cpuinfo").read_text(encoding="utf-8", errors="replace").splitlines():
                if line.lower().startswith("model name"):
                    return line.split(":", 1)[1].strip()
        except OSError:
            pass
    if sys.platform == "darwin":
        result = run_process(["sysctl", "-n", "machdep.cpu.brand_string"], timeout=5)
        if result.returncode == 0:
            return result.stdout.strip()
    return "Unknown CPU"


NVIDIA_FIELDS = [
    "index",
    "name",
    "uuid",
    "driver_version",
    "memory.total",
    "memory.used",
    "utilization.gpu",
    "temperature.gpu",
    "power.draw",
    "clocks.sm",
]


def query_nvidia() -> list[dict[str, Any]]:
    executable = find_executable("nvidia-smi")
    if not executable:
        return []
    result = run_process(
        [executable, f"--query-gpu={','.join(NVIDIA_FIELDS)}", "--format=csv,noheader,nounits"],
        timeout=10,
    )
    if result.returncode != 0:
        return []
    records: list[dict[str, Any]] = []
    for line in result.stdout.splitlines():
        values = [part.strip() for part in line.split(",")]
        if len(values) != len(NVIDIA_FIELDS):
            continue
        record: dict[str, Any] = dict(zip(NVIDIA_FIELDS, values))
        for field in ("index", "memory.total", "memory.used", "utilization.gpu", "temperature.gpu", "clocks.sm"):
            try:
                record[field] = float(record[field])
            except (TypeError, ValueError):
                record[field] = None
        try:
            record["power.draw"] = float(record["power.draw"])
        except (TypeError, ValueError):
            record["power.draw"] = None
        records.append(record)
    return records


def collect_inventory() -> dict[str, Any]:
    memory = total_memory_bytes()
    gpus = query_nvidia()
    return {
        "hostname": platform.node(),
        "os": platform.platform(),
        "architecture": platform.machine(),
        "python": platform.python_version(),
        "cpu": {
            "model": cpu_model(),
            "logical_cores": os.cpu_count(),
        },
        "ram": {
            "bytes": memory,
            "gib": round(memory / (1024**3), 2) if memory else None,
        },
        "gpus": gpus,
    }


def tool_readiness(config: dict[str, Any]) -> list[dict[str, Any]]:
    checks: list[dict[str, Any]] = []
    external = config.get("external", {})
    mappings = {
        "llama.cpp": external.get("llama_cpp", {}),
        "Blender": external.get("blender", {}),
        "Phoronix Test Suite": external.get("phoronix", {}),
    }
    for name, settings in mappings.items():
        configured = bool(settings.get("enabled"))
        executable = str(settings.get("executable", ""))
        resolved = find_executable(executable) if executable else None
        checks.append(
            {
                "name": name,
                "enabled": configured,
                "ready": bool(resolved),
                "location": resolved,
                "message": "ready" if resolved else "not installed or executable path is not configured",
            }
        )
    diffusion = external.get("ollamadiffuser", {})
    diffusion_endpoint = str(diffusion.get("endpoint", ""))
    diffusion_reachable = endpoint_reachable(diffusion_endpoint) if diffusion_endpoint else False
    checks.append(
        {
            "name": "OllamaDiffuser API",
            "enabled": bool(diffusion.get("enabled")),
            "ready": diffusion_reachable,
            "location": diffusion_endpoint or None,
            "message": "endpoint is reachable" if diffusion_reachable else "endpoint is configured but not reachable",
        }
    )
    checks.append(
        {
            "name": "NVIDIA telemetry",
            "enabled": True,
            "ready": bool(find_executable("nvidia-smi")),
            "location": find_executable("nvidia-smi"),
            "message": "ready" if find_executable("nvidia-smi") else "optional; NVIDIA tooling was not detected",
        }
    )
    return checks


def endpoint_reachable(endpoint: str, timeout: float = 0.5) -> bool:
    try:
        parsed = urlparse(endpoint)
        if not parsed.hostname:
            return False
        port = parsed.port or (443 if parsed.scheme == "https" else 80)
        with socket.create_connection((parsed.hostname, port), timeout=timeout):
            return True
    except (OSError, ValueError):
        return False


def json_for_log(value: Any) -> str:
    return json.dumps(value, sort_keys=True, separators=(",", ":"), ensure_ascii=True)
