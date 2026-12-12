#!/usr/bin/env python3
"""Summarize per-scheduler gameplay benchmark reports."""

import argparse
import csv
import json
from pathlib import Path

PHASES = ("result", "submission")
METRICS = ("MeanMs", "P99Ms", "MaxMs", "AverageFps", "SlowestOnePercentFps")
CSV_FIELDS = ["scheduler", "backend", "gameMode"] + [
    f"{phase}_{metric}{suffix}"
    for phase in PHASES
    for metric in METRICS
    for suffix in ("", "ChangePercent")
]


def collect_rows(reports_dir):
    rows = []
    for report_path in sorted(Path(reports_dir).glob("*.json")):
        report = json.loads(report_path.read_text(encoding="utf-8"))
        changes_by_backend = {
            item["backend"]: item for item in report.get("comparison", [])
        }
        for summary in report.get("summary", []):
            backend = summary["backend"]
            changes = changes_by_backend.get(backend, {})
            row = {"scheduler": report_path.stem, "backend": backend,
                   "gameMode": report.get("gameMode", False)}
            for phase in PHASES:
                for metric in METRICS:
                    row[f"{phase}_{metric}"] = summary[phase][metric]
                    row[f"{phase}_{metric}ChangePercent"] = changes.get(phase, {}).get(
                        f"{metric}ChangePercent"
                    )
            rows.append(row)
    return sorted(rows, key=lambda row: (row["backend"], row["result_MeanMs"]))


def _format_delta(value):
    return f"{value:+.1f}%" if value is not None else "n/a"


def write_summary(reports_dir, rows):
    reports_dir = Path(reports_dir)
    game_modes = {row["gameMode"] for row in rows}
    game_mode_label = "enabled" if game_modes == {True} else (
        "disabled" if game_modes == {False} else "mixed")
    csv_path = reports_dir / "summary.csv"
    with csv_path.open("w", newline="", encoding="utf-8") as output:
        writer = csv.DictWriter(output, fieldnames=CSV_FIELDS)
        writer.writeheader()
        writer.writerows(rows)

    lines = [
        "# SCX Scheduler Benchmark Comparison",
        "",
        f"GameMode: {game_mode_label}.",
        "Ranked by GPU-synced result mean frame time (lower is better).",
        "Changes are versus the `--compare` baseline.",
        "",
        "| Rank | Scheduler | Mean ms | Change | p99 ms | Change | Avg FPS | Change | 1% low FPS | Change |",
        "|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]
    for rank, row in enumerate(rows, start=1):
        lines.append(
            f"| {rank} | {row['scheduler']} | {row['result_MeanMs']:.3f} | "
            f"{_format_delta(row['result_MeanMsChangePercent'])} | "
            f"{row['result_P99Ms']:.3f} | {_format_delta(row['result_P99MsChangePercent'])} | "
            f"{row['result_AverageFps']:.0f} | {_format_delta(row['result_AverageFpsChangePercent'])} | "
            f"{row['result_SlowestOnePercentFps']:.0f} | "
            f"{_format_delta(row['result_SlowestOnePercentFpsChangePercent'])} |"
        )
    markdown_path = reports_dir / "summary.md"
    markdown_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    return csv_path, markdown_path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reports_dir", type=Path)
    args = parser.parse_args()

    rows = collect_rows(args.reports_dir)
    if not rows:
        parser.error(f"No benchmark JSON reports found in {args.reports_dir}.")
    csv_path, markdown_path = write_summary(args.reports_dir, rows)
    print(f"Compared {len(rows)} scheduler result(s), ranked by result mean frame time.")
    print(markdown_path.read_text(encoding="utf-8"))
    print(f"CSV: {csv_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
