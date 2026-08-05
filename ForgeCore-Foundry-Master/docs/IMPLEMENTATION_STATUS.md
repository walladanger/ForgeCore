# Implementation Status Report — ForgeCore Foundry

This document details the completed project setup, telemetry vertical slice, and the Phase 2/3 (safe configuration, profiles, audits, benchmarks, and power) implementations for the **LLM Control Center** application.

## ForgeCore Server 0.2

`Lcc.ForgeCore.Server` is a self-hosted ASP.NET Core control plane that runs without Ollama or any other provider. It owns the stable `http://127.0.0.1:5271/v1` endpoint, a JSON-backed provider registry, active-runtime selection, health checks, managed process start/stop, OpenAI-compatible request forwarding, and a local runtime settings data table. The published Windows x64 package is self-contained. Third-party runtime binaries and model weights are deliberately not bundled yet.

The Avalonia benchmark path still uses `OllamaBenchmarkRunner` directly and must be migrated to ForgeCore's OpenAI-compatible endpoint. This is a known transitional dependency, not the target architecture.

## Projects Created

The following projects have been structured and linked to [Lcc.sln](../src/Lcc.sln) inside the `src/` directory:
* **Lcc.Contracts**: Contains the standard schemas, DTOs, and interface definitions.
* **Lcc.Core**: Implements core logic and configuration models.
* **Lcc.Infrastructure**: Manages SQLite data storage via `Microsoft.Data.Sqlite`.
* **Lcc.Telemetry**: Implements background telemetry loops and provider managers.
* **Lcc.Configuration**: Manages configuration settings.
* **Lcc.Benchmarks**: Handles standard optimization benchmark execution.
* **Lcc.App**: The main Avalonia UI application.
* **Platform & GPU Projects**: Scaffold libraries (`Lcc.Platform.Windows`, `Lcc.Platform.Linux`, `Lcc.Gpu.Nvidia`, `Lcc.Gpu.Amd`).
* **Server, Adapters & Ecosystem**: Runnable control plane (`Lcc.ForgeCore.Server`); runtime/agent plugin placeholders (`Lcc.Runtime.Ollama`, `Lcc.Runtime.OpenAICompat`, `Lcc.Runtime.Lemonade`, `Lcc.Agent.Codex`, `Lcc.Agent.OpenCode`, `Lcc.Power`, `Lcc.PluginHost`).

The following test suites have been added inside the `tests/` directory:
* **Lcc.Core.Tests**: Tests core models and configurations.
* **Lcc.Telemetry.Tests**: Tests telemetry providers and background loops.
* **Lcc.Configuration.Tests**: Tests configuration transaction handler logic and transaction service behavior.
* **Lcc.Infrastructure.Tests**: Tests SQLite schema initialization and data persistence.
* **Lcc.Benchmarks.Tests**: Tests benchmark comparison validity/verdicts and the definition catalog.

---

## Phase 2 — Safe Configuration

Implemented in `Lcc.Configuration` and `Lcc.Infrastructure`:

* `ConfigurationSettingDescriptor` + `SettingValueType`: validated descriptors (integer ranges, enum values, model lists).
* `IConfigurationTransactionHandler` (expanded): preflight → apply → restart → readback → health → smoke → commit/rollback, plus backup/restore.
* `OllamaConfigurationHandler`: 7 settings (`num_parallel`, `keep_alive`, `models_path`, `host`, `visible_gpus`, `selected_model`, `context_length`). Runtime-affecting values are applied as **user-scope** environment variables; readback goes through the real process environment (PEB) where supported, falling back to user env. Health + smoke inference verified against the live Ollama API. Configurable base URL (used by hermetic tests).
* `ConfigurationTransactionService`: full pipeline with per-setting reports, rollback on any failure, transaction persistence, `GetRecentTransactionsAsync`, and `RollbackCommittedAsync` which re-applies a past committed transaction's recorded previous values through the full safety pipeline (persisted `PreviousValue` per report).
* `WindowsProcessEnvironmentReader` (`Lcc.Platform.Windows`): reads another process's environment via NtQueryInformationProcess PEB walk (x64).
* `ProfileService` + `ProfileDefinition` + `SettingSnapshot`: named profiles that capture/apply full setting snapshots.
* `AuditLogService` + `IAuditLog`: append-only audit of all configuration actions, including `rollback_committed` events.
* `AppDataStore` implements `IAppDataStore`: SQLite-backed persistence for transactions, profiles, audit entries, benchmark runs, and electricity rates.

