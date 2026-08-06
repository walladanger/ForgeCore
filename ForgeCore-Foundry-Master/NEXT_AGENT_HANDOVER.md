# ForgeCore Foundry Next Agent Handover

Generated: 2026-08-06

## Start Here

This package contains the active ForgeCore Foundry project root. The current product is a .NET 8 / Avalonia desktop app plus a local ForgeCore Server proxy/control plane.

Read `CHATGPT_NEXT_TIME_README.md` first for the short restart brief.

Current stage: **Phase 4 cockpit implemented; in-app server runtime editor and GPU-rich reports at v0.2.6**.

Latest pushed checkpoint before the v0.2.1 local save:

```text
2cb5865 Make benchmark power sampling multi-GPU aware
```

Branch:

```text
opencode/phase-2-to-3
```

Primary entry points:

- `Launch-LCC.bat` starts the local stack.
- `Start-ForgeCore-Stack.ps1` starts ForgeCore Server and the Avalonia app.
- `src/Lcc.sln` is the solution.
- `src/Lcc.App` is the desktop app.
- `src/Lcc.ForgeCore.Server` is the local OpenAI-compatible ForgeCore Server.
- `tools/forgecore-bench-0.1.0-llm-handoff` contains the Python benchmark tool and existing run/report artifacts.

Current app identity:

```text
ForgeCore Foundry v0.2.6
```

Standing build/export rule:

- Bump the app version number before each saved app build.
- Put the app version in the app name/window title and .NET version metadata.
- Include the app version in every app-created export/log filename.
- Keep ForgeCore Bench app-launched output under a versioned folder.
- Create a Desktop shortcut for the exact new app version.

## Current State

The latest compiled thread context confirms the Monitor redesign, Phase 4 integration, dual-GPU benchmark power correction, and versioned-save policy.

Implemented:

- Monitor header zones:
  - Blue model/runtime detail strip.
  - Green dashboard profile/status strip.
  - Pink dashboard controls/export strip.
- Removed the large `Pause Diagnostics` button from the top-right and replaced it with a small icon control.
- Hardened top tab contrast so theme changes do not make `MONITOR`, `SAFE CONFIGURATION`, or `BENCHMARKS` unreadable.
- Top hardware panel grid:
  - CPU utilization
  - RAM utilization
  - GPU utilization
  - VRAM usage
  - GPU temperature
  - GPU power
  - GPU core clock
  - GPU memory clock
- Sensor panels support:
  - Hover details
  - Selected halo border state
  - Mini trend line
  - Gear/sensor/view/expand icon controls
  - Separate pop-out sensor detail window
- Added optional panels for:
  - LLM tokens/sec
  - LLM TTFT
  - ForgeCore request rate
  - Tokens/watt
  - Latest benchmark tokens/sec
- Added `TimeSeriesChart` with stacked lanes and per-lane y-scales for mixed units.
- Monitor chart panels now include:
  - Hardware utilization
  - GPU behavior
  - Live LLM inference
  - Benchmark history
- Added dashboard commands:
  - Add panel
  - Remove selected panel
  - Save profile
  - Export JSON profile
  - Export CSV metrics
  - Export real `.xlsx` workbook
  - Export simple PDF report
  - Toggle layout edit mode
- Added ForgeCore Server inference telemetry service and endpoint:
  - `GET /api/telemetry/inference/summary`
- Proxy telemetry tracks:
  - Active requests
  - Requests/min
  - Success/error rate
  - Time to first token
  - Total latency
  - Prompt/completion/total tokens

Additional completed work from the other project threads:

- ForgeCore Server is the local control plane on `http://127.0.0.1:5271`.
- The Benchmarks tab was redesigned for non-technical users: vertical test panels, selected-test detail rail, hover help, plain-language outcomes, active-panel glow, and in-app report viewing.
- The app no longer opens ForgeCore Bench HTML reports in Chrome by default; it has a native report popup with CSV/PDF export.
- Version `0.2.0` was the first explicit versioned save; this save bumps the app to `0.2.6`.
- Optional benchmark setup was expanded for Blender and Phoronix. Phoronix is sourced from `https://github.com/phoronix-test-suite/phoronix-test-suite/` and requires PHP CLI. Blender is sourced from `https://projects.blender.org/blender/blender/`; winget downloads may return HTTP 403 and require manual install.
- Commit `ff4e3d6` implemented the main Phase 4 cockpit work.
- Commit `2cb5865` fixed dual-GPU benchmark power attribution and added tests.
- Hardware validation in the later thread saw two RTX 3090 cards, 24,576 MiB each, and confirmed combined power parsing.
- Preserve local runtime edits in `src/Lcc.ForgeCore.Server/forgecore.json`; do not reset user-selected runtime/provider configuration just to clean the tree.
  - Output tokens/sec
  - Streaming vs non-streaming
  - Last model/runtime/request time
- Monitor polls the ForgeCore Server telemetry endpoint and benchmark history.
- Benchmark history appears in Monitor with latest tokens/sec, TTFT, energy Wh, cost, and best-run delta.

## Important Files Changed Recently

- `src/Lcc.App/Views/MainWindow.axaml`
  - Monitor header zones, sensor cards, chart panel layout, tab contrast fix.
