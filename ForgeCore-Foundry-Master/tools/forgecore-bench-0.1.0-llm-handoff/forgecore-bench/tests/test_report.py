import unittest

from forgecore_bench.models import BenchmarkResult, Metric, RunResult
from forgecore_bench.report import build_report


class ReportTests(unittest.TestCase):
    def test_report_escapes_untrusted_text(self):
        run = RunResult(
            schema_version="1.0",
            run_id="test",
            profile="smoke<script>",
            package_version="0.1.0",
            started_at="2026-08-01T00:00:00+00:00",
            finished_at="2026-08-01T00:00:01+00:00",
            duration_seconds=1,
            status="pass",
            host={"cpu": {"model": "CPU", "logical_cores": 1}, "ram": {"gib": 1}, "gpus": []},
            config={},
            results=[
                BenchmarkResult(
                    test_id="test",
                    name="<img src=x onerror=alert(1)>",
                    status="pass",
                    started_at="2026-08-01T00:00:00+00:00",
                    duration_seconds=1,
                    metrics={"value": Metric("value", 1)},
                )
            ],
            score=100,
        )
        page = build_report(run.to_dict())
        self.assertNotIn("<script>", page)
        self.assertNotIn("<img src=x", page)
        self.assertIn("&lt;script&gt;", page)


if __name__ == "__main__":
    unittest.main()

