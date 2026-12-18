import json
import sys
import tempfile
from pathlib import Path
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import summarize_scx_sweep as summary


def report(mean_ms, change_percent, game_mode=False):
    metrics = {
        "MeanMs": mean_ms,
        "P99Ms": mean_ms + 0.1,
        "MaxMs": mean_ms + 0.2,
        "AverageFps": 1000 / mean_ms,
        "SlowestOnePercentFps": 100,
    }
    changes = {metric + "ChangePercent": change_percent for metric in summary.METRICS}
    return {
        "gameMode": game_mode,
        "summary": [{"backend": "vulkan", "result": metrics, "submission": metrics}],
        "comparison": [{"backend": "vulkan", "result": changes, "submission": changes}],
    }


class ScxSweepSummaryTests(unittest.TestCase):
    def test_ranks_reports_and_writes_baseline_deltas(self):
        with tempfile.TemporaryDirectory() as directory:
            reports_dir = Path(directory)
            (reports_dir / "lavd.json").write_text(json.dumps(report(0.4, 10.0, game_mode=True)))
            (reports_dir / "bpfland.json").write_text(json.dumps(report(0.3, -5.0, game_mode=True)))

            rows = summary.collect_rows(reports_dir)
            csv_path, markdown_path = summary.write_summary(reports_dir, rows)

            self.assertEqual([row["scheduler"] for row in rows], ["bpfland", "lavd"])
            self.assertEqual(rows[0]["result_MeanMsChangePercent"], -5.0)
            markdown = markdown_path.read_text()
            self.assertIn("GameMode: enabled.", markdown)
            self.assertIn("| 1 | bpfland | 0.300 | -5.0%", markdown)
            self.assertIn("| 2 | lavd | 0.400 | +10.0%", markdown)
            self.assertIn("scheduler,backend,gameMode,result_MeanMs", csv_path.read_text())


if __name__ == "__main__":
    unittest.main()
