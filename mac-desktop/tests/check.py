"""Opens every page of the macOS app without a screen. Pictures go to dist/mac-checks. It runs on Windows, Linux and macOS."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

from fixture import ROOT, service

PICTURES = ROOT / "dist/mac-checks"

if __name__ == "__main__":
    project = Path(__file__).with_name("Alvis.Mac.Checks.csproj")
    subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-v", "q", "--nologo"], check=True)
    shutil.rmtree(PICTURES, ignore_errors=True)
    program = ["dotnet", str(project.parent / "bin/Release/net10.0/Alvis.Mac.Checks.dll")]
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as home:
        # The folder is new, so the service starts without the accounts and the conversations of this computer.
        place = {"ALVIS_MAC_HOME": home, "CODING_OPUS_POLICY": str(Path(home) / "data/orchestrate.json"), "CODEX_HOME": str(Path(home) / "codex"), "CLAUDE_CONFIG_DIR": str(Path(home) / "claude")}
        subprocess.run([*program, "--start", str(PICTURES)], env={**os.environ, **place, "PATH": str(Path(sys.executable).parent) + os.pathsep + os.environ["PATH"]}, timeout=120, check=True)
    with service() as (data, url), tempfile.TemporaryDirectory() as home:
        result = subprocess.run([*program, url, str(PICTURES), str(data.vault)],
                                env={**os.environ, "ALVIS_MAC_HOME": home}, timeout=300)
    sys.exit(result.returncode)
