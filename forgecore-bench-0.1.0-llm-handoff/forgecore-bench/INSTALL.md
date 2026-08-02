# ForgeCore Bench Installation Guide

This guide installs and verifies ForgeCore Bench `0.1.0`. The package itself has no third-party Python runtime dependencies.

## What You Need

- Python 3.10 or newer
- A terminal with permission to install a Python package
- Optional: an NVIDIA driver with `nvidia-smi` for GPU telemetry
- Optional: a running OpenAI-compatible LLM server for LLM profiles
- Optional: separately installed Blender, llama.cpp, Phoronix Test Suite, or OllamaDiffuser for their corresponding profiles

The optional external programs are not included in this package.

## Recommended Package

Use `forgecore-bench-0.1.0-llm-handoff.zip` when transferring the project to another machine or LLM. It contains both the editable source and the prebuilt wheel. Installing the included wheel is offline-safe and does not download Python dependencies.

## Option A: Install The Wheel On Windows

Place `forgecore_bench-0.1.0-py3-none-any.whl` on the target machine and run:

```powershell
py --version
py -m pip install .\forgecore_bench-0.1.0-py3-none-any.whl
forgebench --version
forgebench doctor
```

If `forgebench` is not found after installation, use:

```powershell
py -m forgecore_bench --version
py -m forgecore_bench doctor
```

On managed Windows machines, application-control policy may block the generated `forgebench.exe` launcher. `py -m forgecore_bench` or the virtual environment's `python.exe -m forgecore_bench` is the canonical fallback and runs the same installed code.

## Option B: Install The Wheel On Linux Or macOS

```bash
python3 --version
python3 -m pip install ./forgecore_bench-0.1.0-py3-none-any.whl
forgebench --version
forgebench doctor
```

If the command is not on `PATH`:

```bash
python3 -m forgecore_bench --version
python3 -m forgecore_bench doctor
```

## Option C: Install From The Source ZIP

Extract `forgecore-bench-0.1.0-source.zip`. The archive contains one folder named `forgecore-bench`. Prefer the wheel from the complete handoff ZIP when the target machine is offline. Building directly from source may require locally installed packaging tools or access to retrieve them.

Windows:

```powershell
Expand-Archive .\forgecore-bench-0.1.0-source.zip -DestinationPath .\forgecore-bench-source
Set-Location .\forgecore-bench-source\forgecore-bench
py -m pip install .
forgebench doctor
```

Linux or macOS:

```bash
unzip forgecore-bench-0.1.0-source.zip -d forgecore-bench-source
cd forgecore-bench-source/forgecore-bench
python3 -m pip install .
forgebench doctor
```

## Create The Configuration

From the directory where benchmark results should be managed:

```powershell
forgebench init
```

This creates `forgebench.json`. It will not overwrite an existing configuration unless `--force` is supplied.

Important fields:

```json
{
  "output_dir": "forgebench-runs",
  "llm": {
    "endpoint": "http://127.0.0.1:8000/v1",
    "model": "your-model-id",
    "api_key_env": "FORGEBENCH_API_KEY"
  }
}
```

Do not put an API key directly in the JSON file. Set the configured environment variable instead.

Windows PowerShell:

```powershell
$env:FORGEBENCH_API_KEY = "your-key"
```

Linux or macOS:

```bash
export FORGEBENCH_API_KEY="your-key"
```

Servers without authentication normally do not need this variable.

## Required Verification

Run these commands in order:

```powershell
forgebench --version
forgebench list
forgebench doctor
forgebench run --profile smoke
```

A correct installation must produce:

- Version `0.1.0`
- A list of ten profiles
- CPU and RAM information in `doctor`
- A smoke result with CPU and RAM lanes
- A path to `run.json`
- A path to `report.html`
- Exit code `0` when the smoke profile passes

Open the generated `report.html` in a browser. It is standalone and does not require a web server.

## Connect An LLM Server

ForgeCore Bench accepts an OpenAI-compatible chat-completions endpoint.

