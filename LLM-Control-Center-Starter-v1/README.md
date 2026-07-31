# LLM Control Center — Starter Package v1

## Purpose

LLM Control Center is a C#/.NET desktop application for monitoring, configuring, benchmarking, validating, and optimizing local LLM runtimes and coding agents.

The first target is:

- Windows 11
- One NVIDIA RTX 3090
- Automatic detection of all accessible GPUs
- Ollama
- Codex desktop integration
- Basic CPU/RAM/GPU/VRAM monitoring
- Benchmark logging
- Safe configuration apply/readback/rollback
- Minimal pop-out performance widget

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

1. Read `HANDOVER_AND_ROADMAP.md`.
2. Read `docs/SAFETY_AND_VALIDATION.md`.
3. Run the development setup script.
4. Open Visual Studio.
5. Paste the entire contents of `prompts/FIRST_VISUAL_STUDIO_AI_PROMPT.md` into the Visual Studio AI assistant.
6. Require the assistant to stop after creating and building the initial scaffold.
7. Review the generated solution before allowing feature implementation.

## Development setup

Open PowerShell in the extracted folder:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\scripts\Setup-Development-Windows.ps1
```

## First implementation milestone

The first milestone is not a polished dashboard.

It is:

- A buildable solution
- Core contracts
- Hardware inventory models
- Telemetry sample models
- Configuration transaction models
- SQLite infrastructure
- Logging
- Unit tests
- Basic Avalonia shell
- Windows and Linux platform project separation

The first coding agent should not implement GPU tuning, model installation, runtime modification, or destructive operations.
