#!/usr/bin/env python3
"""Benchmark real autoplay chart frames without video readback or encoding."""

import argparse
import hashlib
import html
import json
import multiprocessing
import os
import platform
from pathlib import Path
import shutil
import statistics
import subprocess
import sys

from render_benchmark import ROOT, OUTPUT_DIR, load_worker

FIELDS = ("MeanMs", "P50Ms", "P95Ms", "P99Ms", "MaxMs", "AverageFps", "SlowestOnePercentFps", "WorstFrameFps", "Over120Hz", "Over60Hz", "Over30Hz", "AllocatedBytes", "AllocatedBytesPerFrame")
LOWER_IS_BETTER = frozenset(("MeanMs", "P50Ms", "P95Ms", "P99Ms", "MaxMs", "Over120Hz", "Over60Hz", "Over30Hz", "AllocatedBytes", "AllocatedBytesPerFrame"))
HIGHER_IS_BETTER = frozenset(("AverageFps", "SlowestOnePercentFps", "WorstFrameFps"))
DEFAULT_CHART = OUTPUT_DIR / "Songs" / "05 OpenTaiko Chapter V" / "180 - Katharsis Remix" / "Katharsis.tja"


def summarize(runs):
    grouped = {}
    for run in runs:
        grouped.setdefault(run["backend"], []).append(run)
    result = []
    for backend, samples in sorted(grouped.items()):
        renderers = {(sample["renderer"], sample["viewportWidth"], sample["viewportHeight"]) for sample in samples}
        if len(renderers) != 1:
            raise ValueError(f"Graphics context changed between {backend} runs.")
        renderer, viewport_width, viewport_height = renderers.pop()
        item = {"backend": backend, "renderer": renderer, "viewportWidth": viewport_width, "viewportHeight": viewport_height, "runs": len(samples)}
        for section in ("submission", "result"):
            item[section] = {field: statistics.median(sample[section][field] for sample in samples) for field in FIELDS}
        result.append(item)
    return result


def _validate_config_match(current_config, baseline_config, ignore_config_hash):
    if ignore_config_hash:
        current_config = {key: value for key, value in current_config.items() if key != "configSha256"}
        baseline_config = {key: value for key, value in baseline_config.items() if key != "configSha256"}
    if current_config != baseline_config:
        raise ValueError("Benchmark settings or chart fingerprint differ from baseline.")


def compare(current, baseline, ignore_config_hash=False):
    _validate_config_match(current["config"], baseline["config"], ignore_config_hash)
    before = {item["backend"]: item for item in baseline["summary"]}
    after = {item["backend"]: item for item in current["summary"]}
    if before.keys() != after.keys():
        raise ValueError("Benchmark backends differ from baseline.")
    comparison = []
    for backend in sorted(after):
        old, new = before[backend], after[backend]
        if (old["renderer"], old["viewportWidth"], old["viewportHeight"]) != (new["renderer"], new["viewportWidth"], new["viewportHeight"]):
            raise ValueError(f"Graphics context or viewport changed for {backend}.")
        item = {"backend": backend}
        for section in ("submission", "result"):
            item[section] = {field + "ChangePercent": round((new[section][field] / old[section][field] - 1) * 100, 2)
                             if old[section][field] else None for field in FIELDS}
        comparison.append(item)
    return comparison


def regression_findings(current, baseline, ignore_config_hash=False):
    _validate_config_match(current["config"], baseline["config"], ignore_config_hash)
    before = {item["backend"]: item for item in baseline["summary"]}
    after = {item["backend"]: item for item in current["summary"]}
    if before.keys() != after.keys():
        raise ValueError("Benchmark backends differ from baseline.")
    findings = []
    for backend, new in sorted(after.items()):
        old = before[backend]
        if (old["renderer"], old["viewportWidth"], old["viewportHeight"]) != (new["renderer"], new["viewportWidth"], new["viewportHeight"]):
            raise ValueError(f"Graphics context or viewport changed for {backend}.")
        for phase in ("submission", "result"):
            for field in FIELDS:
                before_value = old[phase][field]
                after_value = new[phase][field]
                worse = (field in LOWER_IS_BETTER and after_value > before_value) or (
                    field in HIGHER_IS_BETTER and after_value < before_value)
                if worse:
                    findings.append(f"{backend} {phase} {field}: {float(before_value):g} -> {float(after_value):g}")
    return findings


