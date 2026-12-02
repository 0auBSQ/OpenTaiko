#!/usr/bin/env python3
"""Benchmark real autoplay chart frames without video readback or encoding."""

import argparse
import hashlib
import json
import multiprocessing
import os
import platform
from pathlib import Path
import statistics
import subprocess
import sys

from render_benchmark import ROOT, OUTPUT_DIR, load_worker

FIELDS = ("MeanMs", "P50Ms", "P95Ms", "P99Ms", "MaxMs", "AverageFps", "SlowestOnePercentFps", "WorstFrameFps", "Over120Hz", "Over60Hz", "Over30Hz", "AllocatedBytes", "AllocatedBytesPerFrame")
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


def compare(current, baseline):
    if current["config"] != baseline["config"]:
        raise ValueError("Benchmark settings or chart fingerprint differ from baseline.")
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
            f"{'GPU-synced' if config['gpuSynchronized'] else 'pipelined'}"),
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
    lines.extend(["", "FPS values are uncapped benchmark throughput, not displayed FPS. "
                  "Negative time changes and positive FPS changes are improvements."])
    return "\n".join(lines)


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
    parser.add_argument("--timeout", type=int, default=180)
    parser.add_argument("--no-build", action="store_true")
    parser.add_argument("--output", type=Path)
    parser.add_argument("--compare", type=Path)
    parser.add_argument("--json-stdout", action="store_true", help="Print the full JSON report instead of the summary table.")
    args = parser.parse_args()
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
    if args.output and args.compare and args.output.resolve() == args.compare.resolve():
        parser.error("--output and --compare must name different files.")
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
    report = {"config": config, "runs": runs, "summary": summarize(runs)}
    report["environment"] = {"system": platform.system(), "kernel": platform.release(),
                              "architecture": platform.machine()}
    baseline = None
    if args.compare:
        baseline = json.loads(args.compare.read_text())
        report["comparison"] = compare(report, baseline)
    if args.output:
        args.output.write_text(json.dumps(report, indent=2) + "\n")
    if args.json_stdout:
        print(json.dumps(report, indent=2))
    else:
        print(format_report(report, baseline))


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"Gameplay benchmark error: {error}", file=sys.stderr)
        sys.exit(1)