## Phase 3 — Benchmarks, Power & Cost

Implemented in `Lcc.Benchmarks`:

* `BenchmarkDefinitionCatalog`: `std-short` / `std-medium` / `std-long` definitions.
* `OllamaBenchmarkRunner`: non-streaming `/api/generate` runs; measures tokens/s, TTFT, total duration; honest failure reporting.
* `NvidiaPowerMeter`: samples `nvidia-smi` at ~250 ms during a run; captures an idle-baseline probe first and reports avg/peak power, raw energy (Wh) and **attributed energy** above the idle baseline so cost reflects the workload, not whole-GPU idle draw.
* `BenchmarkService`: orchestrates runs, persists results (definition, model, settings snapshot, power source, cost), aggregates series stats (`Summarize`), and exports runs to CSV for cross-machine comparison (`ExportRunsToCsvAsync`). `RunSeriesAsync` supports an optional warm-up pass: a discarded tiny generation ("Hello", max 4 tokens, no power measurement) runs first so timed runs reflect steady-state throughput instead of the one-time model-load cost.
* `ElectricityRateService` + `ElectricityRateProfile`: per-kWh rate selection for cost estimation.
* `BenchmarkComparisonService`: compares two runs of the same definition/model/settings; verdicts `Improved` / `Regressed` / `NoMaterialChange`, with `Invalid` when validity guards fail.
* `NvidiaTelemetryProvider` extended to emit `gpu_temperature`, `gpu_power_watts`, `gpu_core_clock_mhz`, `gpu_memory_clock_mhz`.
* `BenchmarkRunResult` extended with `IdleBaselineWatts` / `AttributedEnergyWattHours`; `AppDataStore` migrates legacy databases via column-existence `ALTER TABLE`.

## Demo UI (Lcc.App)

* Three-tab main window: **MONITOR** (live CPU/RAM/GPU/VRAM/temp/power/clocks with sparkline histories), **SAFE CONFIGURATION** (settings editor, apply as transaction, profiles, audit log, clickable transaction history with durable rollback), **BENCHMARKS** (definitions, model, context length, keep-alive, runs to execute, warm-up toggle, active rate, run/results list with selectable run detail, compare last two, series summary, CSV export, lifetime totals).
* `DashboardViewModel`, `ConfigurationViewModel`, `BenchmarksViewModel`, `MainViewModel` (tab host), `Sparkline` control.
* Full DI wiring in `App.axaml.cs` (ForgeCore configuration handler, ForgeCore `/v1` benchmark runner, runtime/agent adapters, telemetry, persistence, and view models).

## Phase 4 Kickoff — Cockpit Polish

Implemented in the current Phase 4 pass:

* `TimeSeriesChart` hover readout, vertical crosshair, nearest-value markers, and per-lane mixed-unit labels.
* Monitor panel reorder controls, dashboard profile restore on startup, layout auto-save after panel add/remove/reorder, and settings dialogs for sensor/source/view controls.
* Multi-GPU-aware Monitor aggregation when `nvidia-smi` exposes multiple cards: utilization/clocks average, power and VRAM used sum, and temperature shows the hottest visible GPU. Missing GPU metrics remain unavailable rather than fabricated.
* Multi-GPU-aware benchmark power attribution: `NvidiaPowerMeter` sums real board-power counters for every visible NVIDIA GPU instead of silently using only GPU 0. Unsupported or unavailable rows remain excluded, and an entirely unavailable sample remains `Unknown`.
* App-stored quick benchmarks now run through ForgeCore Server's OpenAI-compatible `/v1` endpoint via `ForgeCoreOpenAiBenchmarkRunner`; existing benchmark history, comparison, power attribution, and cost estimation remain above the runner.
* Dashboard Excel export now writes separate sheets for dashboard summary, hardware samples, LLM telemetry, and benchmark history. The PDF export is a designed one-page cockpit report with explicit unavailable tensor/MFLOPS notes.
* Safe Configuration now includes a runtime registry UI with endpoint health detail, validate/select staging, and Codex/OpenCode integration status surfaces.

---

## Contracts & Types Created

