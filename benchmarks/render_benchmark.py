#!/usr/bin/env python3
"""Run repeatable OpenTaiko GPU sprite benchmarks and compare saved results."""

import argparse
import json
import multiprocessing
import os
from pathlib import Path
import statistics
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
OUTPUT_DIR = ROOT / "OpenTaiko" / "bin" / "Release" / "net10.0"
SCENARIOS = {"static", "mixed", "rotated", "noise", "song_objects", "song_rotated", "camera_changes", "gradient", "cropped_flipped", "scaled"}
METRICS = ("submitP50Ms", "submitP95Ms", "submitP99Ms", "completeP50Ms", "completeP95Ms", "completeP99Ms", "completeMaxMs")


def load_worker(stop):
    value = 1
    while not stop.is_set():
        for index in range(5000):
            value = (value * 1664525 + index + 1013904223) & 0xFFFFFFFF


def summarize(runs):
    grouped = {}
    for run in runs:
        key = (run["backend"], run["scenario"])
        grouped.setdefault(key, []).append(run)
    summary = []
    for (backend, scenario), samples in sorted(grouped.items()):
        hashes = {sample["sha256"] for sample in samples}
        if len(hashes) != 1:
            raise ValueError(f"Nondeterministic output for {backend}/{scenario}: {sorted(hashes)}")
        renderers = {sample["renderer"] for sample in samples}
        if len(renderers) != 1:
            raise ValueError(f"Graphics context changed between runs for {backend}/{scenario}.")
        entry = {"backend": backend, "scenario": scenario, "sha256": hashes.pop(), "renderer": renderers.pop(), "runs": len(samples)}
        entry.update({metric: statistics.median(sample[metric] for sample in samples) for metric in METRICS})
        entry["allocatedBytes"] = max(sample["allocatedBytes"] for sample in samples)
        summary.append(entry)
    return summary


def compare(current, baseline):
    if current["config"] != baseline["config"]:
        raise ValueError("Benchmark settings differ from baseline; use the same size, frame count, draw count, backends, and load.")
    before = {(item["backend"], item["scenario"]): item for item in baseline["summary"]}
    after = {(item["backend"], item["scenario"]): item for item in current["summary"]}
    if before.keys() != after.keys():
        raise ValueError("Benchmark scenarios differ from baseline.")
    comparisons = []
    for key in sorted(after):
        old, new = before[key], after[key]
        if old["renderer"] != new["renderer"]:
            raise ValueError(f"Graphics context changed for {key[0]}/{key[1]}.")
        if old["sha256"] != new["sha256"]:
            raise ValueError(f"Framebuffer changed for {key[0]}/{key[1]}: {old['sha256']} != {new['sha256']}")
        item = {"backend": key[0], "scenario": key[1], "pixelsMatch": True}
        for metric in METRICS:
            item[metric + "ChangePercent"] = round((new[metric] / old[metric] - 1) * 100, 2) if old[metric] else None
        comparisons.append(item)
    return comparisons


def regressions(comparisons, limit):
    return [item for item in comparisons if item["completeP99MsChangePercent"] is not None
            and item["completeP99MsChangePercent"] > limit]


