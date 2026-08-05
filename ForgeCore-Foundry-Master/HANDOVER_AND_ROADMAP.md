# LLM Control Center
## Combined Handover, Product Definition, and Roadmap

**Status:** Initial implementation handover  
**Primary platform:** Windows 11  
**Primary hardware:** One NVIDIA RTX 3090, with automatic multi-GPU discovery from the beginning  
**Primary control plane:** ForgeCore Server
**Default inference backend:** llama.cpp server; Ollama is optional
**Primary agent:** Codex desktop/CLI integration  
**UI framework:** Avalonia  
**Language:** C#  
**Framework:** .NET 8  
**Database:** SQLite  

---

# 1. Product vision

LLM Control Center will become a local-AI management and optimization platform.

It should:

- Detect hardware and runtimes.
- Monitor CPU, RAM, GPU, VRAM, temperatures, power, clocks, and storage.
- Detect active models and inference sessions.
- Configure supported runtimes and coding agents.
- Confirm that requested settings actually took effect.
- Benchmark models, runtimes, agents, and GPU arrangements.
- Compare performance before and after configuration changes.
- Track energy use and estimated cost.
- Support actual wall-power meters.
- Manage MCP servers and skills by profile.
- Recommend better configurations based on measured evidence.
- Roll back changes that fail validation.

The application should eventually have two commercial tiers:

## Free setup and connection application

- Hardware discovery
- Runtime discovery
- Agent discovery
- Guided setup
- Model storage selection
- Basic monitoring
- Connection tests
- Safe configuration wizard

## Paid optimization and control application

- Full dashboard
- Historical database
- Benchmark engine
- Profile management
- Energy/cost analysis
- Validation and rollback
- MCP and skill optimization
- Mixed-GPU testing
- Recommendation engine
- Session comparison
- Exportable support bundles

---

# 2. Core engineering rules

## 2.1 Never assume a setting worked

A setting is not considered active merely because:

- A config file was changed
- An environment variable was saved
- A process restarted
- A command returned exit code zero

Every configuration change must attempt to prove the effective value through:

- Runtime API readback
- Process environment inspection
- Effective configuration endpoint
- Health checks
- Model load behavior
- Runtime logs
- Smoke inference
- Benchmark evidence

The UI must distinguish:

```text
Requested
Saved
Effective
Verified
Unsupported
Unknown
Failed
Rolled back
```

## 2.2 Never apply unsafe hardware tuning in early phases

The application must not write:

- GPU voltage
- GPU clock offsets
- BIOS settings
- firmware
- fan curves
- driver settings
- CPU voltage
- memory timings

Read-only telemetry is allowed.

Software runtime configuration is allowed only through validated adapters.

## 2.3 Monitoring and configuration are separate systems

The monitor must continue working even if:

- Ollama is offline
- Codex is not installed
- A provider adapter fails
- A model is not loaded
- A configuration transaction fails

The configuration module must not depend on the dashboard being open.

All clients and new desktop features should target ForgeCore's stable OpenAI-compatible API. Provider-specific APIs belong behind ForgeCore adapters; Ollama must not be a required process or direct client dependency.

---

# 3. Initial product scope

## Phase 0 — Foundation

Build:

- Solution structure
- Core contracts
- Dependency injection
- Logging
- SQLite
- Configuration schema
- Unit tests
- Avalonia shell
- Windows/Linux platform separation
- CI-ready build scripts

Exit criteria:

- Solution builds on Windows
- Core project contains no Windows-specific APIs
- Tests run successfully
- App launches to a basic shell

## Phase 1 — Read-only monitoring and discovery

Build:

- CPU discovery
- RAM discovery
- Storage discovery
- All accessible NVIDIA GPU discovery
- GPU utilization
- VRAM usage
- temperatures
- clocks
- power telemetry
- PCIe link details where available
- basic graphs
- SQLite telemetry logging
- CSV export
- minimal pop-out widget
- Ollama process/API discovery
- active model discovery
- Codex installation/config discovery

Exit criteria:

- App handles zero, one, or multiple GPUs
- Each GPU has a stable device identity
- Metrics are timestamped
- Monitoring survives provider failure
- Basic widget works independently

## Phase 2 — Safe configuration

Build:

- Configuration transaction engine
- Backup
- Preflight
- Apply
- Restart
- Readback
- Health check
- smoke test
- rollback
- audit log
- profile management

Initial approved settings:

- Ollama model storage path
- context target
- keep-alive
- parallel request count
- visible GPU selection where supported
- local endpoint
- selected model
- Codex local/hosted profile

## Phase 3 — Benchmarking and power

Build:

- standard benchmark definitions
- benchmark runs
- immutable result storage
- before/after comparison
- confidence and variance
- wall-power adapter framework
- electricity rate profiles
- power, energy, and cost views
- 7-day history
- cost per session
- cost per million tokens

