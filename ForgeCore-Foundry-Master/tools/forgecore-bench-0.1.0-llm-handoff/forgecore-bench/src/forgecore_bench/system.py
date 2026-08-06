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


def find_php_executable(name_or_path: str = "php") -> str | None:
    resolved = find_executable(name_or_path)
    if resolved:
        return resolved
    candidates = [Path("C:/PHP/php.exe")]
    local_app_data = os.environ.get("LOCALAPPDATA")
    if local_app_data:
        packages = Path(local_app_data) / "Microsoft/WinGet/Packages"
        candidates.extend(packages.glob("PHP.PHP*_*/php.exe"))
    for candidate in candidates:
        if candidate.is_file():
            return str(candidate.resolve())
    return None


def find_blender_executable(name_or_path: str = "blender") -> str | None:
    resolved = find_executable(name_or_path)
    if resolved:
        return resolved
    candidates = []
    for root in (os.environ.get("ProgramFiles"), os.environ.get("ProgramFiles(x86)"), os.environ.get("LOCALAPPDATA")):
        if not root:
            continue
        base = Path(root)
        candidates.extend(base.glob("Blender Foundation/Blender */blender.exe"))
        candidates.extend(base.glob("Microsoft/WinGet/Packages/BlenderFoundation.Blender*/blender.exe"))
    for candidate in candidates:
        if candidate.is_file():
            return str(candidate.resolve())
    return None


def find_phoronix_executable(name_or_path: str = "phoronix-test-suite") -> str | None:
    resolved = find_executable(name_or_path)
    if resolved:
        return resolved
    bench_tools = Path(__file__).resolve().parents[4] / "external/phoronix-test-suite"
    candidates = [
        bench_tools / "phoronix-test-suite.bat",
        bench_tools / "phoronix-test-suite",
    ]
    for candidate in candidates:
        if candidate.is_file():
            return str(candidate.resolve())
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


def detect_gpu_vendor(name: str) -> str:
    normalized = name.lower()
    if "nvidia" in normalized or "geforce" in normalized or "quadro" in normalized or "rtx" in normalized:
        return "NVIDIA"
    if "amd" in normalized or "radeon" in normalized or "advanced micro devices" in normalized:
        return "AMD"
    if "intel" in normalized or "arc" in normalized or "iris" in normalized or "uhd graphics" in normalized:
        return "Intel"
    if "apple" in normalized:
        return "Apple"
    return "Unknown"


def query_windows_display_adapters() -> list[dict[str, Any]]:
    if os.name != "nt":
        return []
    powershell = find_executable("powershell.exe") or find_executable("pwsh.exe")
    if not powershell:
        return []
    command = (
        "Get-CimInstance Win32_VideoController | "
        "Select-Object Name,AdapterCompatibility,PNPDeviceID,AdapterRAM,DriverVersion,VideoProcessor | "
        "ConvertTo-Json -Compress"
    )
    result = run_process([powershell, "-NoProfile", "-NonInteractive", "-Command", command], timeout=10)
    if result.returncode != 0 or not result.stdout.strip():
        return []
    try:
        payload = json.loads(result.stdout)
    except json.JSONDecodeError:
        return []
    rows = payload if isinstance(payload, list) else [payload]
    adapters: list[dict[str, Any]] = []
    for row in rows:
        if not isinstance(row, dict):
            continue
        name = str(row.get("Name") or row.get("VideoProcessor") or "Unknown GPU").strip()
        vendor = str(row.get("AdapterCompatibility") or detect_gpu_vendor(name)).strip()
        adapters.append(
            {
                "name": name,
                "vendor": vendor if vendor else detect_gpu_vendor(name),
                "driver_version": row.get("DriverVersion"),
                "memory_total_bytes": row.get("AdapterRAM"),
                "pnp_device_id": row.get("PNPDeviceID"),
                "telemetry_provider": None,
                "source": "Win32_VideoController",
            }
        )
    return adapters


def query_linux_display_adapters() -> list[dict[str, Any]]:
    if not sys.platform.startswith("linux"):
        return []
    lspci = find_executable("lspci")
    if not lspci:
        return []
    result = run_process([lspci, "-mm"], timeout=10)
    if result.returncode != 0:
        return []
    adapters: list[dict[str, Any]] = []
    for line in result.stdout.splitlines():
        lower = line.lower()
        if "vga compatible controller" not in lower and "3d controller" not in lower and "display controller" not in lower:
            continue
        parts = [part.strip('"') for part in line.split('" "') if part]
        name = " ".join(parts[2:4]).strip() if len(parts) >= 4 else line
        adapters.append(
            {
                "name": name,
                "vendor": detect_gpu_vendor(name),
                "driver_version": None,
                "memory_total_bytes": None,
                "pnp_device_id": parts[0].strip('"') if parts else None,
                "telemetry_provider": None,
                "source": "lspci",
            }
        )
    return adapters


