#!/usr/bin/env python3
"""Create an HTML comparison from multiple saved SCX scheduler sweeps."""

import argparse
import html
import json
from pathlib import Path

BASE_METRICS = (
    ("MeanMs", "Mean frame time", "ms", True),
    ("P50Ms", "Median frame time (p50)", "ms", True),
    ("P95Ms", "95th percentile frame time", "ms", True),
    ("P99Ms", "99th percentile frame time", "ms", True),
    ("MaxMs", "Maximum frame time", "ms", True),
    ("AverageFps", "Average throughput", "FPS", False),
    ("SlowestOnePercentFps", "1% low throughput", "FPS", False),
    ("WorstFrameFps", "Max-frame FPS equivalent", "FPS equivalent", False),
    ("Over120Hz", "Frames over 120 Hz budget", "frames", True),
    ("Over60Hz", "Frames over 60 Hz budget", "frames", True),
    ("Over30Hz", "Frames over 30 Hz budget", "frames", True),
    ("AllocatedBytes", "Total allocated memory", "MiB", True),
    ("AllocatedBytesPerFrame", "Allocated memory per frame", "B/frame", True),
)
PHASES = ("submission", "result")
METRICS = tuple(
    (f"{phase}_{field}", label, unit, lower_is_better)
    for phase in PHASES
    for field, label, unit, lower_is_better in BASE_METRICS
)


def load_sweep(directory):
    directory = Path(directory).expanduser().resolve()
    reports = {}
    kernel = "unknown"
    game_mode = False
    found_metadata = False
    for path in directory.glob("*.json"):
        report = json.loads(path.read_text(encoding="utf-8"))
        if not found_metadata:
            kernel = report.get("environment", {}).get("kernel", "unknown")
            game_mode = report.get("gameMode", False)
            found_metadata = True
        for item in report.get("summary", []):
            reports[(path.stem, item["backend"])] = {
                "summary": item,
                "config": report.get("config", {}),
                "comparison": {
                    result["backend"]: result
                    for result in report.get("comparison", [])
                }.get(item["backend"], {}),
            }
    if not reports:
        raise ValueError(f"No scheduler JSON reports found in {directory}")
    return {"label": directory.name, "path": directory, "reports": reports,
            "kernel": kernel, "gameMode": game_mode}


def _get_metric(report, field):
    phase, metric = field.split("_", 1)
    return report["summary"][phase][metric]


def _format_value(value, unit):
    if unit == "ms":
        return f"{value:.3f} ms"
    if unit in ("FPS", "FPS equivalent"):
        suffix = " FPS" if unit == "FPS" else " FPS equiv."
        return f"{value:,.0f}{suffix}"
    if unit == "frames":
        return f"{value:,.0f} frames"
    if unit == "MiB":
        return f"{value / (1024 * 1024):.2f} MiB"
    return f"{value:,.0f} B/frame"


def _format_delta(value, lower_is_better):
    if value is None:
        return "reference"
    if value == 0:
        css = "same"
    else:
        improved = value < 0 if lower_is_better else value > 0
        css = "better" if improved else "worse"
    return f'<span class="{css}">{value:+.1f}%</span>'


def _compatible_configs(sweeps):
    reference_config = None
    reference_graphics = {}
    for sweep in sweeps:
        for (_, backend), report in sweep["reports"].items():
            config = report["config"]
            comparable_config = {key: value for key, value in config.items() if key != "configSha256"}
            if reference_config is None:
                reference_config = comparable_config
            elif reference_config != comparable_config:
                raise ValueError(
                    f"Benchmark workload differs in {sweep['label']}; compare only matching charts and settings."
                )
            summary = report["summary"]
            graphics = (summary.get("renderer"), summary.get("viewportWidth"), summary.get("viewportHeight"))
            if any(value is None for value in graphics):
                raise ValueError(f"Missing renderer or viewport metadata for {backend} in {sweep['label']}.")
            if backend in reference_graphics and reference_graphics[backend] != graphics:
                raise ValueError(f"Graphics context or viewport changed for {backend} in {sweep['label']}.")
            reference_graphics[backend] = graphics


