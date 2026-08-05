# ForgeCore Foundry - New Chat Phase 4 Handover

Generated: 2026-08-05

## Goal For The New Chat

Continue ForgeCore Foundry from **Phase 3 complete / Phase 4 kickoff** and finish the Phase 4 usability/polish push today.

The user is moving to a faster model and wants a decisive implementation session, not a long planning session. Read the files listed below, verify the repo is clean, then implement.

## Exact Repo To Use

Use the live GitHub copy:

```text
D:\GITHUB\ForgeCore
```

Active product root:

```text
D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master
```

GitHub:

```text
https://github.com/walladanger/ForgeCore
```

Branch:

```text
opencode/phase-2-to-3
```

Current known commit before this handover was created:

```text
a6ebb38 Add next session handover README
```

Also note the original working folder still exists:

```text
D:\ForgeCore Foundry
```

But the user wants every GitHub-backed live copy under `D:\GITHUB`, so prefer `D:\GITHUB\ForgeCore`.

## Read These First

From `D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master`:

1. `NEW_CHAT_PHASE4_HANDOVER.md`
2. `CHATGPT_NEXT_TIME_README.md`
3. `NEXT_AGENT_HANDOVER.md`
4. `README.md`
5. `docs/IMPLEMENTATION_STATUS.md`

Do not rebuild the skeleton. The app already exists.

## How The User Runs The App

For normal use, the only command/file the user should care about is:

```text
D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master\Launch-LCC.bat
```

Double-clicking it should start the local ForgeCore stack and the Avalonia app.

## Current Product State

ForgeCore Foundry is a .NET 8 / Avalonia desktop workstation control center plus a local ASP.NET Core ForgeCore Server.

Implemented:

- Safe configuration pipeline with preflight/apply/readback/health/smoke/commit/rollback.
- Profiles and audit log.
- SQLite persistence.
- Hardware telemetry dashboard.
- NVIDIA telemetry and power sampling via `nvidia-smi`.
- Benchmark runner, benchmark history, comparison, CSV export, power attribution, and cost estimates.
- ForgeCore Server local OpenAI-compatible endpoint.
- ForgeCore inference telemetry endpoint:
  - `GET /api/telemetry/inference/summary`
- Monitor dashboard with sensor panels, chart panels, benchmark history, inference telemetry, pop-out detail windows, and JSON/CSV/Excel/PDF export commands.

Current phase:

```text
Phase 3 complete / Phase 4 kickoff
```

## Important User Context

The user is installing a second graphics card. After hardware install, verify dual-GPU visibility before deeper GPU work:

```powershell
nvidia-smi
```

Then check whether the app currently shows all GPUs or only one. Dual-GPU support should become a first-class consideration for Monitor panels, benchmark attribution, and provider/runtime selection.

The user wants:

- A serious workstation telemetry cockpit.
- Dense, useful graphs.
- Plain-English meaning for technical metrics.
- Hover/pop-out details.
- Honest labels for derived/estimated metrics.
- No fake tensor/MFLOPS metrics unless real counters exist.
- Simple app launch instructions.

## Phase 4 Work Requested

Implement these actions:

1. Make the Monitor layout editor real:
   - Drag/drop panels.
   - Persisted layout restore.
   - Settings dialogs for gear/sensor/view controls.

2. Migrate the Avalonia benchmark path:
   - Move from direct `OllamaBenchmarkRunner` use.
   - Run through ForgeCore Server's OpenAI-compatible endpoint.
   - Preserve benchmark result/history behavior.

3. Expand exports:
   - Excel workbook with dashboard summary, hardware samples, LLM telemetry, benchmark history.
   - Designed PDF report instead of the current simple report.

4. Add `TimeSeriesChart` hover readout/crosshair:
   - Mouse tracking.
   - Nearest value readout.
   - Vertical crosshair.
   - Per-lane labels where possible.

5. Deepen Phase 4 provider/runtime support:
   - Better runtime registry UI.
   - Provider health detail.
   - Runtime switch validation.
   - Agent integration surfaces for Codex/OpenCode.

6. Keep tensor-core/MFLOPS-style metrics clearly labeled as unavailable unless real NVIDIA/NVML/DCGM counters are integrated.

## Recommended Attack Order

Use this order to get visible value fast:

1. Verify build/test baseline.
2. Verify dual-GPU state with `nvidia-smi`.
3. Implement chart hover/crosshair.
4. Implement layout persistence and basic panel settings dialogs.
5. Migrate benchmarks to ForgeCore endpoint.
6. Expand Excel/PDF exports.
7. Improve provider/runtime UI.
8. Run builds/tests.
9. Commit and push.
10. Refresh `D:\GITHUB` live copy if work happened elsewhere.

## Build/Test Commands

Run from:

```text
D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master
```

Commands:

```powershell
dotnet build src\Lcc.App\Lcc.App.csproj -p:UseAppHost=false -o .\artifacts\verify-build
dotnet build src\Lcc.ForgeCore.Server\Lcc.ForgeCore.Server.csproj -p:UseAppHost=false -o .\artifacts\verify-server-build
dotnet test src\Lcc.sln --no-restore
```

Known note:

A normal server build can fail if a running local server process has `ForgeCore.Server.exe` locked. Use the output-folder build command above. Do not kill the user's running process unless asked.

## Git Rules

Before coding:

```powershell
git status --short --branch
git pull --ff-only
```

After coding:

```powershell
git status --short --branch
dotnet build src\Lcc.App\Lcc.App.csproj -p:UseAppHost=false -o .\artifacts\verify-build
dotnet build src\Lcc.ForgeCore.Server\Lcc.ForgeCore.Server.csproj -p:UseAppHost=false -o .\artifacts\verify-server-build
dotnet test src\Lcc.sln --no-restore
git add -A
git commit -m "Implement Phase 4 cockpit improvements"
git push
```

## Prompt To Paste Into The New Chat

```text
We are continuing ForgeCore Foundry in D:\GITHUB\ForgeCore on branch opencode/phase-2-to-3. Read ForgeCore-Foundry-Master\NEW_CHAT_PHASE4_HANDOVER.md first, then CHATGPT_NEXT_TIME_README.md, NEXT_AGENT_HANDOVER.md, README.md, and docs\IMPLEMENTATION_STATUS.md. Current stage is Phase 3 complete / Phase 4 kickoff. Do not rebuild the skeleton. Implement the requested Phase 4 work today: Monitor drag/drop + persisted layout/settings dialogs, benchmark migration to ForgeCore Server endpoint, expanded Excel/PDF exports, TimeSeriesChart hover/crosshair, provider/runtime UI, and honest metric labels. First verify git status, pull, build/test baseline, and run nvidia-smi because a second GPU may now be installed. Use D:\GITHUB as the live GitHub copy location.
```