def query_macos_display_adapters() -> list[dict[str, Any]]:
    if sys.platform != "darwin":
        return []
    profiler = find_executable("system_profiler")
    if not profiler:
        return []
    result = run_process([profiler, "SPDisplaysDataType", "-json"], timeout=20)
    if result.returncode != 0:
        return []
    try:
        payload = json.loads(result.stdout)
    except json.JSONDecodeError:
        return []
    adapters: list[dict[str, Any]] = []
    for row in payload.get("SPDisplaysDataType", []):
        if not isinstance(row, dict):
            continue
        name = str(row.get("sppci_model") or row.get("_name") or "Unknown GPU")
        adapters.append(
            {
                "name": name,
                "vendor": detect_gpu_vendor(name),
                "driver_version": row.get("spdisplays_vendor"),
                "memory_total_bytes": None,
                "pnp_device_id": row.get("spdisplays_device-id"),
                "telemetry_provider": None,
                "source": "system_profiler",
            }
        )
    return adapters


def query_gpu_adapters(nvidia_gpus: list[dict[str, Any]] | None = None) -> list[dict[str, Any]]:
    telemetry_gpus = nvidia_gpus if nvidia_gpus is not None else query_nvidia()
    adapters: list[dict[str, Any]] = []
    nvidia_names = set()
    for gpu in telemetry_gpus:
        name = str(gpu.get("name") or "NVIDIA GPU")
        nvidia_names.add(name.lower())
        adapters.append(
            {
                "name": name,
                "vendor": "NVIDIA",
                "driver_version": gpu.get("driver_version"),
                "memory_total_bytes": int(float(gpu["memory.total"]) * 1024 * 1024) if isinstance(gpu.get("memory.total"), (int, float)) else None,
                "pnp_device_id": gpu.get("uuid"),
                "telemetry_provider": "nvidia-smi",
                "source": "nvidia-smi",
            }
        )

    platform_adapters = query_windows_display_adapters() or query_linux_display_adapters() or query_macos_display_adapters()
    for adapter in platform_adapters:
        name = str(adapter.get("name") or "").lower()
        if adapter.get("vendor") == "NVIDIA" and name in nvidia_names:
            continue
        adapters.append(adapter)
    return adapters


def collect_inventory() -> dict[str, Any]:
    memory = total_memory_bytes()
    gpus = query_nvidia()
    gpu_adapters = query_gpu_adapters(gpus)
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
        "gpu_adapters": gpu_adapters,
    }


def tool_readiness(config: dict[str, Any]) -> list[dict[str, Any]]:
    checks: list[dict[str, Any]] = []
    adapters = query_gpu_adapters()
    checks.append(
        {
            "name": "Universal GPU inventory",
            "enabled": True,
            "ready": bool(adapters),
            "location": None,
            "message": f"detected {len(adapters)} display adapter(s)" if adapters else "no display adapters detected by platform inventory",
        }
    )
    external = config.get("external", {})
    mappings = {
        "llama.cpp": external.get("llama_cpp", {}),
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
    blender = external.get("blender", {})
    blender_executable = str(blender.get("executable", "blender"))
    blender_resolved = find_blender_executable(blender_executable)
    checks.append(
        {
            "name": "Blender",
            "enabled": bool(blender.get("enabled")),
            "ready": bool(blender_resolved),
            "location": blender_resolved,
            "setup_url": blender.get("setup_url") or "https://projects.blender.org/blender/blender/",
            "message": "ready" if blender_resolved else "not installed or executable path is not configured",
        }
    )
    phoronix = external.get("phoronix", {})
    phoronix_executable = str(phoronix.get("executable", "phoronix-test-suite"))
    phoronix_resolved = find_phoronix_executable(phoronix_executable)
    php_executable = str(phoronix.get("php_executable", "php"))
    php_resolved = find_php_executable(php_executable)
    checks.append(
        {
            "name": "Phoronix Test Suite",
            "enabled": bool(phoronix.get("enabled")),
            "ready": bool(phoronix_resolved and php_resolved),
            "location": phoronix_resolved,
            "setup_url": phoronix.get("setup_url") or "https://github.com/phoronix-test-suite/phoronix-test-suite/",
            "message": (
                "ready"
                if phoronix_resolved and php_resolved
                else "Phoronix was found but PHP CLI is missing"
                if phoronix_resolved
                else "not installed or executable path is not configured"
            ),
        }
    )
    checks.append(
        {
            "name": "PHP CLI for Phoronix",
            "enabled": bool(phoronix.get("enabled")),
            "ready": bool(php_resolved),
            "location": php_resolved,
            "message": "ready" if php_resolved else "PHP CLI is required before Phoronix profiles can run",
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
