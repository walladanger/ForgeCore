from __future__ import annotations

import html
import json
from pathlib import Path
from typing import Any


def esc(value: Any) -> str:
    return html.escape(str(value if value is not None else "Not available"))


def format_value(value: Any) -> str:
    if value is None:
        return "Not available"
    if isinstance(value, bool):
        return "Yes" if value else "No"
    if isinstance(value, float):
        if 0 < abs(value) < 0.01:
            return f"{value:.4f}"
        return f"{value:,.2f}"
    if isinstance(value, int):
        return f"{value:,}"
    return str(value)


def status_label(status: str) -> str:
    return {"pass": "Ready", "warn": "Review", "fail": "Failed", "error": "Error", "skipped": "Needs setup"}.get(status, status)


def numeric_value(value: Any) -> float | None:
    if isinstance(value, bool):
        return 1.0 if value else 0.0
    if isinstance(value, (int, float)):
        return float(value)
    return None


def percent(value: Any, maximum: float) -> float:
    numeric = numeric_value(value) or 0.0
    if maximum <= 0:
        return 0.0
    return max(0.0, min(100.0, numeric / maximum * 100.0))


def visual_bar(label: str, value: Any, unit: str, width: float, css_class: str = "") -> str:
    return (
        f"<div class='visual-row {esc(css_class)}'>"
        f"<span>{esc(label)}</span>"
        f"<div class='visual-track'><div class='visual-fill' style='width:{max(2, min(100, width)):.1f}%'></div></div>"
        f"<strong>{esc(format_value(value))} {esc(unit)}</strong>"
        "</div>"
    )


def metric_table(result: dict[str, Any]) -> str:
    rows = []
    for metric in result.get("metrics", {}).values():
        estimated = " <span class='estimated'>estimated</span>" if metric.get("estimated") else ""
        rows.append(
            "<tr>"
            f"<td><span class='metric-name'>{esc(metric.get('name'))}</span><small>{esc(metric.get('description', ''))}</small></td>"
            f"<td class='number'>{esc(format_value(metric.get('value')))} {esc(metric.get('unit', ''))}{estimated}</td>"
            "</tr>"
        )
    return "<table><tbody>" + "".join(rows) + "</tbody></table>"


def metric_bar_chart(result: dict[str, Any]) -> str:
    metrics = [
        metric
        for metric in result.get("metrics", {}).values()
        if numeric_value(metric.get("value")) is not None
    ]
    if not metrics:
        return ""
    maximum = max((abs(numeric_value(metric.get("value")) or 0.0) for metric in metrics), default=1.0) or 1.0
    bars = []
    for metric in metrics:
        value = numeric_value(metric.get("value")) or 0.0
        direction = str(metric.get("direction", "neutral"))
        bars.append(
            visual_bar(
                str(metric.get("name", "metric")),
                metric.get("value"),
                str(metric.get("unit", "")),
                abs(value) / maximum * 100,
                f"direction-{direction}",
            )
        )
    return "<div class='metric-visual'><h4>Metric Bars</h4>" + "".join(bars) + "</div>"


def concurrency_chart(result: dict[str, Any]) -> str:
    rows = result.get("details", {}).get("concurrency_levels", [])
    if not rows:
        return ""
    maximum = max((float(row.get("output_tok_s", 0)) for row in rows), default=1) or 1
    bars = []
    for row in rows:
        value = float(row.get("output_tok_s", 0))
        width = max(2, value / maximum * 100)
        bars.append(
            "<div class='bar-row'>"
            f"<span>{esc(row.get('concurrency'))} clients</span>"
            f"<div class='bar-track'><div class='bar' style='width:{width:.1f}%'></div></div>"
            f"<strong>{value:.1f} tok/s</strong>"
            "</div>"
        )
    return "<div class='chart'><h4>Concurrency scaling</h4>" + "".join(bars) + "</div>"