## Phase 4 — Provider and agent ecosystem

Runtimes:

- Ollama
- generic OpenAI-compatible endpoint
- Lemonade Server
- llama.cpp server
- LM Studio
- vLLM
- SGLang
- LocalAI
- Unsloth workflows

Agents:

- Codex
- OpenCode
- generic CLI agent
- Cursor where supported
- additional adapters through plugins

## Phase 5 — MCP and skills

Build:

- MCP inventory
- skill inventory
- per-profile assignment
- startup/handshake validation
- exposed-tool listing
- secret storage
- skill creator
- MCP starter project creator
- profile benchmark comparisons

## Phase 6 — Linux Mint and AMD

Build:

- Linux packaging
- `/proc` and `/sys` collectors
- systemd integration
- Linux NVIDIA
- AMD telemetry
- ROCm detection
- shared profile/database format
- platform capability matrix

---

# 4. Mixed-GPU strategy

The product must support mixed GPUs at three levels.

## Level 1 — Detect and monitor

Required from the beginning.

- Detect all GPUs.
- Track each card separately.
- Show vendor, model, VRAM, driver, PCIe link, and telemetry support.
- Allow user labels.
- Allow manual mapping overrides.
- Never automatically combine cards.

## Level 2 — Assign separate workloads

Recommended.

Examples:

- Main model on RTX 3090
- embeddings on RTX 4070
- vision model on RTX 2060
- display workload on GTX 1050
- reviewer agent on a secondary GPU

## Level 3 — Split one model across mixed GPUs

Experimental and runtime-dependent.

The app may configure supported options but must not claim universal compatibility.

Candidate methods:

- layer splitting
- pipeline parallelism
- tensor splitting
- manual proportions
- CPU offload comparison

The app’s job is not to invent a new distributed-inference engine.

Its job is to:

- detect capabilities
- configure supported runtimes
- benchmark topologies
- verify actual GPU placement
- compare results
- recommend the best measured arrangement
- roll back poor configurations

---

# 5. Benchmark philosophy

The benchmark engine must evaluate more than tokens per second.

A configuration is not better merely because it is faster.

The system must measure:

- speed
- responsiveness
- memory efficiency
- energy efficiency
- thermal behavior
- stability
- tool reliability
- coding-task success
- repeatability

Each result must include:

- model
- quantization
- runtime
- agent
- profile
- MCP collection
- skill collection
- operating system
- driver
- hardware
- temperatures
- clocks
- power source
- benchmark version
- changed parameters
- effective parameter readback
- completion status

---

# 6. Power and cost

Power data must be classified as:

- Actual wall power
- Device telemetry
- Estimated
- Unknown

Power-related views must make the following available for the current time range:

- power
- energy
- cost

The final UI control may be:

- dropdown
- tabs
- segmented button
- accordion
- context menu
- separate detail page

Do not lock this requirement to a literal toggle.

---

# 7. Profiles

A profile combines:

```text
Agent
Runtime
Model
Quantization
Context
GPU assignment
CPU offload
MCP collection
Skill collection
Project instruction template
Safety policy
Benchmark policy
```

Profiles must be versioned.

Changes must create immutable history.

---

# 8. Data ownership and privacy

- Logs remain local by default.
- Source code and prompts must not be uploaded without explicit permission.
- Secrets must use OS credential storage.
- Support bundles must show a preview before export.
- Sensitive fields must support redaction.
- Model files must never be deleted during provider removal unless explicitly selected.

---

# 9. Immediate coding order

1. Create solution.
2. Create Core and Contracts projects.
3. Define device identities.
4. Define metric descriptors and samples.
5. Define runtime, agent, and power adapter interfaces.
6. Define configuration transaction state machine.
7. Create Infrastructure project.
8. Create SQLite schema and migration mechanism.
9. Create Avalonia shell.
10. Create Windows platform project.
11. Add mock telemetry provider.
12. Display mock metrics in the shell.
13. Add unit tests.
14. Build and run.
15. Stop for review.

Do not begin NVIDIA integration until the mock pipeline is stable.

---

# 10. Handover rules for all future agents

Any agent must:

- Read this document first.
- Preserve C#, .NET, Avalonia, MVVM, and adapter separation.
- Avoid platform-specific code in Core.
- Add tests for new contracts and state transitions.
- Never add unsafe hardware writes without a formal scope change.
- Never claim a setting applied without verification.
- Record all assumptions.
- Update the handover when architecture changes.
- Keep zero-runtime and zero-GPU operation valid.
- Preserve user models and logs.
- Use feature flags for incomplete adapters.
- Avoid polishing the UI before the telemetry and validation pipeline is stable.
