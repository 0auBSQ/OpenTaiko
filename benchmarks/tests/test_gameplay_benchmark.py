import sys
import tempfile
from pathlib import Path
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import gameplay_benchmark as benchmark


def sample(value, renderer="renderer"):
    metrics = {field: value for field in benchmark.FIELDS}
    return {"backend": "vulkan", "renderer": renderer, "viewportWidth": 1280, "viewportHeight": 720, "submission": metrics, "result": dict(metrics)}


class GameplayBenchmarkTests(unittest.TestCase):
    def test_gamemoderun_wraps_game_command_when_enabled(self):
        command = ["/game/OpenTaiko", "--mode=benchmark"]
        self.assertEqual(benchmark.build_launch_command(command, gamemoderun=True),
                         ["gamemoderun", *command])
        self.assertEqual(benchmark.build_launch_command(command), command)

    def test_missing_baseline_explains_first_run(self):
        path = Path(tempfile.gettempdir()) / "missing-gameplay-baseline.json"
        with self.assertRaisesRegex(ValueError, "This is the BEFORE run") as error:
            benchmark.load_baseline(path)
        self.assertIn("without --compare", str(error.exception))
        self.assertIn(f"--output {path}", str(error.exception))

    def test_summary_and_comparison(self):
        before = {"config": {}, "summary": benchmark.summarize([sample(4), sample(6), sample(5)])}
        after = {"config": {}, "summary": benchmark.summarize([sample(4)])}
        self.assertEqual(before["summary"][0]["result"]["P99Ms"], 5)
        self.assertEqual(benchmark.compare(after, before)[0]["result"]["P99MsChangePercent"], -20)

    def test_no_regression_gate_rejects_latency_fps_allocation_and_zero_count_losses(self):
        before_run = sample(1)
        after_run = sample(1)
        before_run["result"].update({"MeanMs": 1, "SlowestOnePercentFps": 100,
                                     "AllocatedBytesPerFrame": 0, "Over120Hz": 0})
        after_run["result"].update({"MeanMs": 1.1, "SlowestOnePercentFps": 99,
                                    "AllocatedBytesPerFrame": 1, "Over120Hz": 1})
        before = {"config": {}, "summary": [before_run]}
        after = {"config": {}, "summary": [after_run]}

        findings = benchmark.regression_findings(after, before)

        self.assertEqual(len(findings), 4)
        self.assertTrue(any("MeanMs" in finding for finding in findings))
        self.assertTrue(any("SlowestOnePercentFps" in finding for finding in findings))
        self.assertTrue(any("AllocatedBytesPerFrame" in finding for finding in findings))
        self.assertTrue(any("Over120Hz" in finding for finding in findings))

    def test_no_regression_gate_accepts_improvements_and_equal_metrics(self):
        before_run = sample(1)
        after_run = sample(1)
        before_run["result"].update({"MeanMs": 1, "SlowestOnePercentFps": 100, "MaxMs": 1})
        after_run["result"].update({"MeanMs": 0.9, "SlowestOnePercentFps": 101, "MaxMs": 1})
        before = {"config": {}, "summary": [sample(1)]}
        after = {"config": {}, "summary": [sample(1)]}
        before["summary"][0]["result"].update(before_run["result"])
        after["summary"][0]["result"].update(after_run["result"])

        self.assertEqual(benchmark.regression_findings(after, before), [])

    def test_regression_gate_can_ignore_only_config_file_hash(self):
        before = {"config": {"configSha256": "before", "frames": 60},
                  "summary": benchmark.summarize([sample(1)])}
        after = {"config": {"configSha256": "after", "frames": 60},
                 "summary": benchmark.summarize([sample(1)])}

        with self.assertRaisesRegex(ValueError, "fingerprint"):
            benchmark.regression_findings(after, before)
        self.assertEqual(benchmark.regression_findings(after, before, ignore_config_hash=True), [])

    def test_comparison_can_ignore_only_config_file_hash(self):
        before = {"config": {"configSha256": "before", "chartSha256": "same", "frames": 60},
                  "summary": benchmark.summarize([sample(4)])}
        after = {"config": {"configSha256": "after", "chartSha256": "same", "frames": 60},
                 "summary": benchmark.summarize([sample(2)])}
        with self.assertRaisesRegex(ValueError, "fingerprint"):
            benchmark.compare(after, before)
        self.assertEqual(benchmark.compare(after, before, ignore_config_hash=True)[0]["result"]["MeanMsChangePercent"], -50)

        after["config"]["frames"] = 120
        with self.assertRaisesRegex(ValueError, "fingerprint"):
            benchmark.compare(after, before, ignore_config_hash=True)

    def test_format_report_shows_kernel_and_metrics(self):
        report = {
            "config": {"chart": "/songs/test.tja", "difficulties": [3], "width": 1280,
                       "height": 720, "frames": 60, "cpuLoad": 2, "gpuSynchronized": True},
            "environment": {"system": "Linux", "kernel": "6.12.1", "architecture": "x86_64"},
            "summary": benchmark.summarize([sample(4)]),
        }
        output = benchmark.format_report(report)
        self.assertIn("Kernel: Linux 6.12.1 (x86_64)", output)
        self.assertIn("| Metric", output)
        self.assertIn("Mean frame time", output)
        self.assertIn("Frame-time metrics (mean/p99/max): lower is better. FPS metrics: higher is better.", output)
        self.assertIn("result (GPU-synced)", output)

    def test_format_comparison_shows_kernel_pair_and_deltas(self):
        config = {"chart": "/songs/test.tja", "difficulties": [3], "width": 1280,
                  "height": 720, "frames": 60, "cpuLoad": 2, "gpuSynchronized": True}
        before = {
            "config": config,
            "environment": {"system": "Linux", "kernel": "6.12.1", "architecture": "x86_64"},
            "summary": benchmark.summarize([sample(4)]),
        }
        after = {
            "config": config,
            "environment": {"system": "Linux", "kernel": "6.12.2", "architecture": "x86_64"},
            "summary": benchmark.summarize([sample(2)]),
        }
        after["comparison"] = benchmark.compare(after, before)
        output = benchmark.format_report(after, before)
        self.assertIn("6.12.1 (x86_64) -> Linux 6.12.2 (x86_64)", output)
        self.assertIn("4.000 ms", output)
        self.assertIn("-50.0%", output)

    def test_html_report_contains_comparison_graph_and_frame_timeline(self):
        config = {"chart": "/songs/test.tja", "difficulties": [3], "width": 1280,
                  "height": 720, "frames": 2, "cpuLoad": 0, "gpuSynchronized": True}
        before_run = sample(4)
        after_run = sample(2)
        before_run["submission"]["SamplesMs"] = [4.0, 5.0]
        before_run["result"]["SamplesMs"] = [4.0, 5.0]
        after_run["submission"]["SamplesMs"] = [2.0, 3.0]
        after_run["result"]["SamplesMs"] = [2.0, 3.0]
        before = {"config": config, "environment": {"kernel": "6.12.1"}, "runs": [before_run]}
        after = {"config": config, "environment": {"kernel": "6.12.2"}, "runs": [after_run]}

        report_html = benchmark.build_html_report(after, before)

        self.assertIn("Frame time by frame", report_html)
        self.assertIn("Frame-time timeline", report_html)
        self.assertIn("not a call-stack flamegraph", report_html)
        self.assertIn("new uPlot(", report_html)
        self.assertIn("Reset zoom", report_html)
        self.assertIn("The MIT License (MIT)", report_html)
        self.assertIn("Copyright (c) 2022 Leon Sorokin", report_html)
        self.assertIn('"SamplesMs":[4.0,5.0]', report_html)
        self.assertIn('"SamplesMs":[2.0,3.0]', report_html)

    def test_comparison_rejects_different_chart_or_renderer(self):
        before = {"config": {"chartSha256": "a"}, "summary": benchmark.summarize([sample(1)])}
        after = {"config": {"chartSha256": "b"}, "summary": benchmark.summarize([sample(1)])}
        with self.assertRaisesRegex(ValueError, "fingerprint"):
            benchmark.compare(after, before)
        after["config"] = before["config"]
        after["summary"] = benchmark.summarize([sample(1, "different")])
        with self.assertRaisesRegex(ValueError, "Graphics context"):
            benchmark.compare(after, before)

    def test_summary_rejects_renderer_changes(self):
        with self.assertRaisesRegex(ValueError, "Graphics context"):
            benchmark.summarize([sample(1), sample(2, "different")])


if __name__ == "__main__":
    unittest.main()