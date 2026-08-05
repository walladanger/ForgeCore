# ForgeCore Bench Detailed Handover for OpenCode

## Purpose

This document hands off the current state of the `forgecore-bench` package and the work already completed in this workspace so OpenCode can continue from a verified baseline without redoing the setup or benchmark validation.

## Where We Are

The repository at `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench` is a working, installable Python package named `forgecore-bench` version `0.1.0`.

The package has already been inspected, exercised through its CLI, and run in both a lightweight smoke mode and a heavier comprehensive mode. The benchmark package itself is not being redesigned here; the current task state is verification and handoff preparation for the next integration step in OpenCode.

## What Has Been Done

### 1. Repository discovery and package identification

I inspected the top-level workspace and identified the actual package root as:

`D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench`

The package is a `src`-layout Python project with:

- `pyproject.toml`
- `README.md`
- `INSTALL.md`
- `HANDOFF_TO_LLM.md`
- `docs/OPENCODE_HANDOFF.md`
- `src/forgecore_bench/`
- `tests/`

### 2. Package metadata and entrypoint verification

I inspected `pyproject.toml` and confirmed:

- Package name: `forgecore-bench`
- Version: `0.1.0`
- Python requirement: `>=3.10`
- Console script entrypoint: `forgebench = forgecore_bench.cli:main`

I also inspected the CLI implementation in:

- `src/forgecore_bench/cli.py`
- `src/forgecore_bench/__main__.py`

The CLI supports the expected commands:

- `init`
- `list`
- `doctor`
- `run`
- `report`
- `serve`

### 3. Documentation review

I read the primary handoff and usage docs:

- `README.md`
- `HANDOFF_TO_LLM.md`
- `docs/OPENCODE_HANDOFF.md`

These docs establish the intended integration boundaries and guardrails:

- Do not add disk/storage/filesystem benchmarks
- Do not bundle third-party benchmark binaries or source
- Keep external tools as separate executables or APIs
- Do not place API keys in config files or reports
- Preserve the JSON schema and report contract
- Preserve repeated-prefix/KV-cache labeling as a proxy unless telemetry proves otherwise

### 4. CLI smoke validation

I validated the CLI in-place using `PYTHONPATH=src` and `py -m forgecore_bench`.

The following command succeeded:

```powershell
$env:PYTHONPATH='src'; py -m forgecore_bench list
```

This confirmed the package entrypoint is functional and the profiles/lanes can be enumerated from source without installation.

### 5. Smoke benchmark run

I ran the smoke profile successfully:

```powershell
$env:PYTHONPATH='src'; py -m forgecore_bench run --profile smoke
```

Observed result:

- `CPU compute` passed
- `RAM bandwidth` passed
- Overall status: `PASS`
- Score: `100.0`

Artifacts produced:

- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\forgebench-runs\2026-08-02_63d17490_smoke\run.json`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\forgebench-runs\2026-08-02_63d17490_smoke\report.html`

### 6. Heavy benchmark run

I ran the comprehensive `full` profile, which is the heaviest built-in profile available in this package.

The first attempt timed out at the shell timeout boundary before the process finished. That timeout was a tooling limit, not a benchmark failure. I then reran the same command with a longer timeout, and the profile completed successfully.

Successful command:

```powershell
$env:PYTHONPATH='src'; py -m forgecore_bench run --profile full
```

Observed result:

- `CPU compute` passed
- `RAM bandwidth` passed
- `CPU and RAM stability soak` passed
- Optional external lanes were skipped because the corresponding tools/endpoints were not configured on this machine
- Overall status: `PASS`
- Score: `100.0`

Artifacts produced:

- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\forgebench-runs\2026-08-02_594f2ee4_full\run.json`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\forgebench-runs\2026-08-02_594f2ee4_full\report.html`

## Current State Summary

At the time of this handover:

- The package is present and runnable from source
- The CLI is functional
- The `smoke` profile passes
- The `full` profile passes
- The optional external benchmark lanes are not configured on this machine and correctly report as `skipped`
- The package is already producing the expected JSON and HTML artifacts

This means the repository is at a stable verification stage, ready for OpenCode integration work or for whatever downstream ForgeCore wiring comes next.

## Important Observations

### Optional external tools are not configured

The `full` run showed the following lanes as skipped:

- Phoronix hardware profiles
- Blender Cycles in-memory render
- Phoronix graphics profiles
- LLM serving latency and throughput
- LLM context-length scaling
- LLM repeated-prefix cache proxy
- LLM tool-call reliability
- LLM deterministic task quality
- llama.cpp prompt and decode throughput
- OllamaDiffuser image-generation API

That skip behavior is expected when the relevant external executable or service is not configured. It is not a failure.

### The benchmark is not a web app

This package is a CLI benchmark orchestrator, not a browser-based application. “Run the app” in this context means invoking the `forgebench` CLI and generating benchmark artifacts.

### The timing timeout was environmental

The first heavy run was interrupted by the shell timeout after several lanes had already passed. That was not a code bug. The second run, with a longer timeout, completed normally.

## Files and Paths Worth Knowing

### Package root

- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench`

### Key docs

- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\README.md`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\INSTALL.md`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\HANDOFF_TO_LLM.md`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\docs\OPENCODE_HANDOFF.md`

### Key implementation files

- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\pyproject.toml`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\src\forgecore_bench\cli.py`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\src\forgecore_bench\runner.py`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\src\forgecore_bench\config.py`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\src\forgecore_bench\report.py`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\src\forgecore_bench\system.py`

### Test suite

- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\tests\`

### Generated runs

- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\forgebench-runs\2026-08-02_63d17490_smoke\`
- `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench\forgebench-runs\2026-08-02_594f2ee4_full\`

## What OpenCode Should Do Next

OpenCode should treat this package as verified and continue with integration work rather than re-litigating the benchmark design.

Recommended next steps:

1. Read this handover together with `HANDOFF_TO_LLM.md` and `docs/OPENCODE_HANDOFF.md`.
2. Decide where ForgeCore should store the config file and benchmark result history.
3. Wire the host application to call `forgebench run --profile <profile> --json` or the Python `run_profile` API.
4. Surface progress lines, final status, and report paths in the host UI.
5. Preserve `run.json` as the durable machine-readable output.
6. Preserve `report.html` as the operator-facing artifact.

## Constraints To Keep Respecting

- No disk, storage, drive, or filesystem benchmark additions
- No bundled third-party benchmark binaries or source copies
- No API keys in config files or generated reports
- No use of `shell=True`
- Keep repeated-prefix/KV-cache logic labeled as a proxy unless direct telemetry proves cache hits
- Keep optional external tools optional

## Suggested One-Line Status For Upstream

`forgecore-bench 0.1.0 is verified, the smoke and full profiles pass locally, and the package is ready for OpenCode integration into ForgeCore.`