def run_once(backend, args):
    env = os.environ.copy()
    env.update({"OPENTAIKO_RENDER_BENCH": "1", "OPENTAIKO_RENDER_WIDTH": str(args.width),
                "OPENTAIKO_RENDER_HEIGHT": str(args.height), "OPENTAIKO_RENDER_FRAMES": str(args.frames),
                "OPENTAIKO_RENDER_DRAWS": str(args.draws), "OPENTAIKO_RENDER_WARMUP": str(args.warmup)})
    if args.jit == "optimized":
        env["DOTNET_TieredCompilation"] = "0"
    else:
        env.pop("DOTNET_TieredCompilation", None)
        env.pop("COMPlus_TieredCompilation", None)
    env["LD_LIBRARY_PATH"] = str(OUTPUT_DIR / "Libs" / "linux-x64") + os.pathsep + env.get("LD_LIBRARY_PATH", "")
    if backend == "opengl":
        env["SDL_VIDEODRIVER"] = "x11"
    command = [str(OUTPUT_DIR / "OpenTaiko"), "--mode=checkgl", "--hidden", "-p", backend]
    result = subprocess.run(command, cwd=OUTPUT_DIR, env=env, text=True, capture_output=True, timeout=args.timeout)
    if result.returncode:
        raise RuntimeError(f"{backend} benchmark failed ({result.returncode}):\n{result.stdout}\n{result.stderr}")
    rows = [json.loads(line[len("[renderbench] "):]) for line in result.stdout.splitlines() if line.startswith("[renderbench] {")]
    if {row["scenario"] for row in rows} != SCENARIOS or len(rows) != len(SCENARIOS):
        raise RuntimeError(f"{backend} benchmark did not return all scenarios:\n{result.stdout}\n{result.stderr}")
    for row in rows:
        if (row["width"], row["height"], row["frames"], row["draws"], row["warmup"]) != (args.width, args.height, args.frames, args.draws, args.warmup):
            raise RuntimeError(f"{backend}/{row['scenario']} reported unexpected benchmark settings.")
        if len(row["submitSamplesMs"]) != args.frames or len(row["completeSamplesMs"]) != args.frames:
            raise RuntimeError(f"{backend}/{row['scenario']} did not return all frame samples.")
    renderer = next((line for line in result.stdout.splitlines() if line.startswith("[checkgl] OK")), "")
    if not renderer:
        raise RuntimeError(f"{backend} benchmark did not report its graphics context.")
    return [{**row, "backend": backend, "renderer": renderer} for row in rows]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--backend", action="append", choices=("vulkan", "opengl"), help="Repeat to select backends; default: both.")
    parser.add_argument("--repeats", type=int, default=3)
    parser.add_argument("--width", type=int, default=640)
    parser.add_argument("--height", type=int, default=360)
    parser.add_argument("--frames", type=int, default=120)
    parser.add_argument("--draws", type=int, default=400)
    parser.add_argument("--warmup", type=int, default=100)
    parser.add_argument("--jit", choices=("optimized", "default"), default="optimized", help="Use fully optimized JIT for stable comparisons, or default tiered JIT.")
    parser.add_argument("--cpu-load", type=int, default=0, help="Number of background CPU load processes; default: 0.")
    parser.add_argument("--timeout", type=int, default=120)
    parser.add_argument("--no-build", action="store_true")
    parser.add_argument("--output", type=Path, help="Write raw samples and summary to this JSON file.")
    parser.add_argument("--compare", type=Path, help="Compare against a prior JSON file; fail if pixels differ.")
    parser.add_argument("--max-p99-regression", type=float, help="Fail if any completion p99 increases by more than this percentage; requires --compare.")
    args = parser.parse_args()
    backends = sorted(set(args.backend or ["vulkan", "opengl"]))
    if not (1 <= args.repeats <= 100 and 64 <= args.width <= 4096 and 64 <= args.height <= 4096
            and 10 <= args.frames <= 10000 and 1 <= args.draws <= 20000 and 1 <= args.warmup <= 10000
            and 0 <= args.cpu_load <= 16 and args.timeout > 0):
        parser.error("Invalid workload size, repeats, CPU load, or timeout.")
    if args.max_p99_regression is not None and (not args.compare or not 0 <= args.max_p99_regression <= 10000):
        parser.error("--max-p99-regression requires --compare and a nonnegative finite percentage.")
    if not args.no_build:
        subprocess.run(["dotnet", "build", str(ROOT / "OpenTaiko" / "OpenTaiko.csproj"), "--configuration", "Release", "--no-restore"], check=True, stdout=sys.stderr)
    config = {"backends": backends, "width": args.width, "height": args.height, "frames": args.frames,
              "draws": args.draws, "warmup": args.warmup, "jit": args.jit, "cpuLoad": args.cpu_load}
    stop = multiprocessing.Event()
    workers = [multiprocessing.Process(target=load_worker, args=(stop,)) for _ in range(args.cpu_load)]
    try:
        for worker in workers:
            worker.start()
        runs = []
        for repetition in range(args.repeats):
            for backend in backends:
                print(f"Running {backend} ({repetition + 1}/{args.repeats}), CPU load: {args.cpu_load}", file=sys.stderr)
                runs.extend(run_once(backend, args))
    finally:
        stop.set()
        for worker in workers:
            if worker.pid is not None:
                worker.join()
    report = {"config": config, "runs": runs, "summary": summarize(runs)}
    if args.compare:
        report["comparison"] = compare(report, json.loads(args.compare.read_text()))
    if args.max_p99_regression is not None:
        report["regressions"] = regressions(report["comparison"], args.max_p99_regression)
    output = json.dumps(report, indent=2)
    if args.output:
        args.output.write_text(output + "\n")
    print(json.dumps({key: value for key, value in report.items() if key != "runs"}, indent=2) if args.output else output)
    if report.get("regressions"):
        raise RuntimeError(f"Completion p99 regression exceeded {args.max_p99_regression}% in {len(report['regressions'])} scenarios.")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"Benchmark error: {error}", file=sys.stderr)
        sys.exit(1)