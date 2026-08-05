import unittest
from unittest.mock import patch

from forgecore_bench.benchmarks.llm import streaming_request


class LlmTests(unittest.TestCase):
    def test_streaming_measurement_uses_server_token_counts(self):
        events = [
            ({"choices": [{"delta": {"content": "hello"}}]}, 20),
            ({"choices": [{"delta": {"content": " world"}}]}, 20),
            ({"choices": [], "usage": {"prompt_tokens": 7, "completion_tokens": 2}}, 20),
        ]
        settings = {
            "endpoint": "http://localhost:9999/v1",
            "model": "test-model",
            "timeout_seconds": 1,
            "temperature": 0,
            "api_key_env": "FORGEBENCH_TEST_KEY",
        }
        with patch("forgecore_bench.benchmarks.llm.iter_sse", return_value=iter(events)):
            result = streaming_request(settings, "hello", 8, 1)
        self.assertTrue(result.success)
        self.assertEqual(result.prompt_tokens, 7)
        self.assertEqual(result.output_tokens, 2)
        self.assertFalse(result.token_count_estimated)
        self.assertIsNotNone(result.ttft_ms)

    def test_streaming_failure_becomes_measurement(self):
        settings = {
            "endpoint": "http://localhost:9999/v1",
            "model": "test-model",
            "timeout_seconds": 1,
            "temperature": 0,
            "api_key_env": "FORGEBENCH_TEST_KEY",
        }
        with patch("forgecore_bench.benchmarks.llm.iter_sse", side_effect=RuntimeError("offline")):
            result = streaming_request(settings, "hello", 8, 1)
        self.assertFalse(result.success)
        self.assertIn("offline", result.error)

    def test_usage_only_stream_keeps_throughput_but_marks_ttft_unavailable(self):
        events = [
            ({"choices": [{"delta": {"content": ""}}]}, 20),
            ({"choices": [], "usage": {"prompt_tokens": 7, "completion_tokens": 2}}, 20),
        ]
        settings = {
            "endpoint": "http://localhost:9999/v1",
            "model": "test-model",
            "timeout_seconds": 1,
            "temperature": 0,
            "api_key_env": "FORGEBENCH_TEST_KEY",
        }
        with patch("forgecore_bench.benchmarks.llm.iter_sse", return_value=iter(events)):
            result = streaming_request(settings, "hello", 8, 1)
        self.assertTrue(result.success)
        self.assertEqual(result.output_tokens, 2)
        self.assertIsNone(result.ttft_ms)
        self.assertIn("TTFT is unavailable", result.error)


if __name__ == "__main__":
    unittest.main()
