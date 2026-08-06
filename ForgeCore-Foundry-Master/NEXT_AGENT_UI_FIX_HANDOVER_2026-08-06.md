# ForgeCore Foundry UI Fix Handover, 2026-08-06

## Purpose

This handover captures the Monitor chart/dialog polish requested from the screenshot named:

`C:\Users\Desktop\OneDrive\Pictures\Codex Image Aug 6, 2026, 03_06_45 PM FIXED.jpg`

The active app version after the follow-up optional-provider pass is:

```text
ForgeCore Foundry v0.2.6
```

The live repository is:

```text
D:\GITHUB\ForgeCore
```

The product root is:

```text
D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master
```

## User Requirements From Screenshot

The user highlighted these issues:

1. Chart tooltip/dialog is too small.
2. Tooltip/dialog has an unwanted visible border around the actual box.
3. Tooltip/dialog needs more context and detail.
4. Tooltip/dialog should feel like smoky black glass: semi-transparent black with blur/see-through behavior.
5. Chart bottom axis needs real chronological time as the larger/primary scale.
6. Existing relative labels such as `-60s`, `-45s`, `-30s`, `now` should remain as a secondary smaller scale.
7. Benchmark History chart has lanes such as energy and cost that cannot share one y-axis with tokens/sec or TTFT.
8. Line graph panels need an open-to-new-window button.
9. Line graph panels need settings controls that actually change what data is displayed.
10. Existing chart settings/source/view buttons should stop being decorative.
11. Small sensor-card source/view/settings controls need to save visible state better.
12. Local warning threshold behavior is not important right now and should not be emphasized.
13. Create a new Desktop shortcut for the updated app version.

## Implemented In v0.2.2

### Chart Time Axis

`TimeSeriesChart` now renders a two-line x-axis:

- Primary, larger line: actual chronological clock time with seconds, such as `3:06:45 PM`.
- Secondary, smaller line: relative labels such as `-60s`, `-45s`, `-30s`, `-15s`, `now`.

The chart still keeps relative time for quick recent-window reasoning while making real-world log correlation visible.

### Chart Y-Axis Readability

`TimeSeriesChart` now reserves a wider left y-axis label area and gives the x-axis more vertical room.

This helps mixed-unit panels such as Benchmark History:

- `tok/s`
- `TTFT ms`
- `Energy Wh`
- `Cost USD`

Each lane still has its own independent y-scale. Do not collapse these into one vertical scale.

### Smoky Glass Tooltip

Monitor chart hover tooltips in `MainWindow.axaml` were changed to:

- wider layout
- no border
- semi-transparent smoky black background
- richer context text
- lane summary
- explicit note that chronological time is primary and relative time remains secondary
- explicit note that mixed units keep independent y-scales

Avalonia tooltips cannot guarantee true per-pixel backdrop blur on every platform, but the app now uses the smoky translucent surface. Separate chart/settings windows use Avalonia blur/acrylic transparency hints.

### Chart Controls

Chart panels now have four controls:

- Gear: chart settings/time-scale behavior.
- Lightning/source: choose visible chart data lanes.
- View: switch view mode.
- Expand: open chart in a larger separate window.

Handlers added in `MainWindow.axaml.cs`:

- `DashboardChartSettings_Click`
- `DashboardChartSensorSource_Click`
- `DashboardChartView_Click`
- `DashboardChartExpandWindow_Click`

New window:

- `DashboardChartWindow`

New settings mode enum:

- `DashboardChartSettingsMode`

### Functional Chart Settings

`DashboardChartPanel` now stores:

- all available lanes
- currently visible lanes
- `ShowChronologicalTime`
- `ViewMode`
- lane summary text

The chart source/settings dialog can now actually hide/show lanes. The view dialog can switch to:

- `stacked lanes`
- `all lanes`
- `primary lane only`

`primary lane only` is useful when a small-magnitude lane such as cost or energy needs to be inspected without visual crowding.

### Sensor Card Controls

Small sensor panel dialogs were enlarged and made more contextual. The warning-threshold controls were removed from the visible dialog because the user said that path is not important right now and it was not meaningfully functional.

The sensor/source dialog now saves the visible source label immediately instead of only storing an unused override.

### Versioning

The app was bumped from `v0.2.1` to `v0.2.2` across:

- `AppVersion.cs`
- app project metadata
- assembly name
- file/product description
- manifest version
- main window title
- server health version
- launcher title
- versioned export/log prefix
- README/handover docs

The versioned app executable should publish as:

```text
ForgeCoreFoundry-v0.2.6.exe
```

## Added In v0.2.3

The user provided the official Phoronix and Blender source links and asked to add them and recompile:

- Phoronix Test Suite: `https://github.com/phoronix-test-suite/phoronix-test-suite/`
- Blender: `https://projects.blender.org/blender/blender/`

Changes made:

