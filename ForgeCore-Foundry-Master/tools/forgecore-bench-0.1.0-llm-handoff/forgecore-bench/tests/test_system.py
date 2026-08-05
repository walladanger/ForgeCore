import unittest

from forgecore_bench.system import detect_gpu_vendor, query_gpu_adapters
from forgecore_bench.telemetry import build_sampling_tiers


class SystemTests(unittest.TestCase):
    def test_gpu_vendor_detection_covers_common_vendors(self):
        self.assertEqual(detect_gpu_vendor("NVIDIA GeForce RTX 3090"), "NVIDIA")
        self.assertEqual(detect_gpu_vendor("AMD Radeon RX 7900 XTX"), "AMD")
        self.assertEqual(detect_gpu_vendor("Intel Arc A770"), "Intel")

    def test_query_gpu_adapters_preserves_nvidia_telemetry_adapter(self):
        adapters = query_gpu_adapters(
            [
                {
                    "name": "NVIDIA GeForce RTX 3090",
                    "driver_version": "610.62",
                    "memory.total": 24576.0,
                    "uuid": "GPU-test",
                }
            ]
        )
        self.assertGreaterEqual(len(adapters), 1)
        self.assertEqual(adapters[0]["vendor"], "NVIDIA")
        self.assertEqual(adapters[0]["telemetry_provider"], "nvidia-smi")

    def test_sampling_tiers_are_sorted_and_include_finest(self):
        tiers = build_sampling_tiers(75)
        self.assertEqual(tiers, sorted(tiers))
        self.assertEqual(tiers[0], 75)
        self.assertIn(250, tiers)


if __name__ == "__main__":
    unittest.main()