def system_visual_section(host: dict[str, Any]) -> str:
    cpu = host.get("cpu", {})
    ram = host.get("ram", {})
    telemetry = host.get("gpus", [])
    adapters = host.get("gpu_adapters", [])
    total_vram = sum(float(gpu.get("memory.total", 0) or 0) for gpu in telemetry)
    used_vram = sum(float(gpu.get("memory.used", 0) or 0) for gpu in telemetry)
    avg_gpu_load = (
        sum(float(gpu.get("utilization.gpu", 0) or 0) for gpu in telemetry) / len(telemetry)
        if telemetry
        else 0
    )
    total_power = sum(float(gpu.get("power.draw", 0) or 0) for gpu in telemetry)
    hottest = max((float(gpu.get("temperature.gpu", 0) or 0) for gpu in telemetry), default=0)
    return (
        "<div class='section-head'><h2>System Snapshot</h2><p>Machine state captured at run start</p></div>"
        "<section class='visual-grid'>"
        "<article class='wide-card visual-card compute'><h3>Host Compute</h3>"
        f"<p class='message'>{esc(cpu.get('model'))}</p>"
        + visual_bar("Logical cores", cpu.get("logical_cores"), "cores", percent(cpu.get("logical_cores"), 64), "compute")
        + visual_bar("System RAM", ram.get("gib"), "GiB", percent(ram.get("gib"), 256), "memory")
        + "</article>"
        "<article class='wide-card visual-card memory'><h3>Graphics Memory</h3>"
        f"<p class='message'>{len(adapters)} display adapter(s), {len(telemetry)} telemetry snapshot(s)</p>"
        + visual_bar("Combined VRAM", total_vram, "MiB", percent(total_vram, 98304), "memory")
        + visual_bar("VRAM used", used_vram, "MiB", percent(used_vram, total_vram or 1), "memory")
        + "</article>"
        "<article class='wide-card visual-card power'><h3>GPU Live Reading</h3>"
        f"<p class='message'>{esc(', '.join(str(gpu.get('name', 'GPU')) for gpu in telemetry) or 'No vendor telemetry')}</p>"
        + visual_bar("Average GPU load", avg_gpu_load, "%", avg_gpu_load, "compute")
        + visual_bar("Total board power", total_power, "W", percent(total_power, max(450 * max(1, len(telemetry)), 1)), "power")
        + visual_bar("Hottest GPU", hottest, "C", percent(hottest, 100), "thermal")
        + "</article>"
        "</section>"
    )


def gpu_detail_section(host: dict[str, Any]) -> str:
    telemetry = host.get("gpus", [])
    adapters = host.get("gpu_adapters", [])
    if not telemetry and not adapters:
        return (
            '<div class="section-head"><h2>Graphics Hardware</h2><p>No GPU inventory was reported by this run.</p></div>'
            '<section class="wide-card">No display adapters or vendor telemetry were detected.</section>'
        )

    telemetry_cards = []
    for gpu in telemetry:
        rows = [
            ("Driver", gpu.get("driver_version"), ""),
            ("VRAM total", gpu.get("memory.total"), "MiB"),
            ("VRAM used", gpu.get("memory.used"), "MiB"),
            ("GPU load", gpu.get("utilization.gpu"), "%"),
            ("Temperature", gpu.get("temperature.gpu"), "C"),
            ("Power draw", gpu.get("power.draw"), "W"),
            ("Core clock", gpu.get("clocks.sm"), "MHz"),
        ]
        telemetry_cards.append(
            "<article class='gpu-card'>"
            f"<h3>{esc(gpu.get('name', 'NVIDIA GPU'))}</h3>"
            f"<p class='message'>Telemetry source: NVIDIA SMI · index {esc(gpu.get('index'))} · UUID {esc(gpu.get('uuid'))}</p>"
            + visual_bar("VRAM used", gpu.get("memory.used"), "MiB", percent(gpu.get("memory.used"), float(gpu.get("memory.total", 0) or 1)), "memory")
            + visual_bar("GPU load", gpu.get("utilization.gpu"), "%", percent(gpu.get("utilization.gpu"), 100), "compute")
            + visual_bar("Power draw", gpu.get("power.draw"), "W", percent(gpu.get("power.draw"), 450), "power")
            + visual_bar("Temperature", gpu.get("temperature.gpu"), "C", percent(gpu.get("temperature.gpu"), 100), "thermal")
            + "<table><tbody>"
            + "".join(
                f"<tr><td>{esc(label)}</td><td class='number'>{esc(format_value(value))} {esc(unit)}</td></tr>"
                for label, value, unit in rows
            )
            + "</tbody></table></article>"
        )

    adapter_rows = []
    for adapter in adapters:
        adapter_rows.append(
            "<tr>"
            f"<td>{esc(adapter.get('name'))}</td>"
            f"<td>{esc(adapter.get('vendor'))}</td>"
            f"<td>{esc(adapter.get('driver_version'))}</td>"
            f"<td>{esc(format_value(adapter.get('memory_total_bytes')))} bytes</td>"
            f"<td>{esc(adapter.get('telemetry_provider') or 'inventory only')}</td>"
            f"<td>{esc(adapter.get('source'))}</td>"
            "</tr>"
        )

    telemetry_html = (
        "<section class='gpu-grid'>" + "".join(telemetry_cards) + "</section>"
        if telemetry_cards
        else "<section class='wide-card'>No vendor telemetry snapshot was available for this run.</section>"
    )
    adapter_html = (
        "<section class='wide-card'><table><thead><tr><th>Adapter</th><th>Vendor</th><th>Driver</th><th>Memory</th><th>Telemetry</th><th>Source</th></tr></thead>"
        f"<tbody>{''.join(adapter_rows)}</tbody></table></section>"
        if adapter_rows
        else ""
    )
    return (
        f"<div class='section-head'><h2>Graphics Hardware</h2><p>{len(adapters)} adapter(s) · {len(telemetry)} telemetry snapshot(s)</p></div>"
        + telemetry_html
        + "<div class='section-head compact'><h2>Display Adapter Inventory</h2><p>Universal OS and vendor discovery</p></div>"
        + adapter_html
    )


