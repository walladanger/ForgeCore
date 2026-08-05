# Instructions For The Receiving LLM

Read this file completely before changing code.

## Your Role

You are receiving an existing, working Python package named ForgeCore Bench `0.1.0`. Your job is to install it, verify it, and integrate it into the user's ForgeCore or LLM server application. Do not restart the benchmark research and do not replace the working package with a new scaffold.

## Current State

The package already contains:

- An installable Python CLI named `forgebench`
- Native CPU, RAM, and stability benchmarks
- OpenAI-compatible LLM serving benchmarks
- TTFT, TPOT, end-to-end latency, token throughput, concurrency, context scaling, and repeated-prefix measurements
- Tool-call reliability and deterministic task-quality checks
- External adapters for `llama-bench`, Blender, Phoronix/OpenBenchmarking, ASKAP, and OllamaDiffuser
- NVIDIA GPU telemetry through `nvidia-smi`
- JSON result schema, release gates, scoring, and standalone HTML reports
- Nine passing automated tests

The source ZIP and wheel have already been built and clean-install tested.

## Non-Negotiable Scope Rules

1. Do not add disk, drive, storage, or filesystem performance benchmarks.
2. Do not add closed-source commercial benchmark suites.
3. Do not copy third-party benchmark source code or binaries into this package.
4. Keep third-party tools as separately installed executables or separately running APIs.
5. Do not add individual programmer credits unless redistribution of a dependency legally requires them.
6. Do not put API keys or tokens into configuration files or reports.
7. Do not use `shell=True` or unvalidated shell command strings for external tools.
8. Preserve the JSON schema version unless you intentionally introduce and document a migration.
9. Never claim a KV-cache hit from timing alone. Keep it labeled as a proxy unless server telemetry proves the hit.
10. Never claim completion without running tests and a smoke profile.

## Required Work Sequence

Perform these steps in order:

1. Extract the source ZIP or open the `forgecore-bench` directory.
2. Read `README.md`, `INSTALL.md`, `THIRD_PARTY_NOTICES.md`, and `docs/OPENCODE_HANDOFF.md`.
3. Inspect `pyproject.toml` and the `src/forgecore_bench` package.
4. Run all automated tests before editing.
5. Install the package in an isolated Python environment.
6. Run `forgebench doctor`.
7. Run `forgebench run --profile smoke`.
8. Confirm `run.json` and `report.html` were produced.
9. Only then integrate the CLI or Python API into ForgeCore.
10. Re-run tests and smoke verification after integration.

## Exact Verification Commands

Windows PowerShell from the extracted source directory:

```powershell
py -m venv .venv
.\.venv\Scripts\python.exe -m pip install .\forgecore_bench-0.1.0-py3-none-any.whl --no-deps --no-cache-dir
$env:PYTHONPATH = ".\forgecore-bench\src"
.\.venv\Scripts\python.exe -m unittest discover -s .\forgecore-bench\tests -v
.\.venv\Scripts\python.exe -m forgecore_bench doctor
.\.venv\Scripts\python.exe -m forgecore_bench run --profile smoke --output-dir .\verification-runs
```

Linux or macOS:

```bash
python3 -m venv .venv
./.venv/bin/python -m pip install ./forgecore_bench-0.1.0-py3-none-any.whl --no-deps --no-cache-dir
PYTHONPATH=./forgecore-bench/src ./.venv/bin/python -m unittest discover -s ./forgecore-bench/tests -v
./.venv/bin/python -m forgecore_bench doctor
./.venv/bin/python -m forgecore_bench run --profile smoke --output-dir ./verification-runs
```

Expected result: nine passing tests, a passing smoke run, and generated JSON/HTML files.

## Integration Interfaces

Preferred subprocess interface:

```text
forgebench run --profile <profile> --config <path> --json
```

The final stdout line is a JSON object containing:

```json
{
  "status": "pass",
  "score": 100.0,
  "run_json": "absolute/path/to/run.json",
  "report_html": "absolute/path/to/report.html"
}
```

Preferred Python interface:

```python
from forgecore_bench.config import load_config
from forgecore_bench.runner import run_profile

config = load_config("forgebench.json")
run, run_json, report_html = run_profile(config, "smoke")
```

Treat `run.json` as the durable machine-readable result. Treat `report.html` as the operator-facing artifact.

## Suggested ForgeCore Integration

Implement the following without changing benchmark semantics:

- A benchmark screen that lists profiles and readiness states
- A configuration screen for endpoint, model, output location, and external executable paths
- A run action that starts `forgebench` as a child process without a command shell
- Live display of progress lines
- A result screen that opens the generated report
- A history screen backed by stored `run.json` documents
- Clear `Needs setup` messaging for optional external tools
- Cancellation that terminates only the child benchmark process and preserves completed results

Do not block the application because an optional external benchmark is missing.

## Completion Criteria

You may report the integration complete only when all of the following are true:

- The original nine package tests pass
- The package installs in a clean environment
- The smoke profile passes
- The ForgeCore application can start at least one profile
- The application receives the machine-readable completion object
- The generated report can be opened from the application
- API keys are supplied only through environment variables or the application's secure secret store
- Missing optional tools are shown as setup requirements
- No excluded benchmark category has been introduced
- Modified files and verification output are summarized for the user

## Ready-To-Paste Prompt

Use the prompt below when giving this package to OpenCode, Codex, Claude Code, or another coding LLM:

```text
You are integrating an existing package named ForgeCore Bench 0.1.0 into my ForgeCore/LLM server application.

First, extract and inspect the supplied source package. Read HANDOFF_TO_LLM.md, INSTALL.md, README.md, THIRD_PARTY_NOTICES.md, and docs/OPENCODE_HANDOFF.md completely before editing anything.

The benchmark package already works. Do not recreate it or restart the research. Install it in an isolated environment, run all existing tests, run `forgebench doctor`, and run the `smoke` profile before making changes.

Integrate it using either the `forgebench run --profile <profile> --config <path> --json` subprocess interface or `forgecore_bench.runner.run_profile`. Preserve the result schema and generated HTML report.

Hard requirements:
- Never add disk, storage, drive, or filesystem performance benchmarks.
- Never add closed-source commercial benchmark suites.
- Keep llama.cpp, Blender, Phoronix/ASKAP, and OllamaDiffuser as separately installed third-party tools.
- Do not copy their binaries or source into ForgeCore.
- Do not add individual programmer credits unless a redistributed license legally requires them.
- Do not place API keys in JSON configuration or reports.
- Do not use shell=True.
- Keep repeated-prefix/KV-cache results labeled as a proxy unless direct server telemetry confirms cache hits.

Build a non-technical benchmark screen with profile selection, readiness status, run progress, results history, pass/warn/fail decisions, and a way to open the generated report. Missing optional tools must appear as `Needs setup` and must not crash or block unrelated profiles.

Do not claim completion until the original test suite passes, a clean installation succeeds, the smoke profile passes, and the host application can launch a run and read the generated completion JSON. At handoff, list changed files, commands run, test results, remaining setup requirements, and the exact path to a generated report.
```
