import unittest

from forgecore_bench.models import BenchmarkResult, Metric
from forgecore_bench.scoring import apply_rules, overall_status, suite_score


class ScoringTests(unittest.TestCase):
    def test_failed_gate_changes_status_and_score(self):
        result = BenchmarkResult(
            test_id="llm-serving",
            name="Serving",
            status="pass",
            started_at="now",
            duration_seconds=1,
            metrics={"success_rate": Metric("success_rate", 0.5)},
        )
        outcomes = apply_rules(
            [result],
            [{"test": "llm-serving", "metric": "success_rate", "op": ">=", "value": 0.99, "severity": "fail"}],
        )
        self.assertFalse(outcomes[0].passed)
        self.assertEqual(result.status, "fail")
        self.assertEqual(overall_status([result]), "fail")
        self.assertEqual(suite_score([result]), 0)

    def test_rules_for_unscheduled_tests_are_omitted(self):
        result = BenchmarkResult(
            test_id="cpu",
            name="CPU",
            status="pass",
            started_at="now",
            duration_seconds=1,
            metrics={"rate": Metric("rate", 10)},
        )
        outcomes = apply_rules(
            [result],
            [{"test": "llm-serving", "metric": "success_rate", "op": ">=", "value": 0.99, "severity": "fail"}],
        )
        self.assertEqual(outcomes, [])
        self.assertEqual(result.status, "pass")


if __name__ == "__main__":
    unittest.main()