The following core interfaces and model entities were defined in [Lcc.Contracts](../src/Lcc.Contracts):
* `DeviceIdentity`: Unique identifier schema for hardware components.
* `HardwareDevice`: Schema representing a device and its configuration.
* `MetricConfidence`: Enum tracking metric trustworthiness (`Actual`, `Reported`, `Inferred`, `Estimated`, `Unknown`).
* `MetricDescriptor`: Schema representing telemetry metadata attributes.
* `MetricSample`: Schema representing a single telemetry reading.
* `ITelemetryProvider`: Contract for telemetry collection.
* `IHardwareInventoryProvider`: Contract for device discovery.
* `ConfigurationChangeState`: Enum mapping setting transaction states.
* `ConfigurationChangeSet`: Model tracking requested configuration changes.
* `IRuntimeAdapter`, `IAgentAdapter`, `IPowerMeterAdapter`, `IConfigurationTransactionHandler` (Placeholder interfaces).

---

## Tests Created & Executed

* **`ConfigurationTests.TestConfigurationStatesExist`**: Assures that the change states list matches the requested enum.
* **`TelemetryTests.MockTelemetryProvider_ReturnsValidMetrics`**: Checks that simulated CPU, RAM, GPU, and VRAM ranges are properly bounded and timestamped.
* **`TelemetryTests.TelemetrySamplingService_Cancellation_StopsStreaming`**: Validates background loop cancellation stops callback streams.
* **`TelemetryTests.Test_NvidiaTelemetryProvider_Parser`**: Parses a 10-column `nvidia-smi` CSV line into utilization/VRAM/temp/power/clock samples.
* **`TelemetryTests.Test_OllamaRuntimeAdapter_OfflineTimeout`**: Verifies offline detection against an unreachable port (deterministic).
* **`DatabaseTests.SQLite_RoundTrip_Works`**: Confirms that database migrations initialize and samples round-trip successfully.
* **`DatabaseTests.AppDataStore_MigratesLegacyBenchmarkRunsSchema`**: Verifies legacy `BenchmarkRuns` tables gain the power-attribution columns and round-trip them.
* **`ConfigurationTransactionServiceTests`**: Preflight rejects invalid values and fails the transaction; unreachable runtime rolls back; audit entries recorded; descriptor validation; supported settings exposed.
* **`RollbackCommittedTests`**: previous values captured per apply; `RollbackCommittedAsync` restores immediately-prior values, rejects non-committed transactions, and persists the rollback transaction + audit event.
* **`BenchmarkComparisonTests`**: Same-context improved speed → `Improved`; regression → `Regressed`; different models/settings → `Invalid`; small delta → `NoMaterialChange`; catalog returns 3 standard definitions.
* **`NvidiaPowerMeterTests`**: Idle-baseline attribution yields energy below raw; no-probe keeps raw; no readings → `Unknown` source.
* **`BenchmarkService` tests**: `Summarize` computes avg/median/min/max and skips failed runs; CSV export writes header + rows; series warm-up fires a discarded tiny generation before timed runs.

All suites pass (37 tests total).

---

## Commands Run

```powershell
# Recreate solution
dotnet new sln -n Lcc -o src -f sln

# Setup references and dependencies
dotnet add src/Lcc.Infrastructure/Lcc.Infrastructure.csproj package Microsoft.Data.Sqlite
dotnet add src/Lcc.App/Lcc.App.csproj package Microsoft.Extensions.Logging.Console
dotnet add src/Lcc.App/Lcc.App.csproj package Microsoft.Extensions.Logging.Debug

# Verify build and run tests
dotnet build src/Lcc.sln
dotnet test src/Lcc.sln
```

---

## Known Warnings & Vulnerabilities

* `warning NU1903: Package 'SQLitePCLRaw.lib.e_sqlite3' 2.1.11 has a known high severity vulnerability`: This warning is a transitive dependency of the official `Microsoft.Data.Sqlite` library. This is non-blocking for local application development.

---

## Assumptions Made

1. **Local Database Storage**: Telemetry samples are persisted in `lcc.db` under the application execution folder `AppDomain.CurrentDomain.BaseDirectory`.
2. **Mock Framework Defaults**: The mock telemetry values are updated every second by default.

---

## Next Recommended Step

Proceed with end-to-end demo hardening: profile a full configuration transaction and a benchmark run against the live Ollama + RTX 3090 environment, then pursue remaining Phase 3/4 items (persisted benchmark history UI, per-run power attribution isolation, multiple-run averages, and cross-machine cost comparison).
