import copy
import importlib.util
from pathlib import Path
import unittest

MODULE_PATH = Path(__file__).resolve().parents[1] / "render_benchmark.py"
SPEC = importlib.util.spec_from_file_location("render_benchmark", MODULE_PATH)
benchmark = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(benchmark)


def sample(value, image="same", renderer="renderer"):
    result = {"backend": "vulkan", "scenario": "static", "sha256": image, "renderer": renderer, "allocatedBytes": 0}
    result.update({metric: value for metric in benchmark.METRICS})
    return result


class RenderBenchmarkTests(unittest.TestCase):
    def test_summary_uses_median_and_maximum_allocations(self):
        runs = [sample(1), sample(5), sample(3)]
        runs[0]["allocatedBytes"] = 16
        summary = benchmark.summarize(runs)
        self.assertEqual(summary[0]["completeP99Ms"], 3)
        self.assertEqual(summary[0]["allocatedBytes"], 16)
        self.assertEqual(summary[0]["runs"], 3)

    def test_summary_rejects_nondeterministic_images(self):
        with self.assertRaisesRegex(ValueError, "Nondeterministic"):
            benchmark.summarize([sample(1), sample(1, image="different")])

    def test_summary_rejects_renderer_changes(self):
        with self.assertRaisesRegex(ValueError, "Graphics context changed"):
            benchmark.summarize([sample(1), sample(1, renderer="other")])

    def test_comparison_reports_improvement(self):
        baseline = {"config": {}, "summary": benchmark.summarize([sample(4)])}
        current = {"config": {}, "summary": benchmark.summarize([sample(3)])}
        comparison = benchmark.compare(current, baseline)
        self.assertEqual(comparison[0]["completeP99MsChangePercent"], -25)
        self.assertTrue(comparison[0]["pixelsMatch"])

    def test_comparison_rejects_changed_images_and_settings(self):
        baseline = {"config": {}, "summary": benchmark.summarize([sample(1)])}
        current = {"config": {}, "summary": benchmark.summarize([sample(1, image="different")])}
        with self.assertRaisesRegex(ValueError, "Framebuffer changed"):
            benchmark.compare(current, baseline)
        current = copy.deepcopy(baseline)
        current["config"]["width"] = 1280
        with self.assertRaisesRegex(ValueError, "settings differ"):
            benchmark.compare(current, baseline)

    def test_comparison_rejects_changed_renderers(self):
        baseline = {"config": {}, "summary": benchmark.summarize([sample(1)])}
        current = {"config": {}, "summary": benchmark.summarize([sample(1, renderer="other")])}
        with self.assertRaisesRegex(ValueError, "Graphics context changed"):
            benchmark.compare(current, baseline)

    def test_regression_gate_only_reports_values_above_threshold(self):
        baseline = {"config": {}, "summary": benchmark.summarize([sample(10)])}
        current = {"config": {}, "summary": benchmark.summarize([sample(12)])}
        comparison = benchmark.compare(current, baseline)
        self.assertEqual(len(benchmark.regressions(comparison, 19)), 1)
        self.assertEqual(benchmark.regressions(comparison, 21), [])


if __name__ == "__main__":
    unittest.main()