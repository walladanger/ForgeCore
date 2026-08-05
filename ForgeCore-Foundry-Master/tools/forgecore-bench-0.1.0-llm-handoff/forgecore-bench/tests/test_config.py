import unittest

from forgecore_bench.config import DEFAULT_CONFIG, deep_merge, sanitized_config, validate_config


class ConfigTests(unittest.TestCase):
    def test_storage_profiles_are_rejected(self):
        config = deep_merge(DEFAULT_CONFIG, {"external": {"phoronix": {"profiles": ["pts/fio"]}}})
        with self.assertRaisesRegex(ValueError, "Storage/filesystem"):
            validate_config(config)

    def test_unapproved_profiles_are_rejected(self):
        config = deep_merge(DEFAULT_CONFIG, {"external": {"phoronix": {"profiles": ["pts/unknown"]}}})
        with self.assertRaisesRegex(ValueError, "not allowlisted"):
            validate_config(config)

    def test_api_key_is_removed_from_saved_config(self):
        config = deep_merge(DEFAULT_CONFIG, {"llm": {"api_key": "secret"}})
        self.assertNotIn("api_key", sanitized_config(config)["llm"])


if __name__ == "__main__":
    unittest.main()

