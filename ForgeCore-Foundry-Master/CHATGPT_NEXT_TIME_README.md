# ForgeCore Foundry - Read This Next Time In ChatGPT

Generated: 2026-08-05

## One-Line State

ForgeCore Foundry is at **Phase 3 complete / Phase 4 kickoff**. Safe configuration, telemetry, benchmarking, power/cost attribution, and the local ForgeCore Server control plane are in place. The next work should deepen Phase 4: provider/runtime integration, agent ecosystem hooks, interaction polish, and production-quality exports.

## Git State To Expect

- Repository: `https://github.com/walladanger/ForgeCore.git`
- Branch: `opencode/phase-2-to-3`
- Latest pushed commit at handoff: `3a96b46 Move ForgeCore Foundry to next stage`
- Prior important commits:
  - `cf78c76 Release app version 0.2.0 benchmarking suite`
  - `a309a6b Phase 4: cross-machine benchmark export/import (JSON bundles)`
- Working tree was clean and branch was synced with origin after the push.

## Product Shape

The active project root is this folder:

```text
ForgeCore-Foundry-Master
```

The product is a .NET 8 / Avalonia desktop workstation control center plus a local ASP.NET Core ForgeCore Server. The server owns a stable local OpenAI-compatible endpoint and can proxy local runtime traffic while collecting live inference telemetry.

Primary entry points:

- `Launch-LCC.bat` starts the local stack.
- `Start-ForgeCore-Stack.ps1` starts ForgeCore Server and the Avalonia app.
- `src/Lcc.sln` is the solution.
- `src/Lcc.App` is the desktop app.
- `src/Lcc.ForgeCore.Server` is the local OpenAI-compatible server/control plane.
- `tools/forgecore-bench-0.1.0-llm-handoff` contains the Python benchmark tool and run artifacts.

Default local endpoint:

```text
http://127.0.0.1:5271/v1
```

Important server routes:

- `/v1/models`
- `/v1/chat/completions`
- `/v1/completions`
- `/v1/embeddings`
- `/api/telemetry/inference/summary`

## What Is Implemented

Phase 2 safe configuration is implemented:

- Validated configuration descriptors.
- Preflight/apply/restart/readback/health/smoke/commit/rollback transaction pipeline.
- Ollama configuration handler.
- User-scope environment variable application.
- Windows process environment readback.
- Profiles.
- Audit log.
- SQLite persistence.
- Durable rollback of committed transactions.

Phase 3 benchmarking, power, and cost are implemented:

- Standard benchmark definitions.
- Ollama benchmark runner.
- NVIDIA power meter using `nvidia-smi`.
- Idle-baseline energy attribution.
- Cost estimation from electricity rate profiles.
- Benchmark series summaries.
- CSV export.
- Cross-run comparison verdicts.
- Benchmark history persistence.

ForgeCore Server 0.2 is implemented:

- ASP.NET Core self-hosted local control plane.
- Provider/runtime registry stored in JSON.
- Active runtime selection.
- Health checks.
- Managed runtime start/stop scaffolding.
- OpenAI-compatible proxy routes.
- Live inference telemetry service.
- Local web console assets.

Monitor/dashboard work is implemented:

- Blue/green/pink header zones.
- Eight top hardware panels.
- Optional LLM and benchmark metric panels.
- Stacked time-series chart control with per-lane y-scales.
- Hardware utilization, GPU behavior, live inference, and benchmark history chart panels.
- JSON, CSV, `.xlsx`, and simple PDF export commands.
- Sensor pop-out detail windows.
- Theme contrast fixes.

## Build And Test

Run from `ForgeCore-Foundry-Master`:

```powershell
dotnet build src\Lcc.App\Lcc.App.csproj -p:UseAppHost=false -o .\artifacts\verify-build
dotnet build src\Lcc.ForgeCore.Server\Lcc.ForgeCore.Server.csproj -p:UseAppHost=false -o .\artifacts\verify-server-build
dotnet test src\Lcc.sln --no-restore
```

Known note: a normal server build may fail to copy `ForgeCore.Server.exe` when the local server is already running and has the executable locked. Use the verification output path above. Do not kill the user's running server unless they ask.

## What To Do Next

Recommended next stage:

1. Make the Monitor layout editor real: drag/drop panels, persisted layout restore, settings dialogs for gear/sensor/view controls.
2. Migrate the Avalonia benchmark path from direct `OllamaBenchmarkRunner` use to the ForgeCore Server OpenAI-compatible endpoint.
3. Expand exports:
   - Excel workbook with dashboard summary, hardware samples, LLM telemetry, benchmark history.
   - Designed PDF report instead of the current simple report.
4. Add `TimeSeriesChart` hover readout/crosshair.
5. Deepen Phase 4 provider/runtime support:
   - Better runtime registry UI.
   - Provider health detail.
   - Runtime switch validation.
   - Agent integration surfaces for Codex/OpenCode.
6. Keep tensor-core/MFLOPS-style metrics clearly labeled as unavailable unless real NVIDIA/NVML/DCGM counters are integrated.

## User Preference Notes

The user wants ForgeCore to feel like a serious workstation telemetry cockpit that remains understandable to non-technical users.

Keep:

- Dense, useful graphs.
- Plain-English meaning attached to technical metrics.
- Hover/pop-out details that explain why a metric matters.
- Panels within panels where they help the cockpit feel rich.
- Real metrics first; clearly labeled derived estimates second.

Avoid:

- Rebuilding the skeleton from scratch.
- Unsafe hardware tuning.
- Pretending unavailable metrics are real.
- Resetting or reverting user work.

## Quick Prompt For The Next ChatGPT Session

Paste this at the start of the next session:

```text
We are working in D:\ForgeCore Foundry\ForgeCore-Foundry-Master on branch opencode/phase-2-to-3. Read CHATGPT_NEXT_TIME_README.md, NEXT_AGENT_HANDOVER.md, README.md, and docs/IMPLEMENTATION_STATUS.md first. The current state is Phase 3 complete / Phase 4 kickoff. Do not rebuild the skeleton. Continue with Phase 4 polish: Monitor layout persistence/settings dialogs, richer exports, ForgeCore endpoint migration for benchmarks, and provider/runtime integration. Verify with dotnet build/test commands from the README.
```
