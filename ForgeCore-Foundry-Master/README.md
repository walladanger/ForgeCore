# ForgeCore Foundry Master

## Current handoff

Read [CHATGPT_NEXT_TIME_README.md](CHATGPT_NEXT_TIME_README.md) first when reopening this project in ChatGPT or Codex.

Current stage: **Phase 3 complete / Phase 4 kickoff**.

Latest pushed checkpoint at handoff:

```text
3a96b46 Move ForgeCore Foundry to next stage
```

Branch:

```text
opencode/phase-2-to-3
```

## Master folder

This directory is the single product root for ForgeCore Foundry. All active source, tests, launchers, release artifacts, documentation, and supporting benchmark tools live below this folder.

Start the complete local stack by double-clicking `Launch-LCC.bat`. It starts ForgeCore Server, waits for its health endpoint, opens the local provider console, and then starts the Avalonia desktop application.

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
- One NVIDIA RTX 3090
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

The current milestone is Phase 4 kickoff.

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