Either update `forgebench.json` or run:

```powershell
forgebench run --profile llm-smoke --endpoint http://127.0.0.1:8000/v1 --model your-model-id
```

Then run the larger profiles:

```powershell
forgebench run --profile llm-serving
forgebench run --profile llm-context
forgebench run --profile llm-reliability
```

The server should support `/v1/chat/completions`. Streaming is required for accurate TTFT measurements. Usage token counts are preferred; if absent, the report marks token counts as estimated.

## Enable llama.cpp

Install `llama-bench` separately, then update `forgebench.json`:

```json
{
  "external": {
    "llama_cpp": {
      "enabled": true,
      "executable": "C:/path/to/llama-bench.exe",
      "model_path": "C:/models/model.gguf"
    }
  }
}
```

Run:

```powershell
forgebench run --profile llm-serving
```

Use `extra_args` for supported `llama-bench` options such as tensor splitting. Arguments are passed as an array without a command shell.

## Enable Blender

Install Blender separately and configure:

```json
{
  "external": {
    "blender": {
      "enabled": true,
      "executable": "C:/Program Files/Blender Foundation/Blender/blender.exe",
      "device": "GPU",
      "samples": 64,
      "resolution": 512
    }
  }
}
```

Run:

```powershell
forgebench run --profile graphics
```

ForgeCore supplies a fixed procedural scene and renders it in memory. No rendered image is saved.

## Enable Phoronix And ASKAP

Phoronix is normally used on Linux. Install it separately and complete its batch setup once:

```bash
phoronix-test-suite batch-setup
```

Enable it in `forgebench.json`:

```json
{
  "external": {
    "phoronix": {
      "enabled": true,
      "executable": "phoronix-test-suite",
      "profiles": [
        "pts/openssl",
        "pts/compress-7zip",
        "pts/stream",
        "pts/ramspeed",
        "pts/askap"
      ]
    }
  }
}
```

Only the profiles allowlisted by ForgeCore can run. A prohibited storage/filesystem profile causes configuration validation to fail before execution.

## Enable OllamaDiffuser

Start OllamaDiffuser separately, then configure its generation endpoint:

```json
{
  "external": {
    "ollamadiffuser": {
      "enabled": true,
      "endpoint": "http://127.0.0.1:8000/api/generate",
      "width": 512,
      "height": 512,
      "steps": 20,
      "repetitions": 3
    }
  }
}
```

Run:

```powershell
forgebench run --profile diffusion
```

The adapter requests base64 JSON and discards the image after timing it. It does not save image files.

## Run The Automated Tests From Source

Windows:

```powershell
$env:PYTHONPATH = "src"
py -m unittest discover -s tests -v
```

Linux or macOS:

```bash
PYTHONPATH=src python3 -m unittest discover -s tests -v
```

All nine tests must pass.

If source installation cannot obtain its build tools, do not disable security controls or work around the network policy. Install the supplied wheel instead.

## Troubleshooting

### `forgebench` is not found

Use `python -m forgecore_bench` or add the Python scripts directory to `PATH`.

### An external benchmark says `Needs setup`

Run `forgebench doctor`. Confirm `enabled` is `true` and the executable path is correct. External tools are intentionally not downloaded automatically.

### The LLM profile says the model is not configured

Set `llm.model` in `forgebench.json` or pass `--model`.

### TTFT is available but token counts are estimated

Configure the server to return usage data in its final streaming event. The benchmark still runs, but marks estimated values explicitly.

### A Phoronix profile is rejected

Only the CPU, RAM, LLM, Blender, and ASKAP profiles listed in the example configuration are allowed. The storage/filesystem exclusion is enforced in code.

## Installation Is Complete When

- `forgebench doctor` runs without crashing
- `forgebench run --profile smoke` exits successfully
- `run.json` and `report.html` are generated
- The HTML report opens correctly
- Any desired external adapters appear as ready in `doctor`
- LLM profiles can reach the configured server and report successful requests