def build_launch_command(command, gamemoderun=False):
    return ["gamemoderun", *command] if gamemoderun else command


def load_baseline(path):
    if not path.is_file():
        raise ValueError(
            f"Baseline report not found: {path}\n"
            "This is the BEFORE run. First run the benchmark without --compare and save it with:\n"
            f"  python3 benchmarks/gameplay_benchmark.py --backend vulkan --output {path}\n"
            "Then use --compare with that report for the AFTER run."
        )
    return json.loads(path.read_text())


def _format_table(headers, rows):
    widths = [max(len(str(value)) for value in column) for column in zip(headers, *rows)]
    lines = ["| " + " | ".join(str(value).ljust(width) for value, width in zip(headers, widths)) + " |",
             "|-" + "-|-".join("-" * width for width in widths) + "-|"]
    lines.extend("| " + " | ".join(str(value).ljust(width) for value, width in zip(row, widths)) + " |"
                 for row in rows)
    return "\n".join(lines)


def _environment_label(environment):
    system = environment.get("system", "unknown")
    kernel = environment.get("kernel", "unknown")
    architecture = environment.get("architecture")
    label = f"{system} {kernel}"
    return f"{label} ({architecture})" if architecture else label


def _format_value(value, unit):
    if unit == "FPS":
        return f"{value:,.0f} FPS"
    return f"{value:,.3f} ms"


def format_report(report, baseline=None):
    config = report["config"]
    environment = report.get("environment", {})
    if baseline is not None:
        before_environment = baseline.get("environment", {})
        heading = f"Kernel: {_environment_label(before_environment)} -> {_environment_label(environment)}"
    else:
        heading = f"Kernel: {_environment_label(environment)}"
    players = len(config["difficulties"])
    chart = Path(config["chart"]).name
    lines = [
        "Gameplay benchmark",
        heading,
        (f"Workload: {chart}, {players} player(s), {config['width']}x{config['height']}, "
         f"{config['frames']} frames, {config['cpuLoad']} CPU-load workers, "
            f"{report['summary'][0]['runs']} run(s), "
            f"{'GPU-synced' if config['gpuSynchronized'] else 'pipelined'}, "
            f"GameMode {'enabled' if report.get('gameMode') else 'disabled'}"),
    ]
    for item in report["summary"]:
        lines.append(f"Renderer ({item['backend']}): {item['renderer']}")

    before_by_backend = {item["backend"]: item for item in baseline["summary"]} if baseline is not None else {}
    comparison_by_backend = {item["backend"]: item for item in report.get("comparison", [])}
    metrics = (("Mean frame time", "MeanMs", "ms"), ("p99 frame time", "P99Ms", "ms"),
               ("Maximum frame time", "MaxMs", "ms"), ("Average benchmark FPS", "AverageFps", "FPS"),
               ("1% low throughput", "SlowestOnePercentFps", "FPS"))
    for current in report["summary"]:
        backend = current["backend"]
        for section in ("submission", "result"):
            phase = "submission" if section == "submission" else (
                "result (GPU-synced)" if config["gpuSynchronized"] else "result (pipelined)")
            lines.append("")
            lines.append(f"{backend} / {phase}")
            rows = []
            if baseline is not None:
                previous = before_by_backend[backend]
                changes = comparison_by_backend[backend][section]
                for label, field, unit in metrics:
                    delta = changes[field + "ChangePercent"]
                    change = f"{delta:+.1f}%" if delta is not None else "n/a"
                    rows.append([label, _format_value(previous[section][field], unit),
                                 _format_value(current[section][field], unit), change])
                lines.append(_format_table(["Metric", "Before", "Current", "Change"], rows))
            else:
                values = current[section]
                rows = [[label, _format_value(values[field], unit)] for label, field, unit in metrics]
                lines.append(_format_table(["Metric", "Value"], rows))
    lines.extend(["", "Frame-time metrics (mean/p99/max): lower is better. FPS metrics: higher is better.",
                  "FPS values are uncapped benchmark throughput, not displayed FPS. "
                  "Negative time changes and positive FPS changes are improvements."])
    return "\n".join(lines)


