"""Run the retained task engine in a child process for process-lifecycle tests."""

from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "skills" / "coding" / "scripts"))
from orchestrate import _dispatch_cli

raise SystemExit(_dispatch_cli(legacy=True))
