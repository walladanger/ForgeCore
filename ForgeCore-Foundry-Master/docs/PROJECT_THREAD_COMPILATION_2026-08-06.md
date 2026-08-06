# ForgeCore Project Thread Compilation, 2026-08-06

This note compiles the active ForgeCore project context from the current task and the recent project tasks so future work starts from the freshest state.

## Canonical Locations

- Live GitHub copy: `D:\GITHUB\ForgeCore`
- Product root: `D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master`
- Branch: `opencode/phase-2-to-3`
- Current pre-save commit: `2cb5865 Make benchmark power sampling multi-GPU aware`
- Main launcher: `D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master\Launch-LCC.bat`

## Current App Version

- App name: `ForgeCore Foundry v0.2.1`
- File prefix: `ForgeCoreFoundry-v0.2.1`
- Previous explicit app save: `v0.2.0`

## Standing User Rule

Every saved app build must bump the app version number and include that version in:

- the app/window name
- .NET app metadata
- app-created export filenames
- app-created log filenames
- ForgeCore Bench output folders launched from the app
- the Desktop shortcut name

This rule should be applied to future ForgeCore builds and future app projects unless the user explicitly changes it.

## Implemented Project Arc

- ForgeCore became a local server/control plane, not an Ollama-only app.
- ForgeCore Server owns `http://127.0.0.1:5271` and exposes health, runtime management, telemetry, and an OpenAI-compatible `/v1` endpoint.
- The master product folder was consolidated under `ForgeCore-Foundry-Master`.
- The Benchmarks tab was redesigned for understandable testing: vertical test panels, plain-language outcomes, selected-test details, active glow feedback, expandable details, and clearer result lists.
- ForgeCore Bench reports now open in a native app popup with CSV/PDF export options instead of relying on Chrome.
- Visual benchmark signatures were added to make each benchmark type easier to recognize.
- The Monitor dashboard was redesigned into a workstation cockpit with model/runtime strip, profile/status strip, controls/export strip, eight hardware panels, stacked mixed-unit charts, hover/crosshair behavior, settings dialogs, panel ordering, profile persistence, and exports.
- App quick benchmarks were migrated to ForgeCore Server `/v1` via `ForgeCoreOpenAiBenchmarkRunner`.
- Runtime registry UI, provider health detail, validate/select switching, Codex surfaces, and OpenCode adapter were added.
- Dual-GPU dashboard handling is prepared; power and VRAM can aggregate across visible NVIDIA GPUs.
- Benchmark power attribution was fixed to sum all visible NVIDIA GPU board-power readings instead of reading only GPU 0.

## Hardware And Benchmark Notes

- Earlier threads saw one RTX 3090 visible while the second card was not yet exposed to NVIDIA tooling.
- The later Phase 4 continuation saw two RTX 3090 cards visible, each with 24,576 MiB VRAM.
- Live validation from that thread showed GPU 0 at 24.36 W, GPU 1 at 5.67 W, and ForgeCore combined reading at 30.03 W.
- ForgeCore Bench was installed from its wheel in a clean virtual environment in the current task and verified before app-side changes.
- Sampling calibration from the current task recommended a finest practical log interval of about 75 ms with higher tiers of 100, 150, 250, 300, 500, 1000, and 2000 ms.

## Latest Verification Known Before This Save

- Phase 4 app build: passed.
- Phase 4 ForgeCore Server build: passed.
- Solution tests after dual-GPU power fix: 37 passed.
- ForgeCore Bench package tests in the current task: 13 passed.
- ForgeCore Bench smoke profile in the current task: passed with score 100.
- Latest known standard smoke report from the current task:
  `D:\ForgeCore Foundry\ForgeCore-Foundry-Master\tools\forgecore-bench-0.1.0-llm-handoff\verification-runs\2026-08-05_4b2204a2_smoke\report.html`

## Cautions

- Preserve local runtime/provider edits in `src/Lcc.ForgeCore.Server/forgecore.json`.
- Do not fabricate tensor-core, MFLOPS, TOPS, or unavailable GPU counters.
- Do not rebuild the skeleton or replace the implementation.
- Use `D:\GITHUB\ForgeCore` as the live repo copy when it exists.
