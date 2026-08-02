# ForgeCore Bench Handoff

Use `forgecore-bench-0.1.0-llm-handoff.zip` to give this project to another coding LLM or another developer.

## Give It To Another LLM

1. Upload the complete handoff ZIP.
2. Tell the LLM to extract it without changing any files.
3. Tell it to read `README.md` at the archive root first.
4. The archive-root README directs it to `forgecore-bench/HANDOFF_TO_LLM.md` and contains the paste-ready integration prompt.
5. Require the LLM to report test output and a generated report path before claiming completion.

Suggested message:

```text
Extract the attached ForgeCore Bench handoff archive. Read README.md first, then read forgecore-bench/HANDOFF_TO_LLM.md and every file it requires. Follow the documented work sequence exactly. Install the included wheel in a clean virtual environment, run all nine tests, run `forgebench doctor`, and run the smoke profile before editing or integrating anything. Do not claim completion without showing the verification results and the path to a generated report.
```

## Archive Contents

- `README.md`: this starting guide
- `forgecore_bench-0.1.0-py3-none-any.whl`: offline-safe installable package
- `forgecore-bench/`: complete editable source and tests
- `forgecore-bench/HANDOFF_TO_LLM.md`: detailed LLM instructions and paste-ready integration prompt
- `forgecore-bench/INSTALL.md`: human installation and configuration manual
- `forgecore-bench/docs/OPENCODE_HANDOFF.md`: ForgeCore/OpenCode interfaces
- `SHA256SUMS.txt`: package integrity hashes

## Offline-Safe Installation

Windows PowerShell from the extracted archive root:

```powershell
py -m venv .venv
.\.venv\Scripts\python.exe -m pip install .\forgecore_bench-0.1.0-py3-none-any.whl --no-deps --no-cache-dir
.\.venv\Scripts\python.exe -m forgecore_bench doctor
.\.venv\Scripts\python.exe -m forgecore_bench run --profile smoke
```

Linux or macOS:

```bash
python3 -m venv .venv
./.venv/bin/python -m pip install ./forgecore_bench-0.1.0-py3-none-any.whl --no-deps --no-cache-dir
./.venv/bin/python -m forgecore_bench doctor
./.venv/bin/python -m forgecore_bench run --profile smoke
```

The installation is successful when the smoke profile exits with code `0` and prints paths to `run.json` and `report.html`.
