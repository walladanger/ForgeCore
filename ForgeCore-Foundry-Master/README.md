# ForgeCore Foundry Master

## Current handoff

Read [CHATGPT_NEXT_TIME_README.md](CHATGPT_NEXT_TIME_README.md) first when reopening this project in ChatGPT or Codex.

Current stage: **Phase 4 cockpit implemented; versioned packaging/save pass in progress**.

Latest pushed checkpoint before this save:

```text
b3eb072 Add in-app server editor and GPU-rich reports
```

Branch:

```text
opencode/phase-2-to-3
```

## Master folder

This directory is the single product root for ForgeCore Foundry. All active source, tests, launchers, release artifacts, documentation, and supporting benchmark tools live below this folder.

Start the complete local stack by double-clicking `Launch-LCC.bat`. It starts ForgeCore Server, waits for its health endpoint, opens the local provider console, and then starts the Avalonia desktop application.

Current app identity:

```text
ForgeCore Foundry v0.2.6
```

Important locations:

- `CHATGPT_NEXT_TIME_README.md` — concise restart brief for the next ChatGPT session
- `NEXT_AGENT_HANDOVER.md` — detailed engineering handover
- `src/Lcc.sln` — complete .NET solution
- `src/Lcc.ForgeCore.Server` — standalone ForgeCore server and local web console
- `src/Lcc.App` — Avalonia desktop control center
- `tests` — automated .NET tests
- `artifacts` — packaged releases and development logs
- `tools/forgecore-bench-0.1.0-llm-handoff` — Python benchmark tool and existing runs
- `archive` — retained legacy transfer packages
- `HANDOVER_AND_ROADMAP.md` — product definition and engineering roadmap

## Purpose

ForgeCore Foundry is a C#/.NET control plane for monitoring, configuring, benchmarking, validating, and optimizing local inference servers and coding agents.

The current target is:

- Windows 11
- Dual NVIDIA RTX 3090 baseline, when both cards are visible to the driver
- Automatic detection of all accessible GPUs
- ForgeCore-owned inference server
- Ollama as an optional backend
- Codex desktop integration
- Basic CPU/RAM/GPU/VRAM monitoring
- Benchmark logging
- Safe configuration apply/readback/rollback
- Table-driven settings editing
- Rich monitor dashboard with pop-out sensor details
- Local OpenAI-compatible proxy endpoint

The architecture must remain ready for:

- Multiple NVIDIA GPUs
- Mixed GPUs
- AMD GPUs
- Linux Mint
- Additional runtimes
- Additional coding agents
- MCP and skill profiles
- External wall-power meters

## Versioned builds, logs, exports, and shortcuts

Every saved app build must carry a visible app version. When creating a new app version:

1. Bump the version number before saving the build.
2. Put the version number in the app name/window title and .NET app metadata.
3. Include the version number in every file created by app-side exports and logs.
4. Put ForgeCore Bench output launched by the app under a versioned output folder.
5. Create or update a Desktop shortcut for that exact app version.

For this build, app-side artifacts use the prefix:

```text
ForgeCoreFoundry-v0.2.6
```

Examples:

- `ForgeCoreFoundry-v0.2.6-dashboard-YYYYMMDD-HHMMSS.xlsx`
- `ForgeCoreFoundry-v0.2.6-benchmarks-export-YYYYMMDD-HHMMSS.csv`
- `ForgeCoreFoundry-v0.2.6-forgecore-report-YYYYMMDD-HHMMSS.pdf`
- `ForgeCoreFoundry-v0.2.6-forgecore-server.out.log`

## Optional benchmark providers

ForgeCore Bench supports optional external providers:

- Blender, from `https://projects.blender.org/blender/blender/`, for local Cycles render timing and GPU telemetry.
- Phoronix Test Suite, from `https://github.com/phoronix-test-suite/phoronix-test-suite/`, for allowlisted CPU, RAM, and graphics benchmark profiles.

Use this helper to attempt local setup:

```powershell
.\scripts\Setup-Optional-Benchmark-Providers.ps1
```

