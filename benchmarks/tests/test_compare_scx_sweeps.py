import json
import sys
import tempfile
from pathlib import Path
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import compare_scx_sweeps as compare


def make_report(mean_ms):
    metrics = {
        "MeanMs": mean_ms,
        "P50Ms": mean_ms * 0.9,
        "P95Ms": mean_ms * 1.5,
        "P99Ms": mean_ms * 2,
        "MaxMs": mean_ms * 3,
        "AverageFps": 1000 / mean_ms,
        "SlowestOnePercentFps": 100,
        "WorstFrameFps": 50,
        "Over120Hz": 0,
        "Over60Hz": 1,
        "Over30Hz": 2,
        "AllocatedBytes": 10_000_000,
        "AllocatedBytesPerFrame": 5000,
    }
    return {
        "gameMode": False,
        "config": {"chartSha256": "same", "frames": 1800},
        "environment": {"kernel": f"kernel-{mean_ms}"},
        "summary": [{
            "backend": "vulkan",
                "renderer": "ANGLE Vulkan",
                "viewportWidth": 1280,
                "viewportHeight": 720,
            "submission": metrics,
            "result": metrics,
        }],
    }


class CompareScxSweepsTests(unittest.TestCase):
    def test_builds_comparison_for_multiple_sweeps(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            directories = [root / "run-a", root / "run-b", root / "run-c"]
            for directory, mean_ms in zip(directories, (0.4, 0.3, 0.5)):
                directory.mkdir()
                (directory / "cake.json").write_text(json.dumps(make_report(mean_ms)))
                (directory / "bpfland.json").write_text(json.dumps(make_report(mean_ms + 0.1)))

            sweeps = [compare.load_sweep(directory) for directory in directories]
            report_html = compare.build_html(sweeps)

            self.assertIn("SCX scheduler comparison", report_html)
            self.assertIn("run-a", report_html)
            self.assertIn("run-b", report_html)
            self.assertIn("Kernel: kernel-0.4", report_html)
            self.assertEqual(report_html.count("<table>"), 1)
            self.assertIn("99th percentile frame time", report_html)
            self.assertIn('class="sweep-group" data-sweep-index="0" colspan="24">run-a', report_html)
            self.assertIn(".group-start{border-left:2px solid var(--group-border)}", report_html)
            detailed_view = report_html.split('id="detailed-view"', 1)[1]
            table_body = detailed_view.split("<tbody>", 1)[1].split("</tbody>", 1)[0]
            self.assertLess(table_body.index("0.400 ms"), table_body.index("0.800 ms"))
            self.assertLess(table_body.index("0.800 ms"), table_body.index("2,500 FPS"))
            self.assertLess(table_body.index("2,500 FPS"), table_body.index("0.300 ms"))
            self.assertIn("-25.0%", report_html)
            self.assertIn("+25.0%", report_html)
            self.assertIn('id="metric-leader-summary"', report_html)
            self.assertIn("Best for this metric:", report_html)
            self.assertIn(">BEST</small>", report_html)
            best_badges = report_html.count('class="lowest-label">BEST</small>')
            tied_badges = report_html.count('class="lowest-label">TIED BEST</small>')
            self.assertEqual(best_badges + tied_badges, 108)
            self.assertIn('class="lowest-label">TIED BEST</small>', report_html)
            self.assertNotIn("Lowest median count", report_html)
            self.assertIn('data-sort-column="1" data-sort-type="number"', report_html)
            self.assertIn("small gaps may be noise", report_html)
            self.assertIn("25.0%", report_html)
            self.assertIn('td.better{background:var(--good-bg)}', report_html)
            self.assertIn('id="theme-toggle"', report_html)
            self.assertIn('id="fullscreen-toggle"', report_html)
            self.assertIn('id="classic-sweep-select"', report_html)
            self.assertIn('id="classic-filter"', report_html)
            self.assertIn('<body class="dark">', report_html)
            self.assertIn('id="classic-theme-toggle"', report_html)
            self.assertIn("function toggleTheme()", report_html)
            self.assertIn("Rank</th><th>Scheduler</th>", report_html)
            self.assertIn("data-classic-sweep=\"2\"", report_html)
            self.assertIn('id="metric-select"', report_html)
            self.assertIn("showMetric(Number(metricSelect.value))", report_html)
            self.assertEqual(report_html.count('<option value="'), 27)
            self.assertIn('label="CPU submission"', report_html)
            self.assertIn('label="Full result (GPU-synced)"', report_html)
            self.assertIn("Budget counters for 120 Hz were all zero", report_html)
            self.assertIn("Frames over 60 Hz budget", report_html)
            self.assertIn("Allocated memory per frame", report_html)
            self.assertIn("Max-frame FPS equivalent", report_html)
            self.assertIn("1000 divided by maximum frame time, not measured throughput", report_html)
            self.assertIn("panel.requestFullscreen()", report_html)
            self.assertIn('data-sort-column="0"', report_html)
            self.assertIn('data-sort-column="13"', report_html)
            self.assertIn("rows.forEach(row=>body.appendChild(row))", report_html)
            self.assertIn("Kernel: kernel-0.4 · GameMode: off", report_html)

    def test_rejects_workload_mismatch(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            directories = [root / "run-a", root / "run-b"]
            for directory in directories:
                directory.mkdir()
            (directories[0] / "cake.json").write_text(json.dumps(make_report(0.4)))
            changed = make_report(0.3)
            changed["config"]["frames"] = 900
            (directories[1] / "cake.json").write_text(json.dumps(changed))

            sweeps = [compare.load_sweep(directory) for directory in directories]
            with self.assertRaisesRegex(ValueError, "workload differs"):
                compare.build_html(sweeps)

    def test_incomplete_sweep_keeps_measured_scheduler_and_marks_missing(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            complete, partial = root / "complete", root / "partial"
            complete.mkdir()
            partial.mkdir()
            (complete / "cake.json").write_text(json.dumps(make_report(0.3)))
            (complete / "bpfland.json").write_text(json.dumps(make_report(0.4)))
            (partial / "beerland.json").write_text(json.dumps(make_report(0.35)))

            report_html = compare.build_html([
                compare.load_sweep(complete),
                compare.load_sweep(partial),
            ])

            self.assertIn("beerland", report_html)
            self.assertIn('data-sort-value="">missing</td>', report_html)
            self.assertIn("partial: beerland only measured at", report_html)

    def test_rejects_renderer_or_viewport_mismatch_within_sweep(self):
        with tempfile.TemporaryDirectory() as temporary:
            reports_dir = Path(temporary) / "run-a"
            reports_dir.mkdir()
            (reports_dir / "cake.json").write_text(json.dumps(make_report(0.4)))
            changed = make_report(0.5)
            changed["summary"][0]["viewportWidth"] = 1920
            (reports_dir / "bpfland.json").write_text(json.dumps(changed))

            with self.assertRaisesRegex(ValueError, "Graphics context or viewport changed"):
                compare._compatible_configs([compare.load_sweep(reports_dir)])

    def test_rejects_workload_mismatch_within_sweep(self):
        with tempfile.TemporaryDirectory() as temporary:
            reports_dir = Path(temporary) / "run-a"
            reports_dir.mkdir()
            (reports_dir / "cake.json").write_text(json.dumps(make_report(0.4)))
            changed = make_report(0.5)
            changed["config"]["frames"] = 900
            (reports_dir / "bpfland.json").write_text(json.dumps(changed))

            with self.assertRaisesRegex(ValueError, "workload differs"):
                compare._compatible_configs([compare.load_sweep(reports_dir)])

    def test_rejects_missing_graphics_metadata(self):
        with tempfile.TemporaryDirectory() as temporary:
            reports_dir = Path(temporary)
            report = make_report(0.4)
            del report["summary"][0]["renderer"]
            (reports_dir / "cake.json").write_text(json.dumps(report))

            with self.assertRaisesRegex(ValueError, "Missing renderer or viewport metadata"):
                compare._compatible_configs([compare.load_sweep(reports_dir)])

    def test_zero_budget_overrun_winner_is_reported_without_division_by_zero(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            baseline, candidate = root / "baseline", root / "candidate"
            baseline.mkdir()
            candidate.mkdir()
            (baseline / "cake.json").write_text(json.dumps(make_report(0.4)))
            (baseline / "bpfland.json").write_text(json.dumps(make_report(0.5)))
            winner = make_report(0.4)
            slower = make_report(0.5)
            slower["summary"][0]["result"]["Over120Hz"] = 1
            (candidate / "cake.json").write_text(json.dumps(winner))
            (candidate / "bpfland.json").write_text(json.dumps(slower))

            report_html = compare.build_html([
                compare.load_sweep(baseline),
                compare.load_sweep(candidate),
            ])

            self.assertIn("candidate: cake leads bpfland", report_html)
            self.assertIn("0 frames vs 1 frames", report_html)


if __name__ == "__main__":
    unittest.main()
