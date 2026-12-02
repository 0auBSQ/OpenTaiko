import sys
from pathlib import Path
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import gameplay_benchmark as benchmark


def sample(value, renderer="renderer"):
    metrics = {field: value for field in benchmark.FIELDS}
    return {"backend": "vulkan", "renderer": renderer, "viewportWidth": 1280, "viewportHeight": 720, "submission": metrics, "result": metrics}


class GameplayBenchmarkTests(unittest.TestCase):
    def test_summary_and_comparison(self):
        before = {"config": {}, "summary": benchmark.summarize([sample(4), sample(6), sample(5)])}
        after = {"config": {}, "summary": benchmark.summarize([sample(4)])}
        self.assertEqual(before["summary"][0]["result"]["P99Ms"], 5)
        self.assertEqual(benchmark.compare(after, before)[0]["result"]["P99MsChangePercent"], -20)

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