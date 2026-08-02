# OpenCode Handoff

## Goal

Integrate `forgecore-bench` into ForgeCore as a subprocess or Python library without merging third-party benchmark code into the application.

## Fastest integration

1. Install the wheel in the ForgeCore environment.
2. Run `forgebench init --path <ForgeCore data directory>/forgebench.json`.
3. Launch `forgebench run --profile <profile> --json` from the application.
4. Read the emitted `run_json` and `report_html` paths.
5. Display the standalone report in the app or ingest `run.json` into the ForgeCore results store.

## Stable interfaces

- CLI executable: `forgebench`
- Python entry point: `forgecore_bench.runner.run_profile`
- Configuration: JSON, schema version `1`
- Results: JSON, schema version `1.0`
- LLM protocol: OpenAI-compatible `/v1/chat/completions`

## Key extension points

- Add a benchmark class under `src/forgecore_bench/benchmarks/`.
- Register it in `src/forgecore_bench/runner.py`.
- Add it to a named profile in `src/forgecore_bench/config.py`.
- Add regression rules to the `rules` array in `forgebench.json`.

## Guardrails

- Do not add disk, storage, or filesystem benchmark profiles.
- Do not use shell command strings; adapters pass argument arrays directly to child processes.
- Do not put API keys in configuration files.
- Do not auto-upload Phoronix results.
- Keep third-party programs outside the ForgeCore package unless a later legal review approves redistribution.

