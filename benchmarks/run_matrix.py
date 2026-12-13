#!/usr/bin/env python3
"""Run the rendering benchmark across standard resolution and CPU-load profiles."""

import argparse
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
RUNNER = ROOT / "benchmarks" / "render_benchmark.py"
PROFILES = (
    ("640x360-idle", 640, 360, 400, 0),
    ("1920x1080-idle", 1920, 1080, 2000, 0),
    ("1920x1080-cpu-load", 1920, 1080, 2000, 2),
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-dir", type=Path, required=True)
    parser.add_argument("--baseline-dir", type=Path)
    parser.add_argument("--backend", action="append", choices=("vulkan", "opengl"))
    parser.add_argument("--repeats", type=int, default=3)
    parser.add_argument("--frames", type=int, default=120)
    parser.add_argument("--warmup", type=int, default=100)
    parser.add_argument("--jit", choices=("optimized", "default"), default="optimized")
    parser.add_argument("--max-p99-regression", type=float)
    parser.add_argument("--no-build", action="store_true")
    args = parser.parse_args()
    if args.max_p99_regression is not None and not args.baseline_dir:
        parser.error("--max-p99-regression requires --baseline-dir.")
    for name, *_ in PROFILES:
        report = args.output_dir / (name + ".json")
        if report.exists():
            parser.error(f"Refusing to overwrite {report}.")
        if args.baseline_dir and not (args.baseline_dir / (name + ".json")).is_file():
            parser.error(f"Missing baseline for {name}.")
    args.output_dir.mkdir(parents=True, exist_ok=True)
    if not args.no_build:
        subprocess.run(["dotnet", "build", str(ROOT / "OpenTaiko" / "OpenTaiko.csproj"), "--configuration", "Release", "--no-restore"], check=True)
    for name, width, height, draws, cpu_load in PROFILES:
        print(f"\n=== {name} ===", file=sys.stderr, flush=True)
        command = [sys.executable, str(RUNNER), "--no-build", "--repeats", str(args.repeats), "--frames", str(args.frames),
                   "--warmup", str(args.warmup), "--jit", args.jit, "--width", str(width), "--height", str(height),
                   "--draws", str(draws), "--cpu-load", str(cpu_load), "--output", str(args.output_dir / (name + ".json"))]
        for backend in args.backend or []:
            command.extend(("--backend", backend))
        if args.baseline_dir:
            command.extend(("--compare", str(args.baseline_dir / (name + ".json"))))
        if args.max_p99_regression is not None:
            command.extend(("--max-p99-regression", str(args.max_p99_regression)))
        subprocess.run(command, check=True, stdout=subprocess.DEVNULL)
    print(f"Benchmark reports: {args.output_dir}")


if __name__ == "__main__":
    try:
        main()
    except (OSError, subprocess.SubprocessError) as error:
        print(f"Benchmark matrix error: {error}", file=sys.stderr)
        sys.exit(1)