- ForgeCore Bench now discovers a local Phoronix checkout under `tools\external\phoronix-test-suite`.
- ForgeCore Bench now detects PHP CLI separately because Phoronix on Windows requires it.
- The Phoronix runner now sets `PHP_BIN` before calling `phoronix-test-suite.bat`.
- ForgeCore Bench now has Blender common-path detection for installed Blender binaries.
- `forgebench doctor` now prints resolved locations and setup URLs for missing optional providers.
- Added `scripts\Setup-Optional-Benchmark-Providers.ps1` to install PHP, clone/update Phoronix, and attempt Blender installation.
- `tools\external` is ignored by Git so vendor checkouts/binaries stay local.

Observed machine state:

- PHP 8.4 installed successfully through winget.
- Phoronix checkout succeeded and doctor reports it as ready.
- Blender latest and Blender LTS 4.5 winget downloads both returned HTTP 403 from `download.blender.org`; Blender still requires manual install or a working download source.

## Added In v0.2.4

The user asked for colors to identify metric families instead of individual metric accents.

Changes made:

- CPU remains cyan.
- RAM remains purple.
- GPU load, GPU power, and GPU core clock share green.
- VRAM and GPU memory clock share orange.
- GPU temperature remains yellow as the thermal family.
- LLM live telemetry and LLM benchmark metrics share blue.
- The grouped colors apply to sensor cards, optional LLM panels, restored panels, settings lane checkboxes, and stacked chart lanes.

## Added In v0.2.6

- The separate ForgeCore Server provider page is now represented inside the desktop app as a `SERVER` tab.
- The new tab loads `/api/runtimes`, lets the user edit display name, type, base URL, executable path, arguments, health path, working directory, notes, enabled, and autostart, then saves through `PUT /api/runtimes/{id}`.
- The tab also exposes server actions for refresh, start, stop, and select active runtime.
- ForgeCore Bench HTML reports now include a dedicated `Graphics Hardware` section with GPU telemetry and display adapter inventory, even for smoke runs.

## Files Changed In This Pass

- `src/Lcc.App/Controls/TimeSeriesChart.cs`
- `src/Lcc.App/ViewModels/DashboardViewModel.cs`
- `src/Lcc.App/Views/MainWindow.axaml`
- `src/Lcc.App/Views/MainWindow.axaml.cs`
- `src/Lcc.App/AppVersion.cs`
- `src/Lcc.App/Lcc.App.csproj`
- `src/Lcc.App/app.manifest`
- `src/Lcc.ForgeCore.Server/Program.cs`
- `Start-ForgeCore-Stack.ps1`
- `Launch-LCC.bat`
- `README.md`
- `NEXT_AGENT_HANDOVER.md`
- `docs/PROJECT_THREAD_COMPILATION_2026-08-06.md`
- `NEXT_AGENT_UI_FIX_HANDOVER_2026-08-06.md`

## Required Verification

Run from:

```text
D:\GITHUB\ForgeCore\ForgeCore-Foundry-Master
```

Recommended commands:

```powershell
dotnet build src\Lcc.App\Lcc.App.csproj -p:UseAppHost=false -o .\artifacts\verify-build
dotnet build src\Lcc.ForgeCore.Server\Lcc.ForgeCore.Server.csproj -p:UseAppHost=false -o .\artifacts\verify-server-build
dotnet test src\Lcc.sln --no-restore
dotnet publish src\Lcc.App\Lcc.App.csproj -c Release -p:UseAppHost=true -o .\artifacts\ForgeCore-Foundry-v0.2.6
```

Also run ForgeCore Bench:

```powershell
cd tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench
$env:PYTHONPATH='src'
py -m pytest tests
py -m forgecore_bench doctor
py -m forgecore_bench run --profile smoke --output-dir '.\verification-runs\ForgeCoreFoundry-v0.2.6' --json
```

## Manual UI Checks

After launching `ForgeCore Foundry v0.2.6`, inspect the Monitor tab:

1. Hover each large chart panel and verify the tooltip is wide, borderless, smoky/dark, and more detailed.
2. Check the x-axis: primary labels should be actual clock time; secondary labels should still show relative time.
3. Open Benchmark History and verify cost/energy lanes are not visually treated as one shared scale.
4. Click the expand button on each line chart panel and verify a larger chart window opens.
5. Click chart gear/source/view and verify:
   - gear opens time/display settings
   - source can show/hide lanes
   - view can switch to primary lane only
6. Click small sensor card settings/source/view and verify visible source text can be updated and saved.

## Important Caution

Do not revert or overwrite this local user config without explicit instruction:

```text
src\Lcc.ForgeCore.Server\forgecore.json
```

At the time of this handover it contains user-local runtime/provider edits and may appear as the only uncommitted file.

## Next Polish Ideas

- Add true backdrop blur to chart tooltips if Avalonia exposes a reliable popup-level blur surface on Windows.
- Persist chart visible lanes and chart view mode into dashboard profile JSON.
- Add direct chart export from the expanded chart window.
- Make sensor card view mode visually switch between line, progress, and gauge layouts.
- Add a real sensor discovery picker rather than editable source-label text.
