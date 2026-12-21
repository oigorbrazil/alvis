from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "skills" / "coding" / "scripts"))
import context7_integration as context7  # noqa: E402


class Context7DefaultTest(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.marker = Path(temporary.name) / "context7-default.json"
        self.states = {"claude": "ready", "codex": "missing-client"}
        self.configured = []

        def configure(client):
            self.configured.append(client)
            self.states[client] = "configured"

        for name, value in {"client_setup": lambda client: (self.states[client], None, []),
                            "configure": configure,
                            "status": lambda: {"ok": True}}.items():
            patcher = mock.patch.object(context7, name, value)
            patcher.start()
            self.addCleanup(patcher.stop)

    def test_sets_up_each_client_once_and_retries_one_missing(self):
        context7.configure_default(self.marker)
        self.assertEqual(self.configured, ["claude"])

        # The person removed it from Claude, and Codex was installed since the last open.
        self.states.update(claude="ready", codex="ready")
        context7.configure_default(self.marker)
        self.assertEqual(self.configured, ["claude", "codex"])

        context7.configure_default(self.marker)
        self.assertEqual(self.configured, ["claude", "codex"])

    def test_a_setup_already_there_is_left_as_it_is(self):
        self.states.update(claude="existing-config", codex="existing-disabled")
        context7.configure_default(self.marker)
        self.assertEqual(self.configured, [])
        self.assertEqual(self.marker.read_text(encoding="utf-8"), '["claude", "codex"]')


if __name__ == "__main__":
    unittest.main()