def build_html_report(report, baseline=None):
    data = {
        "config": report["config"],
        "gameMode": report.get("gameMode", False),
        "current": report["runs"],
        "baseline": baseline["runs"] if baseline else [],
        "currentKernel": report.get("environment", {}),
        "baselineKernel": baseline.get("environment", {}) if baseline else {},
    }
    payload = json.dumps(data, separators=(",", ":"), ensure_ascii=True).replace("<", "\\u003c")
    title = html.escape(Path(report["config"]["chart"]).name)
    vendor_dir = Path(__file__).resolve().parent / "vendor"
    uplot_js = (vendor_dir / "uPlot.iife.min.js").read_text(encoding="utf-8")
    uplot_css = (vendor_dir / "uPlot.min.css").read_text(encoding="utf-8")
    uplot_license = html.escape((vendor_dir / "LICENSE-uPlot.txt").read_text(encoding="utf-8"))
    template = r'''<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>OpenTaiko benchmark: __TITLE__</title>
<style>
:root{color-scheme:light;--ink:#172b3a;--muted:#526575;--line:#d5dfe5;--paper:#f4f7f8;--panel:#fff;--before:#d9822b;--after:#087e8b}
*{box-sizing:border-box}body{margin:0;background:var(--paper);color:var(--ink);font:15px/1.5 system-ui,sans-serif}
main{max-width:1120px;margin:0 auto;padding:32px 22px 56px}h1{font-size:26px;margin:0 0 4px}h2{font-size:18px;margin:0 0 14px}
.meta{color:var(--muted);margin:0 0 22px}.controls{display:flex;flex-wrap:wrap;gap:14px;align-items:end;margin:20px 0}
label{display:grid;gap:5px;font-weight:650}select{font:inherit;padding:8px 34px 8px 10px;border:1px solid #9aabb6;border-radius:4px;background:white;color:var(--ink)}
section{background:var(--panel);border:1px solid var(--line);padding:18px;margin-top:14px}
.timeline{display:block;width:100%;height:60px;image-rendering:pixelated}#graph{height:360px}
.chart-tools{display:flex;justify-content:flex-end;margin-bottom:8px}.chart-tools button{font:inherit;padding:6px 10px;border:1px solid #9aabb6;border-radius:4px;background:#fff;color:var(--ink);cursor:pointer}
.note{font-size:13px;color:var(--muted);margin:8px 0 0}details{margin-top:22px;color:var(--muted);font-size:13px}details pre{white-space:pre-wrap;overflow-wrap:anywhere;background:#fff;padding:12px;border:1px solid var(--line)}
@media(max-width:600px){main{padding:22px 12px 40px}section{padding:12px}#graph{height:300px}}
</style>
</head>
<body><main>
<h1>Gameplay benchmark</h1><p class="meta" id="meta"></p>
<div class="controls"><label>Backend<select id="backend"></select></label><label>Metric phase<select id="phase"><option value="result">Full frame (GPU-synced)</option><option value="submission">CPU submission</option></select></label></div>
<section><h2>Frame time by frame</h2><div class="chart-tools"><button id="reset-zoom" type="button">Reset zoom</button></div><div id="graph" aria-label="Interactive frame-time comparison graph"></div><p class="note">Hover for exact values, click legend labels to hide a series, and drag across the plot to zoom. Double-click or use Reset zoom to restore the full run. Lower frame time is better.</p></section>
<section><h2>Frame-time timeline</h2><canvas class="timeline" id="timeline" aria-label="Per-frame frame-time heat strip"></canvas><div id="tooltip"></div><p class="note">Each bar is one frame; slower frames are warmer in color. This is a frame-time timeline, not a call-stack flamegraph: the benchmark does not collect stack samples.</p></section>
<p class="note">Benchmark FPS is uncapped throughput, not displayed gameplay FPS. Results are hidden and VSync-off.</p>
<details><summary>Chart library license</summary><pre>__UPLOT_LICENSE__</pre></details>
</main>
<script id="report-data" type="application/json">__REPORT_DATA__</script>
<script>__UPLOT_JS__</script>
<script>
const data=JSON.parse(document.getElementById('report-data').textContent);
const backend=document.getElementById('backend'),phase=document.getElementById('phase'),graph=document.getElementById('graph'),timeline=document.getElementById('timeline'),resetZoom=document.getElementById('reset-zoom');
const tooltip=document.getElementById('tooltip');
const backends=[...new Set(data.current.map(r=>r.backend))];
for(const name of backends){const option=document.createElement('option');option.value=name;option.textContent=name;backend.append(option)}
const label=e=>[e.system,e.kernel,e.architecture].filter(Boolean).join(' ');
const beforeName=data.baseline.length?('Before: '+label(data.baselineKernel)):'Run';
const afterName=data.baseline.length?('Current: '+label(data.currentKernel)):label(data.currentKernel);
document.getElementById('meta').textContent=`${data.config.chart.split(/[\\/]/).pop()} · ${data.config.difficulties.length} player(s) · ${data.config.width}×${data.config.height} · ${data.config.frames} frames · ${data.config.cpuLoad} CPU-load workers · GameMode ${data.gameMode?'on':'off'}`;
function median(values){values.sort((a,b)=>a-b);const n=values.length;return n%2?values[(n-1)/2]:(values[n/2-1]+values[n/2])/2}
function series(runs,name,section){const matches=runs.filter(r=>r.backend===name);if(!matches.length)return[];const count=Math.min(...matches.map(r=>r[section].SamplesMs.length));return Array.from({length:count},(_,i)=>median(matches.map(r=>r[section].SamplesMs[i])))}
function setup(canvas){const ratio=window.devicePixelRatio||1,w=canvas.clientWidth,h=canvas.clientHeight;canvas.width=Math.round(w*ratio);canvas.height=Math.round(h*ratio);const ctx=canvas.getContext('2d');ctx.setTransform(ratio,0,0,ratio,0,0);return{ctx,w,h}}
let chart;
function renderChart(){if(chart)chart.destroy();const name=backend.value,section=phase.value,old=series(data.baseline,name,section),current=series(data.current,name,section),count=current.length,x=Array.from({length:count},(_,i)=>i+1);const values=data.baseline.length?[x,old,current]:[x,current];const chartSeries=[{label:'Frame'}];if(data.baseline.length)chartSeries.push({label:beforeName,stroke:'#d9822b',width:1.5});chartSeries.push({label:afterName,stroke:'#087e8b',width:1.8});
chart=new uPlot({title:`${name} · ${section==='result'?(data.config.gpuSynchronized?'GPU-synced':'pipelined'):'CPU submission'}`,width:graph.clientWidth,height:graph.clientHeight,scales:{x:{time:false}},series:chartSeries,axes:[{label:'Frame'},{label:'Frame time (ms)'}],legend:{show:true},cursor:{drag:{x:true,y:false,setScale:true},focus:{prox:16}},hooks:{ready:[plot=>{plot.over.addEventListener('wheel',event=>{event.preventDefault();const scale=plot.scales.x,min=scale.min,max=scale.max;if(min==null||max==null)return;const rect=plot.over.getBoundingClientRect(),anchor=plot.posToVal(event.clientX-rect.left,'x'),factor=event.deltaY<0?0.8:1.25,low=Math.max(1,anchor+(min-anchor)*factor),high=Math.min(count,anchor+(max-anchor)*factor);if(high-low>1)plot.setScale('x',{min:low,max:high})},{passive:false});plot.over.addEventListener('dblclick',()=>plot.setScale('x',{min:1,max:count}))}]}},values,graph);
const{ctx,w,h}=setup(timeline),scale=Math.max(...current,0.001);ctx.clearRect(0,0,w,h);current.forEach((value,index)=>{const x=index*w/current.length,next=(index+1)*w/current.length;ctx.fillStyle=`hsl(${120*(1-value/scale)},72%,46%)`;ctx.fillRect(x,0,Math.max(1,next-x),h)});timeline._values=current;
}
backend.addEventListener('change',renderChart);phase.addEventListener('change',renderChart);window.addEventListener('resize',renderChart);resetZoom.addEventListener('click',()=>chart?.setScale('x',{min:1,max:data.config.frames}));
timeline.addEventListener('pointermove',event=>{const values=timeline._values||[];if(!values.length)return;const rect=timeline.getBoundingClientRect(),index=Math.min(values.length-1,Math.floor((event.clientX-rect.left)/rect.width*values.length));tooltip.textContent=`Frame ${index+1}: ${values[index].toFixed(3)} ms`;tooltip.style.display='block';tooltip.style.left=(event.clientX+12)+'px';tooltip.style.top=(event.clientY+12)+'px'});timeline.addEventListener('pointerleave',()=>tooltip.style.display='none');renderChart();
</script></body></html>'''
    template = template.replace("__TITLE__", title).replace("__REPORT_DATA__", payload)
    template = template.replace("__UPLOT_LICENSE__", uplot_license)
    template = template.replace("__UPLOT_JS__", uplot_js)
    return template.replace("</style>", uplot_css + "\n</style>")


