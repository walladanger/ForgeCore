You are the implementation agent for a new C#/.NET project called **LLM Control Center**.

Before writing any code, read these files in full:

1. `HANDOVER_AND_ROADMAP.md`
2. `docs/SAFETY_AND_VALIDATION.md`
3. `docs/ARCHITECTURE.md`
4. `docs/METRICS_CATALOG.md`
5. `README.md`

Your task in this first session is limited to creating the **initial solution scaffold and one mock telemetry vertical slice**.

Do not implement NVIDIA access, Ollama control, Codex configuration, model downloading, provider installation, GPU tuning, or destructive operations yet.

## Required technology

- C#
- .NET 8
- Avalonia UI
- MVVM
- SQLite
- Microsoft.Extensions.DependencyInjection
- Microsoft.Extensions.Logging
- xUnit
- System.Text.Json

Use nullable reference types and treat warnings seriously.

## Create this solution structure

```text
src/
├── Lcc.App
├── Lcc.Core
├── Lcc.Contracts
├── Lcc.Infrastructure
├── Lcc.Telemetry
├── Lcc.Configuration
├── Lcc.Benchmarks
├── Lcc.Platform.Windows
├── Lcc.Platform.Linux
├── Lcc.Gpu.Nvidia
├── Lcc.Gpu.Amd
├── Lcc.Runtime.Ollama
├── Lcc.Runtime.OpenAICompat
├── Lcc.Runtime.Lemonade
├── Lcc.Agent.Codex
├── Lcc.Agent.OpenCode
├── Lcc.Power
└── Lcc.PluginHost

tests/
├── Lcc.Core.Tests
├── Lcc.Telemetry.Tests
├── Lcc.Configuration.Tests
└── Lcc.Infrastructure.Tests
```

## Required contracts

Create minimal, compilable definitions for:

- `DeviceIdentity`
- `HardwareDevice`
- `MetricDescriptor`
- `MetricSample`
- `MetricSourceKind`
- `MetricConfidence`
- `TelemetryRequest`
- `ITelemetryProvider`
- `IHardwareInventoryProvider`
- `IRuntimeAdapter`
- `IAgentAdapter`
- `IPowerMeterAdapter`
- `ConfigurationChangeSet`
- `ConfigurationChangeState`
- `IConfigurationTransactionHandler`

Do not overdesign the contracts. Add XML documentation where it clarifies safety or units.

## Required vertical slice

Implement:

1. A mock telemetry provider producing:
   - CPU utilization
   - RAM utilization
   - GPU utilization
   - VRAM utilization

2. A telemetry sampling service that:
   - accepts cancellation
   - does not block the UI thread
   - timestamps samples
   - supports a configurable interval

3. SQLite persistence:
   - one initial migration
   - metric descriptors
   - metric samples
   - device identities

4. A basic Avalonia shell:
   - application title
   - four simple metric cards
   - current value only
   - no visual polish
   - no complex charting
   - no tuning controls

5. Unit tests:
   - mock provider returns valid units
   - samples have timestamps
   - cancellation stops streaming
   - SQLite round-trip works
   - configuration state enum has expected states

## Dependency rules

- `Lcc.Core` must not reference Windows-specific or Linux-specific projects.
- `Lcc.Contracts` must remain lightweight.
- `Lcc.App` may reference Core, Contracts, Telemetry, and Infrastructure.
- Platform and provider projects may reference Contracts/Core.
- Do not allow circular references.

## Deliverables

At the end:

1. Build the entire solution.
2. Run all tests.
3. Launch the Avalonia app.
4. Fix all compile and test failures.
5. Create `docs/IMPLEMENTATION_STATUS.md` listing:
   - projects created
   - contracts created
   - tests created
   - commands run
   - known warnings
   - assumptions
   - next recommended step

## Stop condition

Stop after the scaffold and mock telemetry vertical slice are complete and verified.

Do not continue into real hardware collection without explicit approval.

Before editing, give me a concise implementation plan and identify any missing prerequisite that would block the scaffold.
