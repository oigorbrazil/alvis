import tempfile
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'skills/coding/scripts'))
from app_preferences import preferences


class AppPreferencesTest(unittest.TestCase):
    def test_shared_preferences_persist_and_invalid_updates_do_not_change_them(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.assertEqual(preferences(root=root)['theme'], 'light')
            preferences({'theme': 'dark', 'notifications': False}, root)
            self.assertEqual(preferences(root=root)['theme'], 'dark')
            self.assertFalse(preferences(root=root)['notifications'])
            for invalid in ({'theme': 'unknown'}, {'theme': 'light', 'notifications': 'yes'}, {'path': 'outside'}):
                with self.assertRaises(ValueError):
                    preferences(invalid, root)
            self.assertEqual(preferences(root=root)['theme'], 'dark')
            self.assertFalse(preferences(root=root)['notifications'])


if __name__ == '__main__':
    unittest.main()
