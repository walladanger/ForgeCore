# Architecture Overview

## Solution projects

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
```

## Architectural boundaries

- Core contains no platform-specific APIs.
- Hardware access lives in platform or GPU adapters.
- Runtime configuration lives in runtime adapters, but ForgeCore owns the control plane and can route to multiple managed backends.
- Agent configuration lives in agent adapters.
- UI consumes contracts and view models.
- SQLite and files live in Infrastructure.
- Configuration changes use transactions.
- Benchmarks reference immutable configuration snapshots.

## First vertical slice

```text
Mock telemetry provider
        ↓
Telemetry sampling service
        ↓
SQLite writer
        ↓
View model
        ↓
Avalonia dashboard card or settings data table
```

Build this before NVIDIA integration.
