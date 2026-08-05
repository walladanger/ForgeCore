# ForgeCore Bench

ForgeCore Bench is an installable, dependency-free Python package that runs hardware and LLM benchmarks, captures GPU telemetry when NVIDIA tooling is available, applies pass/fail gates, and creates a standalone HTML report.

It deliberately contains no storage or filesystem benchmarks.

## Start here

- Human installer: read `INSTALL.md` and follow the commands for your operating system.
- Another coding LLM: read `HANDOFF_TO_LLM.md` first, then `INSTALL.md`.
- OpenCode integration: read `docs/OPENCODE_HANDOFF.md` after installation succeeds.
- Do not redesign or replace the package before running its existing tests and smoke profile.

## Included benchmark lanes

| Lane | What it measures | Integration |
|---|---|---|
| Native CPU | Single-process and multi-process SHA-256 throughput and scaling | Included ForgeCore code |
| Native RAM | In-memory copy bandwidth and allocation health | Included ForgeCore code |
| LLM serving | TTFT, end-to-end latency, output throughput, success rate, concurrency scaling, long-context behavior, and a KV-cache reuse proxy | OpenAI-compatible HTTP API |
| Tool calls | Tool selection, JSON argument validity, and schema compliance | OpenAI-compatible HTTP API |
| Task quality | Exact/contains matching against built-in or custom JSON cases | OpenAI-compatible HTTP API |
| llama.cpp | Prompt processing, decode throughput, context depth, CPU/GPU offload, quantization, and multi-GPU settings | External `llama-bench` executable |
| Blender | Fixed, procedural Cycles scene rendered entirely in memory; reports render time and telemetry | External Blender executable |
| OllamaDiffuser | Image-generation end-to-end latency, images/minute, cold/warm behavior, and telemetry | External OllamaDiffuser REST API |
| ASKAP | CPU/GPU convolution and radio-astronomy compute kernels | External Phoronix/OpenBenchmarking profile |
| Phoronix CPU/RAM | OpenSSL, 7-Zip, STREAM, and RAMspeed profiles | External Phoronix Test Suite |
| Stability | Sustained in-memory CPU/RAM workload, crash/error detection, and thermal telemetry | Included ForgeCore code |

## Install

From the source folder:

```powershell
py -m pip install .
forgebench doctor
forgebench init
forgebench run --profile hardware
```

Or install the supplied wheel:

```powershell
py -m pip install forgecore_bench-0.1.0-py3-none-any.whl
```

Linux and macOS use `python3` in place of `py`.

For complete setup, external-tool configuration, verification, and troubleshooting instructions, see `INSTALL.md`.

## First LLM run

Start ForgeCore, vLLM, llama-server, Ollama, or another OpenAI-compatible server, then edit `forgebench.json` or use command-line overrides:

```powershell
forgebench run --profile llm-smoke --endpoint http://127.0.0.1:8000/v1 --model your-model
```

If the server requires an API key, set `FORGEBENCH_API_KEY`. Secrets are never written to result files.

## Commands

```text
forgebench init                  Create a documented configuration file
forgebench list                  Show profiles and benchmark descriptions
forgebench doctor                Check hardware and external-tool readiness
forgebench run --profile NAME    Run a profile and build JSON/HTML reports
forgebench report RUN_JSON       Rebuild an HTML report
forgebench serve PATH            View reports in a local browser
```

## Profiles

- `smoke`: inventory, short CPU check, short RAM check
- `hardware`: CPU, RAM, and enabled Phoronix CPU/RAM tests
- `graphics`: in-memory Blender render and enabled ASKAP GPU compute
- `llm-smoke`: small API test for TTFT and throughput
- `llm-serving`: concurrency sweep at 1, 2, 4, and 8 clients
- `llm-context`: context-length and repeated-prefix/KV-cache proxy tests
- `llm-reliability`: tool-call and task-quality tests
- `diffusion`: OllamaDiffuser API benchmark
- `soak`: sustained CPU/RAM stability test
- `full`: every enabled lane

External benchmarks are disabled until their executable or endpoint is configured. A missing optional benchmark is reported as `skipped`, not silently ignored.

## Third-party boundary

ForgeCore Bench does not copy, modify, bundle, or rebrand third-party benchmark code. Adapters launch a separately installed executable or call a separately running API. See `THIRD_PARTY_NOTICES.md` for the exact boundary and upstream licenses.

Model weights and benchmark datasets can have separate terms. The operator is responsible for choosing models and data they are allowed to use.

## OpenCode handoff

Upload the source ZIP or open this folder in OpenCode. `docs/OPENCODE_HANDOFF.md` contains the package map, extension points, and suggested first integration task.