def _classic_sweep_table(sweep, sweep_index, selected=False):
    columns = (
        ("MeanMs", "Mean ms", "ms"),
        ("P99Ms", "p99 ms", "ms"),
        ("AverageFps", "Avg FPS", "FPS"),
        ("SlowestOnePercentFps", "1% low FPS", "FPS"),
    )
    available = sorted(
        sweep["reports"].items(),
        key=lambda item: item[1]["summary"]["result"]["MeanMs"],
    )
    comparison_by_scheduler = {}
    for (scheduler, backend), data in sweep["reports"].items():
        comparison_by_scheduler[scheduler] = data.get("comparison", {}).get("result", {})

    rows = []
    for rank, ((scheduler, backend), data) in enumerate(available, start=1):
        cells = []
        for field, _, unit in columns:
            value = data["summary"]["result"][field]
            delta = comparison_by_scheduler[scheduler].get(field + "ChangePercent")
            if delta is None:
                change_text, delta_sort = "n/a", ""
            else:
                change_text = f"{delta:+.1f}%"
                delta_sort = str(delta)
            cells.append(f'<td data-sort-value="{value}">{_format_value(value, unit)}</td>')
            cells.append(f'<td data-sort-value="{delta_sort}">{html.escape(change_text)}</td>')
        rows.append(
            f'<tr><td data-sort-value="{rank}">{rank}</td>'
            f'<th scope="row" data-sort-value="{html.escape(scheduler.lower(), quote=True)}">'
            f'{html.escape(scheduler)}</th>{"".join(cells)}</tr>'
        )

    return (
        f'<div class="classic-sweep" data-classic-sweep="{sweep_index}" '
        f'{"" if selected else "hidden"}>'
        f'<p class="classic-meta">Kernel: {html.escape(sweep["kernel"])} · '
        f'GameMode: {"enabled" if sweep["gameMode"] else "disabled"}. '
        f'Ranked by GPU-synced result mean frame time. Changes are versus this run\'s saved baseline.</p>'
        f'<div class="classic-scroll"><table class="classic-table"><thead><tr>'
        f'<th>Rank</th><th>Scheduler</th>'
        + "".join(f'<th>{title}</th><th>Change</th>' for _, title, _ in columns)
        + f'</tr></thead><tbody>{"".join(rows)}</tbody></table></div></div>'
    )