- `src/Lcc.App/ViewModels/DashboardViewModel.cs`
  - Dashboard profile/export commands, live inference telemetry polling, benchmark history polling, sensor panel definitions, chart models.
- `src/Lcc.App/Controls/TimeSeriesChart.cs`
  - New axis-aware stacked-lane chart control.
- `src/Lcc.ForgeCore.Server/Services/InferenceTelemetryService.cs`
  - New rolling telemetry collector and summary model.
- `src/Lcc.ForgeCore.Server/Services/InferenceProxy.cs`
  - Proxy now captures request model/streaming shape, TTFT, latency, usage blocks, and streaming chunk estimates while preserving streaming response flow.
- `src/Lcc.ForgeCore.Server/Program.cs`
  - Registers telemetry service and maps `/api/telemetry/inference/summary`.
- `src/Lcc.App/Views/MainWindow.axaml.cs`
  - Existing sensor pop-out window and benchmark pop-out handlers.

## Build And Test

Use these commands from the project root:

```powershell
dotnet build src\Lcc.App\Lcc.App.csproj -p:UseAppHost=false -o .\artifacts\verify-build
dotnet build src\Lcc.ForgeCore.Server\Lcc.ForgeCore.Server.csproj -p:UseAppHost=false -o .\artifacts\verify-server-build
dotnet test src\Lcc.sln --no-restore
```

Last verified result:

- App build: passed, 0 warnings, 0 errors.
- ForgeCore Server build: passed, 0 warnings, 0 errors when built with `-p:UseAppHost=false -o .\artifacts\verify-server-build`.
- Solution tests: passed.

Note: a normal server build may fail to copy `ForgeCore.Server.exe` if the running local server process has the executable locked. Do not kill the user's running process unless they ask. Use the verification output command above.

## Runtime Flow

Default local endpoint:

```text
http://127.0.0.1:5271/v1
```

ForgeCore Server proxies OpenAI-compatible routes:

- `/v1/models`
- `/v1/chat/completions`
- `/v1/completions`
- `/v1/embeddings`

The desktop app polls:

- Hardware telemetry through `TelemetrySamplingService`.
- Ollama/model details through `OllamaRuntimeAdapter`.
- Codex install status through `CodexAgentAdapter`.
- ForgeCore live inference summary through `http://127.0.0.1:5271/api/telemetry/inference/summary`.
- Benchmark history through `BenchmarkService`.

## User Intent And Design Direction

The user wants ForgeCore to feel like a serious workstation telemetry cockpit, but understandable to non-technical users.

Design language requested:

- Panels within panels are acceptable and desired.
- Lots of visual graphs.
- Every technical metric should also imply plain-English meaning:
  - faster machine
  - faster RAM
  - more graphics
  - lower wait time
  - more efficient workstation
- Be verbose in hover/pop-out/expanded details.
- Do not invent unavailable metrics such as MFLOPS or tensor-core utilization.
- Derived metrics are allowed if clearly labeled:
  - tokens/watt
  - tokens/Wh
  - ms/token
  - context pressure proxy
  - compute pressure proxy

## Known Rough Edges / Next Work

- The Monitor layout is functional but not yet a true drag/drop grid editor.
- Gear/sensor/view icons currently expose tooltips and command surfaces, but not full settings dialogs/dropdowns yet.
- Export PDF is intentionally simple; it is a usable report, not a designed PDF template.
- Excel export is a real `.xlsx`, currently one summary sheet. Expand to multiple sheets:
  - dashboard summary
  - hardware samples
  - LLM request telemetry
  - benchmark history
- `TimeSeriesChart` currently renders stacked lanes and axes. Hover readout/crosshair is not implemented yet.
- Live inference token counting depends on OpenAI-compatible `usage` blocks. For streaming responses without usage, completion tokens are estimated from streamed content chunks.
- Tensor-specific metrics should remain derived/estimated unless real NVIDIA/NVML/DCGM counters are integrated.
- Profile save/load currently saves profile JSON and discovers names; full restoration of arbitrary saved layout details still needs a fuller implementation.
- The repository has been moved from `LLM-Control-Center-Starter-v1` into `ForgeCore-Foundry-Master` and that move has been committed and pushed. A clean checkout should show a clean working tree on `opencode/phase-2-to-3`.
- The Avalonia benchmark path still uses `OllamaBenchmarkRunner` directly. Migrate it to ForgeCore Server's OpenAI-compatible endpoint as part of Phase 4.

## User Screenshots / Problem Reports Addressed

Earlier screenshots showed:

- Benchmark result text overlapping a button.
- Benchmark history panel cut off with empty space.
- Tab/menu heading text disappearing under some themes.
- Monitor top right pause button occupying the wrong area.
- Need for blue/green/pink header zones.
- Need for 8 top hardware panels.
- Need for large line charts with time axes and meaningful y-axis units.
- Need to bring benchmark results into Monitor.

Most of this is now implemented. The next agent should focus on polish, interaction depth, hover/click details, and settings dialogs rather than rebuilding the skeleton.

## Packaging Notes

This handover zip intentionally excludes generated build output directories such as `bin`, `obj`, and `artifacts` to keep the archive portable and reasonably sized. The included solution can rebuild them.
