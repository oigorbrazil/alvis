"""Build the Linux host from the same public components as the Windows release."""
import hashlib
from pathlib import Path
import sys
import tempfile
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PIN = "6f81b93e95f291bc69ab9bfeb08e3543bc74fbf6"
DIGEST = "fde0589e9ced60f72a87892dd533ecc32f206281bd1bc2a680198130d345d793"


def build(output):
    source = Path(tempfile.gettempdir()) / "coding-opus-installer-inputs" / f"alvis-memory-{PIN}.zip"
    if not source.is_file():
        source.parent.mkdir(exist_ok=True)
        urllib.request.urlretrieve(f"https://codeload.github.com/oigorbrazil/alvis-memory/zip/{PIN}", source)
    if hashlib.sha256(source.read_bytes()).hexdigest() != DIGEST:
        raise ValueError("Confira a versão do Alvis Memory.")
    entries = {}
    for name in ["install.sh", "alvis-vps", "alvis-vps.service", "README.md", "requirements.txt"]:
        entries[name] = (ROOT / "vps" / name).read_bytes()
    for name in ["LICENSE", "skills/coding/assets/opus-account.json", "skills/coding/playbooks.yaml",
                 "skills/coding/prices.json", "skills/coding/SKILL.md",
                 *("mobile/" + n + ".py" for n in ("bridge", "internet", "phone_service", "project_tools", "vps"))]:
        entries[name] = (ROOT / name).read_bytes()
    for pattern in ["scripts/*.py", "schemas/*.json", "licenses/*-LICENSE", "references/*.md"]:
        for file in (ROOT / "skills/coding").glob(pattern):
            entries[file.relative_to(ROOT).as_posix()] = file.read_bytes()
    with zipfile.ZipFile(source) as memory:
        for name in memory.namelist():
            relative = name.partition("/")[2]
            if relative == "LICENSE":
                entries["skills/alvis-memory/LICENSE"] = memory.read(name)
            if relative.startswith("skills/alvis-memory/") and relative.endswith((".py", ".md")):
                entries[relative] = memory.read(name)
    output.parent.mkdir(exist_ok=True, parents=True)
    with zipfile.ZipFile(output, "w") as archive:
        for name, data in sorted(entries.items()):
            info = zipfile.ZipInfo("Alvis-VPS/" + name)
            info.create_system = 3
            info.external_attr = (0o100755 if name in ("install.sh", "alvis-vps") else 0o100644) << 16
            archive.writestr(info, data.replace(b"\r\n", b"\n"), compress_type=zipfile.ZIP_DEFLATED)
    print(output, hashlib.sha256(output.read_bytes()).hexdigest())


if __name__ == "__main__":
    path = ROOT / "dist/vps/Alvis-VPS.zip"
    build(path)
    (ROOT / "skills/coding/assets/alvis-vps.zip").write_bytes(path.read_bytes())
