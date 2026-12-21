import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "skills" / "coding" / "scripts"))

from agent_conversation import WRITING_PROMPT  # noqa: E402
from agent_workspace import AgentWorkspace  # noqa: E402


class AgentWritingTest(unittest.TestCase):
    def test_chat_asks_for_plain_short_writing(self):
        prompt = AgentWorkspace.prompt({"instructions": "Ajude no projeto.", "report": True}, "", "", "Corrija o teste")
        self.assertIn(WRITING_PROMPT, prompt)
        self.assertLess(prompt.index("Ajude no projeto."), prompt.index(WRITING_PROMPT))
        self.assertLess(prompt.index(WRITING_PROMPT), prompt.index("Pedido atual"))

    def test_voice_keeps_its_own_way_of_speaking(self):
        prompt = AgentWorkspace.prompt({"instructions": "Fale em voz alta.", "report": False}, "", "", "Oi")
        self.assertNotIn(WRITING_PROMPT, prompt)


if __name__ == "__main__":
    unittest.main()