def build_report(run: dict[str, Any]) -> str:
    host = run.get("host", {})
    cpu = host.get("cpu", {})
    ram = host.get("ram", {})
    gpus = host.get("gpus", [])
    gpu_text = ", ".join(str(gpu.get("name", "Unknown GPU")) for gpu in gpus) or "No NVIDIA GPU telemetry detected"
    system_section = system_visual_section(host)
    gpu_section = gpu_detail_section(host)
    result_cards = []
    for index, result in enumerate(run.get("results", []), 1):
        result_cards.append(
            f"<article class='test-card {esc(result.get('status'))}'>"
            "<header>"
            f"<span class='ordinal'>{index:02d}</span>"
            f"<div><p class='eyebrow'>{esc(result.get('test_id'))}</p><h3>{esc(result.get('name'))}</h3></div>"
            f"<span class='pill'>{esc(status_label(str(result.get('status'))))}</span>"
            "</header>"
            f"<p class='message'>{esc(result.get('message', ''))}</p>"
            + metric_table(result)
            + metric_bar_chart(result)
            + concurrency_chart(result)
            + (f"<p class='error-text'>{esc(result.get('error'))}</p>" if result.get("error") else "")
            + "</article>"
        )
    rule_rows = []
    for rule in run.get("rule_outcomes", []):
        rule_rows.append(
            f"<tr><td>{esc(rule.get('test'))}.{esc(rule.get('metric'))}</td>"
            f"<td>{esc(rule.get('op'))} {esc(rule.get('expected'))}</td>"
            f"<td>{esc(format_value(rule.get('actual')))}</td>"
            f"<td><span class='mini-pill {'ok' if rule.get('passed') else 'bad'}'>{'Pass' if rule.get('passed') else 'Not met'}</span></td></tr>"
        )
    score = run.get("score")
    score_text = format_value(score) if score is not None else "N/A"
    html_body = f"""<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<link rel="icon" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'%3E%3Crect width='64' height='64' rx='12' fill='%2317201d'/%3E%3Cpath d='M17 15h32v9H27v8h18v9H27v16H17z' fill='%23d6a646'/%3E%3C/svg%3E">
<title>ForgeCore Bench · {esc(run.get('profile'))}</title>
<style>
:root{{--paper:#f2eadc;--paper-2:#fbf7ef;--ink:#17201d;--muted:#68706a;--rust:#b94f2e;--green:#1f7351;--gold:#d6a646;--red:#a7332d;--line:#d5c9b7;--shadow:0 16px 45px rgba(34,31,24,.10)}}
*{{box-sizing:border-box}}body{{margin:0;color:var(--ink);background:radial-gradient(circle at 82% 4%,rgba(214,166,70,.22),transparent 28rem),linear-gradient(135deg,var(--paper),#e7dfd2);font-family:"Cascadia Mono","IBM Plex Mono",monospace;min-height:100vh}}
body:before{{content:"";position:fixed;inset:0;pointer-events:none;opacity:.16;background-image:linear-gradient(rgba(23,32,29,.08) 1px,transparent 1px),linear-gradient(90deg,rgba(23,32,29,.08) 1px,transparent 1px);background-size:34px 34px}}
.shell{{position:relative;width:min(1180px,calc(100% - 32px));margin:0 auto;padding:50px 0 80px}}
h1,h2,h3,h4,p{{margin-top:0}}h1,h2,h3{{font-family:"Bodoni 72","Iowan Old Style","Palatino Linotype",serif}}h1{{font-size:clamp(3.2rem,9vw,7rem);line-height:.82;letter-spacing:-.06em;margin:20px 0}}h2{{font-size:2.2rem;letter-spacing:-.03em}}h3{{font-size:1.6rem;margin:2px 0 0}}h4{{font-family:inherit;text-transform:uppercase;letter-spacing:.12em;font-size:.75rem}}
.masthead{{border-top:8px solid var(--ink);border-bottom:1px solid var(--ink);padding:20px 0 28px;display:grid;grid-template-columns:1.4fr .6fr;gap:30px}}.kicker,.eyebrow{{text-transform:uppercase;letter-spacing:.17em;font-size:.69rem;color:var(--rust);font-weight:700}}.lede{{font-family:"Iowan Old Style",Georgia,serif;font-size:1.25rem;line-height:1.5;max-width:54ch}}.run-state{{align-self:end;text-align:right}}.big-state{{display:block;font-family:"Bodoni 72",Georgia,serif;font-size:3rem;color:var(--{ 'green' if run.get('status')=='pass' else 'red' if run.get('status') in ('fail','error') else 'rust'})}}.run-id{{font-size:.68rem;color:var(--muted);overflow-wrap:anywhere}}
.summary{{display:grid;grid-template-columns:repeat(4,1fr);gap:1px;background:var(--ink);border:1px solid var(--ink);margin:28px 0}}.stat{{background:var(--paper-2);padding:20px}}.stat span{{display:block;color:var(--muted);font-size:.65rem;text-transform:uppercase;letter-spacing:.12em;margin-bottom:8px}}.stat strong{{font-family:"Bodoni 72",Georgia,serif;font-size:1.55rem;font-weight:600}}
.section-head{{display:flex;align-items:end;justify-content:space-between;margin:52px 0 18px;border-bottom:1px solid var(--ink)}}.section-head p{{color:var(--muted);font-size:.75rem}}.tests{{display:grid;grid-template-columns:repeat(2,1fr);gap:18px}}.test-card{{background:rgba(251,247,239,.88);border:1px solid var(--line);box-shadow:var(--shadow);padding:22px;position:relative;overflow:hidden}}.test-card:before{{content:"";position:absolute;top:0;left:0;bottom:0;width:5px;background:var(--green)}}.test-card.warn:before{{background:var(--gold)}}.test-card.fail:before,.test-card.error:before{{background:var(--red)}}.test-card.skipped:before{{background:#9b9489}}.test-card header{{display:grid;grid-template-columns:auto 1fr auto;gap:14px;align-items:start}}.ordinal{{font-family:"Bodoni 72",Georgia,serif;font-size:2rem;color:var(--line)}}.pill,.mini-pill{{padding:6px 9px;border:1px solid currentColor;text-transform:uppercase;font-size:.58rem;letter-spacing:.1em;color:var(--green)}}.warn .pill{{color:#99701c}}.fail .pill,.error .pill{{color:var(--red)}}.skipped .pill{{color:#777168}}.message{{color:var(--muted);font-size:.78rem;line-height:1.5;margin:20px 0}}
table{{width:100%;border-collapse:collapse;font-size:.72rem}}td,th{{border-top:1px solid var(--line);padding:10px 6px;text-align:left}}td.number{{text-align:right;font-weight:700;white-space:nowrap}}.metric-name{{display:block}}small{{display:block;color:var(--muted);font-size:.58rem;margin-top:3px;line-height:1.35}}.estimated{{color:var(--rust);font-size:.55rem}}.chart{{margin-top:22px}}.bar-row{{display:grid;grid-template-columns:72px 1fr 90px;align-items:center;gap:8px;margin:8px 0;font-size:.63rem}}.bar-track{{height:8px;background:#dfd6c7}}.bar{{height:100%;background:linear-gradient(90deg,var(--rust),var(--gold))}}.bar-row strong{{text-align:right}}.error-text{{font-size:.68rem;color:var(--red);overflow-wrap:anywhere}}
.visual-grid{{display:grid;grid-template-columns:repeat(3,1fr);gap:18px}}.visual-card h3{{margin-bottom:10px}}.visual-row{{display:grid;grid-template-columns:110px 1fr 110px;align-items:center;gap:10px;margin:10px 0;font-size:.66rem}}.visual-row span{{color:var(--muted)}}.visual-row strong{{text-align:right;white-space:nowrap}}.visual-track{{height:11px;background:#ddd2c0;border:1px solid #c7baa6;overflow:hidden}}.visual-fill{{height:100%;background:linear-gradient(90deg,var(--rust),var(--gold))}}.visual-row.compute .visual-fill{{background:linear-gradient(90deg,#168aa0,#2fc7da)}}.visual-row.memory .visual-fill{{background:linear-gradient(90deg,#7c3a98,#b95fd8)}}.visual-row.power .visual-fill{{background:linear-gradient(90deg,#b94f2e,#d6812f)}}.visual-row.thermal .visual-fill{{background:linear-gradient(90deg,#d6a646,#c44e3b)}}.metric-visual{{margin-top:18px;padding-top:12px;border-top:1px solid var(--line)}}.metric-visual h4{{margin-bottom:10px}}.metric-visual .visual-row{{grid-template-columns:150px 1fr 95px}}
.gpu-grid{{display:grid;grid-template-columns:repeat(2,1fr);gap:18px}}.gpu-card{{background:rgba(251,247,239,.92);border:1px solid var(--line);box-shadow:var(--shadow);padding:20px;position:relative}}.gpu-card:before{{content:"";position:absolute;top:0;left:0;right:0;height:5px;background:linear-gradient(90deg,#00a878,var(--gold))}}.compact{{margin-top:28px}}
.wide-card{{background:var(--paper-2);border:1px solid var(--ink);padding:20px;overflow:auto}}.mini-pill.ok{{color:var(--green)}}.mini-pill.bad{{color:var(--red)}}footer{{margin-top:50px;border-top:1px solid var(--ink);padding-top:18px;color:var(--muted);font-size:.67rem;display:flex;justify-content:space-between;gap:20px}}
@media(max-width:900px){{.visual-grid{{grid-template-columns:1fr}}}}
@media(max-width:800px){{.masthead{{grid-template-columns:1fr}}.run-state{{text-align:left}}.summary{{grid-template-columns:repeat(2,1fr)}}.tests,.gpu-grid{{grid-template-columns:1fr}}.visual-row,.metric-visual .visual-row{{grid-template-columns:1fr}}.visual-row strong{{text-align:left}}}}
@media(max-width:480px){{.shell{{width:min(100% - 18px,1180px);padding-top:24px}}.summary{{grid-template-columns:1fr}}.test-card header{{grid-template-columns:auto 1fr}}.pill{{grid-column:2;justify-self:start}}footer{{display:block}}}}
</style>
</head>
<body><main class="shell">
<section class="masthead"><div><p class="kicker">ForgeCore systems laboratory · benchmark report</p><h1>Proof,<br>not promise.</h1><p class="lede">A reproducible view of this machine's compute, memory, graphics, and model-serving behavior. No disk or filesystem benchmark is included.</p></div><div class="run-state"><span class="kicker">Run status</span><strong class="big-state">{esc(status_label(str(run.get('status'))))}</strong><span class="run-id">{esc(run.get('run_id'))}</span></div></section>
<section class="summary"><div class="stat"><span>Qualification score</span><strong>{esc(score_text)} / 100</strong></div><div class="stat"><span>Profile</span><strong>{esc(run.get('profile'))}</strong></div><div class="stat"><span>CPU</span><strong>{esc(cpu.get('model'))}</strong></div><div class="stat"><span>RAM</span><strong>{esc(ram.get('gib'))} GiB</strong></div></section>
{system_section}
{gpu_section}
<div class="section-head"><h2>Benchmark lanes</h2><p>{len(run.get('results', []))} scheduled checks · {esc(gpu_text)}</p></div>
<section class="tests">{''.join(result_cards)}</section>
<div class="section-head"><h2>Release gates</h2><p>Explicit thresholds from this run's versioned configuration</p></div>
<section class="wide-card"><table><thead><tr><th>Metric</th><th>Expected</th><th>Observed</th><th>Decision</th></tr></thead><tbody>{''.join(rule_rows) if rule_rows else '<tr><td colspan="4">No applicable gates were configured.</td></tr>'}</tbody></table></section>
<footer><span>ForgeCore Bench {esc(run.get('package_version'))} · schema {esc(run.get('schema_version'))}</span><span>Started {esc(run.get('started_at'))} · duration {esc(format_value(run.get('duration_seconds')))} s</span></footer>
</main></body></html>"""
    return html_body


def write_report(run: dict[str, Any], path: str | Path) -> Path:
    target = Path(path)
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(build_report(run), encoding="utf-8")
    return target


def load_run(path: str | Path) -> dict[str, Any]:
    return json.loads(Path(path).read_text(encoding="utf-8"))