def build_html(sweeps):
    _compatible_configs(sweeps)
    keys = sorted(set.union(*(set(sweep["reports"]) for sweep in sweeps)))
    if not keys:
        raise ValueError("The selected sweep folders have no matching scheduler/backend reports.")
    active_metrics = tuple(
        metric for metric in METRICS
        if any(
            _get_metric(report, metric[0]) != 0
            for sweep in sweeps
            for report in sweep["reports"].values()
        )
    )
    omitted_zero_metrics = [metric for metric in METRICS if metric not in active_metrics]

    metric_leaders = []
    for sweep in sweeps:
        available = [key for key in keys if key in sweep["reports"]]
        if not available:
            raise ValueError(f"No scheduler reports found in {sweep['label']}.")
        phase_leaders = {}
        for field, _, _, lower_is_better in METRICS:
            best_value = (min if lower_is_better else max)(
                _get_metric(sweep["reports"][key], field) for key in available
            )
            phase_leaders[field] = {
                key for key in available
                if _get_metric(sweep["reports"][key], field) == best_value
            }
        metric_leaders.append(phase_leaders)

    group_headers = "".join(
        f'<th class="sweep-group" data-sweep-index="{index}" colspan="{len(active_metrics)}">'
        f'{html.escape(sweep["label"])}<small>Kernel: {html.escape(sweep["kernel"])} · '
        f'GameMode: {"on" if sweep["gameMode"] else "off"}</small></th>'
        for index, sweep in enumerate(sweeps)
    )
    metric_headers = []
    for sweep_index in range(len(sweeps)):
        for metric_index, (_, title, _, _) in enumerate(active_metrics):
            classes = []
            if metric_index == 0:
                classes.append("group-start")
            if metric_index == len(active_metrics) - 1:
                classes.append("group-end")
            column_index = 1 + sweep_index * len(active_metrics) + metric_index
            metric_headers.append(
                f'<th class="{" ".join(classes)}" data-metric-index="{metric_index}" '
                f'data-sweep-index="{sweep_index}"><button class="sort-button" '
                f'data-sort-column="{column_index}" data-sort-type="number">'
                f'{html.escape(title)}</button></th>'
            )

    rows = []
    for scheduler, backend in keys:
        entries = [sweep["reports"].get((scheduler, backend)) for sweep in sweeps]
        cells = []
        for sweep_index, entry in enumerate(entries):
            for metric_index, (field, _, unit, lower_is_better) in enumerate(active_metrics):
                value = _get_metric(entry, field) if entry else None
                classes = []
                if metric_index == 0:
                    classes.append("group-start")
                if metric_index == len(active_metrics) - 1:
                    classes.append("group-end")
                if value is None:
                    classes.append("missing")
                    cells.append(
                        f'<td class="{" ".join(classes)}" data-metric-index="{metric_index}" '
                        f'data-sweep-index="{sweep_index}" data-sort-value="">missing</td>'
                    )
                    continue
                reference = _get_metric(entries[0], field) if entries[0] else None
                delta = None if sweep_index == 0 or not reference else (value / reference - 1) * 100
                if delta is None:
                    classes.append("reference")
                elif delta == 0:
                    classes.append("same")
                else:
                    improved = delta < 0 if lower_is_better else delta > 0
                    classes.append("better" if improved else "worse")
                metric_leader_keys = metric_leaders[sweep_index][field]
                is_metric_leader = (scheduler, backend) in metric_leader_keys
                if is_metric_leader:
                    classes.append("lowest-median")
                    classes.append("metric-leader")
                leader_text = "TIED BEST" if len(metric_leader_keys) > 1 else "BEST"
                marker = f'<small class="lowest-label">{leader_text}</small>' if is_metric_leader else ""
                cells.append(
                    f'<td class="{" ".join(classes)}" data-metric-index="{metric_index}" '
                    f'data-sweep-index="{sweep_index}" data-sort-value="{value}">'
                    f'{_format_value(value, unit)}<small>{_format_delta(delta, lower_is_better)}</small>{marker}</td>'
                )
        rows.append(
            f'<tr><th scope="row" data-sort-value="{html.escape(scheduler.lower(), quote=True)}">'
            f'<button class="sort-button" data-sort-column="0" data-sort-type="text">'
            f'{html.escape(scheduler)}</button><small>{html.escape(backend)}</small></th>{"".join(cells)}</tr>'
        )

    metric_leader_notes = []
    for field, _, unit, lower_is_better in active_metrics:
        sweep_notes = []
        for sweep in sweeps:
            available = [key for key in keys if key in sweep["reports"]]
            ranked = sorted(
                available,
                key=lambda key: _get_metric(sweep["reports"][key], field),
                reverse=not lower_is_better,
            )
            best_value = _get_metric(sweep["reports"][ranked[0]], field)
            best_keys = [
                key for key in ranked
                if _get_metric(sweep["reports"][key], field) == best_value
            ]
            names = ", ".join(key[0] for key in best_keys)
            next_key = next((key for key in ranked if key not in best_keys), None)
            if len(best_keys) > 1:
                note = f'{sweep["label"]}: tie between {names} at {_format_value(best_value, unit)}'
            elif next_key is None:
                note = f'{sweep["label"]}: {names} only measured at {_format_value(best_value, unit)}'
            else:
                next_value = _get_metric(sweep["reports"][next_key], field)
                if best_value == 0 or next_value == 0:
                    comparison = f'at {_format_value(best_value, unit)} vs {_format_value(next_value, unit)}'
                else:
                    margin = (
                        (next_value / best_value - 1) * 100 if lower_is_better
                        else (best_value / next_value - 1) * 100
                    )
                    comparison = (
                        f'by {margin:.1f}% ({_format_value(best_value, unit)} '
                        f'vs {_format_value(next_value, unit)})'
                    )
                note = f'{sweep["label"]}: {names} leads {next_key[0]} {comparison}'
            sweep_notes.append(note)
        metric_leader_notes.append(" · ".join(sweep_notes))
    metric_leader_notes_json = json.dumps(metric_leader_notes, ensure_ascii=True).replace("<", "\\u003c")
    reference_config = next(iter(sweeps[0]["reports"].values()))["config"]
    result_phase_label = (
        "Full result (GPU-synced)" if reference_config.get("gpuSynchronized", True)
        else "Full result (pipelined)"
    )
    option_groups = []
    for phase, label in (("submission", "CPU submission"), ("result", result_phase_label)):
        options = "".join(
            f'<option value="{index}">{html.escape(title)}</option>'
            for index, (field, title, _, _) in enumerate(active_metrics)
            if field.startswith(phase + "_")
        )
        option_groups.append(f'<optgroup label="{label}">{options}</optgroup>')
    metric_options = "".join(option_groups)
    omitted_note = ""
    if omitted_zero_metrics:
        omitted_labels = sorted({
            title.replace("Frames over ", "").replace(" budget", "")
            for _, title, _, _ in omitted_zero_metrics
        })
        omitted_note = (
            "Budget counters for " + ", ".join(omitted_labels)
            + " were all zero in these reports, so they are omitted."
        )
    classic_sweeps = "".join(
        _classic_sweep_table(sweep, index, selected=index == len(sweeps) - 1)
        for index, sweep in enumerate(sweeps)
    )
    classic_options = "".join(
        f'<option value="{index}"{" selected" if index == len(sweeps) - 1 else ""}>'
        f'{html.escape(sweep["label"])}</option>'
        for index, sweep in enumerate(sweeps)
    )

    return f'''<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>SCX sweep comparison</title><style>
:root{{color-scheme:light;--ink:#172b3a;--muted:#526575;--line:#cbd6dc;--group-border:#8da2ad;--paper:#f1f5f6;--panel:#fff;--head:#e8eff1;--hover:#f4f8f8;--good:#16794b;--good-bg:#e1f3e8;--bad:#b43c34;--bad-bg:#fae8e5;--same-bg:#edf1f3;--winner:#075d5a;--winner-bg:#c9efdf}}
body.dark{{color-scheme:dark;--ink:#e7edf0;--muted:#a9b8c0;--line:#3a4b55;--group-border:#6a7f89;--paper:#10191e;--panel:#18252c;--head:#25363f;--hover:#203039;--good:#8bd5a5;--good-bg:#1e3b2b;--bad:#ffaaa1;--bad-bg:#482b2b;--same-bg:#29363d;--winner:#a4f0d7;--winner-bg:#17453d}}
*{{box-sizing:border-box}}[hidden]{{display:none!important}}body{{margin:0;background:var(--paper);color:var(--ink);font:15px/1.5 system-ui,sans-serif}}main{{max-width:1600px;margin:auto;padding:28px 20px 52px}}h1{{font-size:26px;margin:0}}.meta{{color:var(--muted);margin:4px 0 16px}}.summary{{font-weight:550}}.toolbar{{display:flex;justify-content:space-between;gap:8px;align-items:center;margin:0 0 10px}}.toolbar-actions{{display:flex;gap:8px}}label{{display:flex;align-items:center;gap:8px;font-weight:600}}select,button,input{{border:1px solid var(--line);border-radius:4px;background:var(--panel);color:var(--ink);font:inherit;padding:7px 11px}}button{{cursor:pointer}}.sort-button{{border:0;background:transparent;padding:2px 3px;font-weight:650}}button:hover{{background:var(--hover)}}section{{background:var(--panel);border:1px solid var(--line);padding:14px}}#comparison-panel:fullscreen{{width:100vw;height:100vh;max-width:none;margin:0;padding:16px;display:flex;flex-direction:column;border:0}}#comparison-panel:fullscreen .scroll{{flex:1;max-height:none;min-height:0}}.scroll,.classic-scroll{{overflow:auto;max-height:80vh}}table{{border-collapse:collapse;width:100%;font-variant-numeric:tabular-nums;white-space:nowrap}}th,td{{border-bottom:1px solid var(--line);padding:8px 10px;text-align:right}}thead th{{background:var(--head);text-align:center}}thead th small,tbody th small,td small{{display:block;color:var(--muted);font-size:12px;font-weight:400}}tbody th{{text-align:left}}.classic-table{{font-size:15px}}.classic-table td,.classic-table th{{padding:8px 10px}}.classic-table tbody tr:hover{{background:var(--hover)}}.classic-table th[aria-sort] .sort-button::after{{content:attr(data-sort-arrow)}}.classic-meta{{color:var(--muted);margin:8px 0 12px}}.classic-tools{{display:flex;justify-content:flex-end;align-items:center;gap:10px;margin-bottom:8px}}.classic-filter{{width:210px}}.detail-toggle{{margin:18px 0 8px}}.detail-heading{{margin:8px 0}}.sweep-group,.group-start{{border-left:2px solid var(--group-border)}}.sweep-group,.group-end{{border-right:2px solid var(--group-border)}}td.better{{background:var(--good-bg)}}td.worse{{background:var(--bad-bg)}}td.same{{background:var(--same-bg)}}td.metric-leader{{box-shadow:inset 0 0 0 2px var(--winner);color:var(--winner);font-weight:700}}.lowest-label{{color:var(--winner)!important;font-weight:800!important}}@media(max-width:700px){{main{{padding:16px 8px}}.toolbar{{align-items:flex-start;flex-direction:column}}}}
</style></head><body class="dark"><main><h1>SCX scheduler comparison</h1>
<p class="meta">Compact ranked results with deltas versus each sweep's saved baseline.</p>
<div class="classic-tools"><label for="classic-sweep-select">Sweep<select id="classic-sweep-select">{classic_options}</select></label><input id="classic-filter" class="classic-filter" type="search" placeholder="Filter schedulers" aria-label="Filter schedulers"><button id="classic-theme-toggle" type="button">Light mode</button></div>
{classic_sweeps}
<button id="detail-toggle" class="detail-toggle" type="button" aria-expanded="false">Show detailed comparison</button>
<section id="detailed-view" hidden><h2 class="detail-heading">Detailed metric comparison</h2>
<p class="meta">The selected metric's best scheduler is highlighted: lower frame times are better, while higher FPS is better. “Max-frame FPS equivalent” is 1000 divided by maximum frame time, not measured throughput. Values are medians of three runs; small gaps may be noise. {html.escape(omitted_note)}</p>
<p class="meta summary" id="metric-leader-summary"></p>
<section id="comparison-panel"><div class="toolbar"><label for="metric-select">Show metric<select id="metric-select">{metric_options}</select></label><div class="toolbar-actions"><button id="theme-toggle" type="button">Light mode</button><button id="fullscreen-toggle" type="button">Fullscreen table</button></div></div><div class="scroll"><table><thead><tr><th rowspan="2"><button class="sort-button" data-sort-column="0" data-sort-type="text">Scheduler</button></th>{group_headers}</tr><tr>{''.join(metric_headers)}</tr></thead><tbody>{''.join(rows)}</tbody></table></div></section></section>
</main><script>
const classicSelect=document.getElementById('classic-sweep-select');
function filterClassicRows(){{const active=document.querySelector('.classic-sweep:not([hidden])');if(!active)return;active.querySelectorAll('tbody tr').forEach(row=>row.hidden=!row.innerText.toLowerCase().includes(classicFilter.value.toLowerCase()));}}
classicSelect.addEventListener('change',()=>{{document.querySelectorAll('.classic-sweep').forEach(node=>node.hidden=Number(node.dataset.classicSweep)!==Number(classicSelect.value));filterClassicRows();}});
const classicFilter=document.getElementById('classic-filter');
classicFilter.addEventListener('input',filterClassicRows);
document.querySelectorAll('.classic-table th').forEach((header,index)=>{{const button=document.createElement('button');button.className='sort-button';button.textContent=header.textContent;header.textContent='';header.appendChild(button);button.addEventListener('click',()=>{{const table=header.closest('table'),body=table.tBodies[0],dir=button.dataset.dir==='asc'?-1:1,rows=[...body.rows];rows.sort((a,b)=>{{const x=a.cells[index].dataset.sortValue||'',y=b.cells[index].dataset.sortValue||'';const numeric=index===0||index>=2;return (numeric?Number(x)-Number(y):x.localeCompare(y))*dir;}});rows.forEach(row=>body.appendChild(row));button.dataset.dir=dir===1?'asc':'desc';}});}});
document.getElementById('detail-toggle').addEventListener('click',event=>{{const detail=document.getElementById('detailed-view'),open=detail.hidden;detail.hidden=!open;event.currentTarget.textContent=open?'Hide detailed comparison':'Show detailed comparison';event.currentTarget.setAttribute('aria-expanded',String(open));}});
const metricSelect=document.getElementById('metric-select');
const metricLeaderNotes={metric_leader_notes_json};
function showMetric(index){{document.querySelectorAll('#comparison-panel [data-metric-index]').forEach(node=>node.hidden=Number(node.dataset.metricIndex)!==index);document.querySelectorAll('.sweep-group').forEach(node=>node.colSpan=1);document.getElementById('metric-leader-summary').textContent='Best for this metric: '+metricLeaderNotes[index];}}
metricSelect.addEventListener('change',()=>showMetric(Number(metricSelect.value)));showMetric(0);
function toggleTheme(){{const dark=document.body.classList.toggle('dark');document.querySelectorAll('#classic-theme-toggle,#theme-toggle').forEach(button=>button.textContent=dark?'Light mode':'Dark mode');}}
document.getElementById('classic-theme-toggle').addEventListener('click',toggleTheme);
document.getElementById('theme-toggle').addEventListener('click',toggleTheme);
const panel=document.getElementById('comparison-panel'),fullButton=document.getElementById('fullscreen-toggle');
fullButton.addEventListener('click',async()=>{{if(document.fullscreenElement)await document.exitFullscreen();else await panel.requestFullscreen();}});
document.addEventListener('fullscreenchange',()=>fullButton.textContent=document.fullscreenElement?'Exit table fullscreen':'Fullscreen table');
const body=document.querySelector('tbody');document.querySelectorAll('button[data-sort-column]').forEach(button=>button.addEventListener('click',()=>{{const col=Number(button.dataset.sortColumn),type=button.dataset.sortType,dir=button.dataset.dir==='asc'?-1:1;const rows=[...body.rows];rows.sort((a,b)=>{{const x=a.cells[col].dataset.sortValue||'',y=b.cells[col].dataset.sortValue||'';return (type==='number'?Number(x)-Number(y):x.localeCompare(y))*dir;}});rows.forEach(row=>body.appendChild(row));button.dataset.dir=dir===1?'asc':'desc';}}));
</script></body></html>'''


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sweep_dirs", type=Path, nargs="+", help="Two or more saved sweep folders")
    parser.add_argument("-o", "--output", type=Path, default=Path.home() / "opentaiko-scx-comparison.html")
    args = parser.parse_args()
    if len(args.sweep_dirs) < 2:
        parser.error("provide at least two sweep directories")
    try:
        sweeps = [load_sweep(directory) for directory in args.sweep_dirs]
        report_html = build_html(sweeps)
    except (OSError, ValueError, json.JSONDecodeError) as error:
        parser.error(str(error))
    output = args.output.expanduser().resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(report_html, encoding="utf-8")
    print(f"Compared {len(sweeps)} sweeps; HTML report: {output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())