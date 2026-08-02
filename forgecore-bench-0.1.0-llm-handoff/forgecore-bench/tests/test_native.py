import unittest

from forgecore_bench.benchmarks.native import MemoryBenchmark
from forgecore_bench.config import DEFAULT_CONFIG, deep_merge


class NativeTests(unittest.TestCase):
    def test_memory_benchmark_stays_in_memory(self):
        config = deep_merge(DEFAULT_CONFIG, {"native": {"memory_mib": 8, "memory_repeats": 1}})
        result = MemoryBenchmark().run(config)
        self.assertEqual(result.status, "pass")
        self.assertTrue(result.metrics["integrity_ok"].value)
        self.assertIn("no files", result.details["method"])


if __name__ == "__main__":
    unittest.main()