If Blender downloads are blocked by the upstream host, install Blender manually and rerun `forgebench doctor`. Phoronix on Windows also requires PHP CLI; the helper installs PHP 8.4 through winget and keeps the Phoronix checkout under `tools\external`, which is intentionally ignored by Git.

This is a standing project rule for future ForgeCore builds and for future app projects unless the user explicitly opts out.

## Themes

The Theme menu keeps ForgeCore JSON presets and can also import standard Windows `.theme` files. A Windows theme import reads the `[Control Panel\Colors]` palette, maps it into ForgeCore's app colors, applies it immediately, and saves it as a reusable ForgeCore preset.

## Technology

Use:

- C#
- .NET 8
- Avalonia UI
- MVVM
- SQLite
- Microsoft.Extensions.DependencyInjection
- Microsoft.Extensions.Logging
- xUnit
- System.Text.Json

Use **Visual Studio** as the IDE.

Do not build this in the Visual Basic programming language.

## Package contents

- `HANDOVER_AND_ROADMAP.md`
- `docs/METRICS_CATALOG.md`
- `docs/SAFETY_AND_VALIDATION.md`
- `docs/ARCHITECTURE.md`
- `prompts/FIRST_VISUAL_STUDIO_AI_PROMPT.md`
- `scripts/Setup-Development-Windows.ps1`

## Start here

1. Read `CHATGPT_NEXT_TIME_README.md`.
2. Read `NEXT_AGENT_HANDOVER.md`.
3. Read `docs/IMPLEMENTATION_STATUS.md`.
4. Open `src/Lcc.sln` in Visual Studio or build from PowerShell.
5. Continue Phase 4 polish/provider work. Do not rebuild the skeleton from scratch.

## Development setup

Open PowerShell in the extracted folder:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\scripts\Setup-Development-Windows.ps1
```

## Build and test

Run from this folder:

```powershell
dotnet build src\Lcc.App\Lcc.App.csproj -p:UseAppHost=false -o .\artifacts\verify-build
dotnet build src\Lcc.ForgeCore.Server\Lcc.ForgeCore.Server.csproj -p:UseAppHost=false -o .\artifacts\verify-server-build
dotnet test src\Lcc.sln --no-restore
```

## Current implementation milestone

The current milestone is Phase 4 cockpit implemented plus versioned save/release hygiene.

Already present:

- Buildable .NET 8 solution
- Avalonia desktop app
- ForgeCore local server/control plane
- Safe configuration transactions
- Profiles and audit log
- SQLite persistence
- Hardware telemetry dashboard
- Benchmark runner, summaries, history, power, and cost attribution
- Live inference telemetry endpoint
- JSON/CSV/Excel/PDF export surfaces
- Handover package and roadmap

Next work should improve interaction depth, persisted layouts, export quality, benchmark migration to the ForgeCore endpoint, and provider/agent ecosystem support. Do not implement unsafe GPU tuning or destructive runtime changes without explicit approval.

## Compiled thread context, 2026-08-06

Recent project threads establish the current source of truth:

- ForgeCore is the canonical local control plane and owns `http://127.0.0.1:5271`; Ollama is optional, not the app's required center.
- The master product folder is `D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master`; use `D:\GITHUB\ForgeCore` as the live GitHub copy.
- Phase 4 cockpit work is implemented: multi-GPU-aware dashboard aggregation, chart hover/crosshair, persisted panel ordering, settings dialogs, ForgeCore `/v1` benchmark path, multi-sheet Excel export, cleaner PDF report, runtime registry, provider health, runtime switch validation, and Codex/OpenCode integration surfaces.
- The latest dual-GPU correction is commit `2cb5865`: benchmark power attribution sums all visible NVIDIA GPU board-power readings instead of only GPU 0.
- A later hardware validation saw two RTX 3090 cards visible to NVIDIA tooling, each with 24,576 MiB VRAM, and confirmed combined board-power parsing.
- ForgeCore Bench has been verified from a clean wheel install; its app-side output directory is now versioned by default.
- The user wants every future saved app build to bump the version, include the version in app/export/log names, and create a matching Desktop shortcut for testing.
