from __future__ import annotations

import argparse
import functools
import json
import os
import sys
import webbrowser
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Any

from .config import PROFILES, deep_merge, load_config, write_default_config
from .report import load_run, write_report
from .runner import registry, run_profile
from .system import collect_inventory, tool_readiness


def parser() -> argparse.ArgumentParser:
    root = argparse.ArgumentParser(prog="forgebench", description="ForgeCore hardware and LLM benchmark orchestrator")
    root.add_argument("--version", action="version", version="%(prog)s 0.1.0")
    commands = root.add_subparsers(dest="command", required=True)

    init = commands.add_parser("init", help="Create a configuration file")
    init.add_argument("--path", default="forgebench.json")
    init.add_argument("--force", action="store_true")

    listing = commands.add_parser("list", help="List profiles and benchmark lanes")
    listing.add_argument("--json", action="store_true")

    doctor = commands.add_parser("doctor", help="Check machine and tool readiness")
    doctor.add_argument("--config")
    doctor.add_argument("--json", action="store_true")

    run = commands.add_parser("run", help="Run a benchmark profile")
    run.add_argument("--profile", choices=sorted(PROFILES), default="smoke")
    run.add_argument("--config")
    run.add_argument("--endpoint")
    run.add_argument("--model")
    run.add_argument("--output-dir")
    run.add_argument("--json", action="store_true", help="Print a machine-readable completion object")

    report = commands.add_parser("report", help="Rebuild a standalone HTML report")
    report.add_argument("run_json")
    report.add_argument("--output")

    serve = commands.add_parser("serve", help="Serve a result folder on localhost")
    serve.add_argument("path", nargs="?", default="forgebench-runs")
    serve.add_argument("--host", default="127.0.0.1")
    serve.add_argument("--port", type=int, default=8765)
    serve.add_argument("--no-open", action="store_true")
    return root


def existing_config_path(explicit: str | None) -> str | None:
    if explicit:
        return explicit
    default = Path("forgebench.json")
    return str(default) if default.exists() else None


def apply_overrides(config: dict[str, Any], args: argparse.Namespace) -> dict[str, Any]:
    update: dict[str, Any] = {}
    llm: dict[str, Any] = {}
    if getattr(args, "endpoint", None):
        llm["endpoint"] = args.endpoint
    if getattr(args, "model", None):
        llm["model"] = args.model
    if llm:
        update["llm"] = llm
    if getattr(args, "output_dir", None):
        update["output_dir"] = args.output_dir
    return deep_merge(config, update)


def print_doctor(config: dict[str, Any], machine_readable: bool) -> None:
    payload = {"host": collect_inventory(), "tools": tool_readiness(config)}
    if machine_readable:
        print(json.dumps(payload, indent=2))
        return
    host = payload["host"]
    print("ForgeCore Bench readiness")
    print(f"CPU: {host['cpu']['model']} ({host['cpu']['logical_cores']} logical cores)")
    print(f"RAM: {host['ram']['gib']} GiB")
    gpus = host.get("gpus", [])
    print("GPU: " + (", ".join(str(gpu.get("name")) for gpu in gpus) if gpus else "No NVIDIA telemetry detected"))
    print("")
    for item in payload["tools"]:
        state = "READY" if item["ready"] else "SETUP"
        enabled = "enabled" if item["enabled"] else "disabled"
        print(f"[{state:5}] {item['name']} ({enabled}) - {item['message']}")


def list_items(machine_readable: bool) -> None:
    lanes = {test_id: benchmark.name for test_id, benchmark in registry().items()}
    payload = {"profiles": PROFILES, "benchmarks": lanes}
    if machine_readable:
        print(json.dumps(payload, indent=2))
        return
    print("Profiles")
    for name, definition in PROFILES.items():
        print(f"  {name:18} {definition['description']}")
    print("\nBenchmark lanes")
    for test_id, name in lanes.items():
        print(f"  {test_id:18} {name}")


def progress(state: str, name: str) -> None:
    labels = {"start": "RUN ", "pass": "PASS", "warn": "WARN", "fail": "FAIL", "error": "ERROR", "skipped": "SKIP"}
    print(f"[{labels.get(state, state.upper()):5}] {name}", flush=True)


def main(argv: list[str] | None = None) -> int:
    args = parser().parse_args(argv)
    try:
        if args.command == "init":
            target = write_default_config(args.path, overwrite=args.force)
            print(f"Created {target.resolve()}")
            return 0
        if args.command == "list":
            list_items(args.json)
            return 0
        if args.command == "doctor":
            config = load_config(existing_config_path(args.config))
            print_doctor(config, args.json)
            return 0
        if args.command == "run":
            config = apply_overrides(load_config(existing_config_path(args.config)), args)
            callback = None if args.json else progress
            run, run_json, report_html = run_profile(config, args.profile, progress=callback)
            completion = {
                "status": run.status,
                "score": run.score,
                "run_json": str(run_json.resolve()),
                "report_html": str(report_html.resolve()),
            }
            if args.json:
                print(json.dumps(completion))
            else:
                print(f"\nStatus: {run.status.upper()}  Score: {run.score if run.score is not None else 'N/A'}")
                print(f"JSON:   {run_json.resolve()}")
                print(f"Report: {report_html.resolve()}")
            return 0 if run.status in {"pass", "warn", "skipped"} else 2
        if args.command == "report":
            payload = load_run(args.run_json)
            output = Path(args.output) if args.output else Path(args.run_json).with_name("report.html")
            write_report(payload, output)
            print(f"Created {output.resolve()}")
            return 0
        if args.command == "serve":
            directory = Path(args.path).resolve()
            if not directory.is_dir():
                raise FileNotFoundError(f"Report directory not found: {directory}")
            handler = functools.partial(SimpleHTTPRequestHandler, directory=str(directory))
            server = ThreadingHTTPServer((args.host, args.port), handler)
            url = f"http://{args.host}:{args.port}/"
            print(f"Serving {directory} at {url}. Press Ctrl+C to stop.")
            if not args.no_open:
                webbrowser.open(url)
            try:
                server.serve_forever()
            except KeyboardInterrupt:
                pass
            finally:
                server.server_close()
            return 0
    except (FileExistsError, FileNotFoundError, KeyError, ValueError) as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 2
    except KeyboardInterrupt:
        print("Benchmark interrupted.", file=sys.stderr)
        return 130
    return 1


if __name__ == "__main__":
    raise SystemExit(main())

