# ForgeCore Foundry Master Folder

`D:\ForgeCore Foundry\ForgeCore-Foundry-Master` is the canonical working directory for ForgeCore Foundry going forward.

## Start

Run `Launch-LCC.bat` from this folder. The launcher starts the ForgeCore server on `http://127.0.0.1:5271`, opens the provider console, and starts the desktop control center.

## Folder map

| Path | Purpose |
|---|---|
| `src` | C#/.NET application, server, contracts, adapters, and solution |
| `tests` | xUnit test projects |
| `docs` | Architecture, implementation status, safety, and metrics documentation |
| `scripts` | Development setup and build scripts |
| `artifacts` | Runnable Windows package, ZIP releases, checksums, and development logs |
| `tools` | Supporting tools, including ForgeCore Bench and existing benchmark runs |
| `archive` | Older handoff ZIPs retained for reference |
| `prompts` | Agent prompts and implementation starters |

## Rules for future agents

- Treat this folder as the repository's product root even though `.git` remains in its parent directory.
- Do not create another competing starter, master, handoff, or release source tree beside it.
- Put application projects under `src`, tests under `tests`, support utilities under `tools`, and generated packages under `artifacts`.
- Keep Ollama optional. Clients and new desktop features should use ForgeCore's stable OpenAI-compatible API.
- Preserve model files, benchmark runs, logs, and provider installations unless the user explicitly asks to remove them.
- Update `HANDOVER_AND_ROADMAP.md` and this file when the top-level architecture or folder layout changes.