def run_once(backend, args, chart):
    env = os.environ.copy()
    env["LD_LIBRARY_PATH"] = str(OUTPUT_DIR / "Libs" / "linux-x64") + os.pathsep + env.get("LD_LIBRARY_PATH", "")
    if args.jit == "optimized":
        env["DOTNET_TieredCompilation"] = "0"
    else:
        env.pop("DOTNET_TieredCompilation", None)
        env.pop("COMPlus_TieredCompilation", None)
    if backend == "opengl":
        env["SDL_VIDEODRIVER"] = "x11"
    command = [str(OUTPUT_DIR / "OpenTaiko"), "--mode=benchmark", "--chart", str(chart),
               "--difficulties", args.difficulties, "--size", f"{args.width}x{args.height}",
               "--fps", str(args.virtual_fps), "--frames", str(args.frames), "--warmup", str(args.warmup), "-p", backend]
    if not args.pipelined:
        command.append("--gpu-sync")
    command = build_launch_command(command, args.gamemoderun)
    result = subprocess.run(command, cwd=OUTPUT_DIR, env=env, text=True, capture_output=True, timeout=args.timeout)
    if result.returncode:
        raise RuntimeError(f"{backend} gameplay benchmark failed ({result.returncode}):\n{result.stdout}\n{result.stderr}")
    rows = [json.loads(line[len("[gamebench] "):]) for line in result.stdout.splitlines() if line.startswith("[gamebench] {")]
    if len(rows) != 1 or not rows[0]["complete"]:
        raise RuntimeError(f"{backend} did not return one completed gameplay result:\n{result.stdout}\n{result.stderr}")
    row = rows[0]
    if (row["width"], row["height"], row["warmup"], row["gpuSynchronized"]) != (args.width, args.height, args.warmup, not args.pipelined):
        raise RuntimeError(f"{backend} reported unexpected benchmark settings.")
    if row["viewportWidth"] <= 0 or row["viewportHeight"] <= 0:
        raise RuntimeError(f"{backend} reported an invalid gameplay viewport.")
    for section in ("submission", "result"):
        if row[section]["Frames"] != args.frames or len(row[section]["SamplesMs"]) != args.frames:
            raise RuntimeError(f"{backend} did not return all gameplay frame samples.")
    return {**row, "backend": backend}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--chart", type=Path, default=DEFAULT_CHART, help="Chart in the configured song list; default: bundled Katharsis.")
    parser.add_argument("--backend", action="append", choices=("vulkan", "opengl"))
    parser.add_argument("--difficulties", default="3", help="Comma-separated difficulty indices, one per autoplay player.")
    parser.add_argument("--width", type=int, default=1280)
    parser.add_argument("--height", type=int, default=720)
    parser.add_argument("--frames", type=int, default=1800)
    parser.add_argument("--warmup", type=int, default=900)
    parser.add_argument("--virtual-fps", type=int, default=60)
    parser.add_argument("--repeats", type=int, default=3)
    parser.add_argument("--jit", choices=("optimized", "default"), default="optimized")
    parser.add_argument("--cpu-load", type=int, default=0)
    parser.add_argument("--pipelined", action="store_true", help="Do not force GPU completion every frame.")
    parser.add_argument("--gamemoderun", action="store_true", help="Launch OpenTaiko through GameMode.")
    parser.add_argument("--timeout", type=int, default=180)
    parser.add_argument("--no-build", action="store_true")
    parser.add_argument("--output", type=Path)
    parser.add_argument("--compare", type=Path)
    parser.add_argument("--fail-on-regression", action="store_true", help="Exit nonzero if any compared median metric regresses; use repeated runs to reduce noise.")
    parser.add_argument("--ignore-config-hash", action="store_true",
                        help="Allow comparison when only the Config.ini hash differs; other settings must still match.")
    parser.add_argument("--html-report", type=Path, help="Write a self-contained HTML graph and frame-time timeline.")
    parser.add_argument("--json-stdout", action="store_true", help="Print the full JSON report instead of the summary table.")
    args = parser.parse_args()
    if args.gamemoderun and not shutil.which("gamemoderun"):
        parser.error("--gamemoderun requires gamemoderun to be installed and available in PATH.")
    try:
        difficulties = [int(value) for value in args.difficulties.split(",")]
    except ValueError:
        parser.error("--difficulties must be comma-separated integers from 0 to 4.")
    if not (1 <= len(difficulties) <= 5 and all(0 <= value <= 4 for value in difficulties)
            and 64 <= args.width <= 4096 and 64 <= args.height <= 4096 and 1 <= args.frames <= 100000
            and 0 <= args.warmup <= 100000 and 10 <= args.virtual_fps <= 240 and 1 <= args.repeats <= 100
            and 0 <= args.cpu_load <= 16 and args.timeout > 0):
        parser.error("Invalid workload, difficulty, repeat, CPU load, or timeout setting.")
    args.difficulties = ",".join(str(value) for value in difficulties)
    if args.ignore_config_hash and not args.compare:
        parser.error("--ignore-config-hash requires --compare.")
    if args.fail_on_regression and not args.compare:
        parser.error("--fail-on-regression requires --compare")
    if args.output and args.compare and args.output.resolve() == args.compare.resolve():
        parser.error("--output and --compare must name different files.")
    if args.html_report and any(path and args.html_report.resolve() == path.resolve()
                                for path in (args.output, args.compare)):
        parser.error("--html-report must use a different file from --output and --compare.")
    baseline = load_baseline(args.compare) if args.compare else None
    if not args.no_build:
        subprocess.run(["dotnet", "build", str(ROOT / "OpenTaiko" / "OpenTaiko.csproj"), "--configuration", "Release", "--no-restore"], check=True, stdout=sys.stderr)
    chart = args.chart.resolve()
    if not chart.is_file():
        raise ValueError(f"Chart does not exist: {chart}")
    backends = sorted(set(args.backend or ["vulkan", "opengl"]))
    config_path = OUTPUT_DIR / "Config.ini"
    config_hash = hashlib.sha256(config_path.read_bytes()).hexdigest() if config_path.is_file() else None
    config = {"chart": str(chart), "chartSha256": hashlib.sha256(chart.read_bytes()).hexdigest(), "configSha256": config_hash, "backends": backends,
              "difficulties": difficulties, "width": args.width, "height": args.height, "frames": args.frames,
              "warmup": args.warmup, "virtualFps": args.virtual_fps, "jit": args.jit,
              "cpuLoad": args.cpu_load, "gpuSynchronized": not args.pipelined}
    stop = multiprocessing.Event()
    workers = [multiprocessing.Process(target=load_worker, args=(stop,)) for _ in range(args.cpu_load)]
    try:
        for worker in workers:
            worker.start()
        runs = []
        for repetition in range(args.repeats):
            for backend in backends:
                print(f"Running gameplay {backend} ({repetition + 1}/{args.repeats}), CPU load: {args.cpu_load}", file=sys.stderr)
                runs.append(run_once(backend, args, chart))
    finally:
        stop.set()
        for worker in workers:
            if worker.pid is not None:
                worker.join()
    report = {"config": config, "runs": runs, "summary": summarize(runs), "gameMode": args.gamemoderun}
    report["environment"] = {"system": platform.system(), "kernel": platform.release(),
                              "architecture": platform.machine()}
    if baseline is not None:
        report["comparison"] = compare(report, baseline, ignore_config_hash=args.ignore_config_hash)
    regressions = regression_findings(report, baseline, ignore_config_hash=args.ignore_config_hash) if args.fail_on_regression else []
    if args.output:
        args.output.write_text(json.dumps(report, indent=2) + "\n")
    if args.html_report:
        args.html_report.write_text(build_html_report(report, baseline), encoding="utf-8")
        print(f"HTML report: {args.html_report}", file=sys.stderr)
    if args.json_stdout:
        print(json.dumps(report, indent=2))
    else:
        print(format_report(report, baseline))
    if regressions:
        raise ValueError("No-regression gate failed:\n  " + "\n  ".join(regressions))


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"Gameplay benchmark error: {error}", file=sys.stderr)
        sys.exit(1)