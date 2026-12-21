"""Build the macOS app, for Apple Silicon and Intel. It runs on Windows, Linux and macOS.

Alvis.app carries the .NET runtime, the local service and the Alvis Memory. Python comes from the Mac.
"""
import hashlib
from pathlib import Path
import re
import struct
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "vps"))
from build import DIGEST, PIN  # the same reviewed version of the Alvis Memory

PARTS = ["scripts/*.py", "schemas/*.json", "licenses/*-LICENSE", "references/*.md"]


def signed(data):
    """Apple Silicon only runs code whose pages match the signature inside the file."""
    if data[:4] == b"\xca\xfe\xba\xbe":  # one file for the two processors
        parts = [struct.unpack_from(">5I", data, 8 + index * 20) for index in range(struct.unpack_from(">I", data, 4)[0])]
        arm = [data[start:start + size] for kind, _, start, size, _ in parts if kind == 0x0100000C]
        return bool(arm) and all(signed(part) for part in arm)
    if struct.unpack_from("<I", data)[0] != 0xFEEDFACF:
        return None
    count, offset = struct.unpack_from("<I", data, 16)[0], 32
    for _ in range(count):
        command, size = struct.unpack_from("<II", data, offset)
        if command == 0x1D:
            start = struct.unpack_from("<I", data, offset + 8)[0]
            break
        offset += size
    else:
        return False
    found = False
    for index in range(struct.unpack_from(">I", data, start + 8)[0]):
        place = start + struct.unpack_from(">I", data, start + 12 + index * 8 + 4)[0]
        if struct.unpack_from(">I", data, place)[0] != 0xFADE0C02:
            continue
        hashes, pages, limit = struct.unpack_from(">I", data, place + 16)[0], *struct.unpack_from(">II", data, place + 28)
        length, kind, _, power = struct.unpack_from("BBBB", data, place + 36)
        method = {1: "sha1", 2: "sha256"}.get(kind)
        if not method:
            continue
        step = 1 << power if power else limit
        for page in range(pages):
            kept = data[place + hashes + page * length:][:length]
            if hashlib.new(method, data[page * step:min((page + 1) * step, limit)]).digest()[:length] != kept:
                return False
        found = True
    return found


def relay_files(runtime):
    """Ship the client modules and pinned Mac dependencies without modifying system Python."""
    import json
    import urllib.request
    cache = Path(tempfile.gettempdir()) / "alvis-relay-wheels"
    cache.mkdir(exist_ok=True)
    entries = {"mobile/" + name: (ROOT / "mobile" / name).read_bytes()
               for name in ("pc_relay.py", "bridge.py", "project_tools.py", "internet.py")}
    entries["mobile/mac_client.py"] = (HERE / "mac_client.py").read_bytes()
    arm = runtime == "osx-arm64"
    for name, (url, digest) in json.loads((HERE / "relay-wheels.json").read_text()).items():
        if "macosx" in name and arm != ("arm64" in name):
            continue
        file = cache / name
        if not file.exists() or hashlib.sha256(file.read_bytes()).hexdigest() != digest:
            with urllib.request.urlopen(url, timeout=45) as response:
                data = response.read()
            if hashlib.sha256(data).hexdigest() != digest:
                raise ValueError(name)
            file.write_bytes(data)
        with zipfile.ZipFile(file) as wheel:
            for item in wheel.namelist():
                if item.endswith((".py", ".so", ".pem")) or "LICENSE" in item.upper() or "COPYING" in item:
                    entries["mobile/" + item] = wheel.read(item)
    return entries


def service():
    """The local service and the Alvis Memory, as in the package of the server."""
    entries = {}
    for name in ["LICENSE", "skills/coding/assets/opus-account.json", "skills/coding/playbooks.yaml", "skills/coding/prices.json", "skills/coding/SKILL.md"]:
        entries[name] = (ROOT / name).read_bytes()
    for pattern in PARTS:
        for file in (ROOT / "skills/coding").glob(pattern):
            entries[file.relative_to(ROOT).as_posix()] = file.read_bytes()
    source = Path(tempfile.gettempdir()) / "coding-opus-installer-inputs" / f"alvis-memory-{PIN}.zip"
    if not source.is_file() or hashlib.sha256(source.read_bytes()).hexdigest() != DIGEST:
        raise SystemExit("Rode vps/build.py primeiro: ele baixa e confere o Alvis Memory.")
    with zipfile.ZipFile(source) as memory:
        for name in memory.namelist():
            relative = name.partition("/")[2]
            if relative == "LICENSE":
                entries["skills/alvis-memory/LICENSE"] = memory.read(name)
            if relative.startswith("skills/alvis-memory/") and relative.endswith((".py", ".md")):
                entries[relative] = memory.read(name)
    return {name: data.replace(b"\r\n", b"\n") for name, data in entries.items()}


def notices(runtime):
    """The licenses of what goes inside the app, read from the packages that were used."""
    from json import loads
    assets = loads((HERE / "obj/project.assets.json").read_text(encoding="utf-8"))
    cache = Path(next(iter(assets["packageFolders"])))
    texts = {"Alvis": (ROOT / "LICENSE").read_text(encoding="utf-8"), "Inter": (ROOT / "native-desktop/Fonts/Inter-OFL.txt").read_text(encoding="utf-8")}
    places = {name: library["path"] for name, library in assets["libraries"].items() if library["type"] == "package"}
    places[".NET"] = max((cache / f"microsoft.netcore.app.runtime.{runtime}").iterdir(), key=lambda path: path.stat().st_mtime).relative_to(cache).as_posix()
    for name, place in places.items():
        if any(part in name.lower() for part in ("win32", "windows", "linux", "webassembly", "x11", "freedesktop", "dbus", "buildservices")):
            continue
        found = [file for file in sorted((cache / place).iterdir()) if re.match(r"(LICENSE|THIRD-PARTY)", file.name, re.I)]
        for file in found:
            texts[f"{name} · {file.name}"] = file.read_text(encoding="utf-8-sig", errors="replace")
        if not found:
            manifest = next((cache / place).glob("*.nuspec")).read_text(encoding="utf-8-sig")
            kind, owner = re.search(r'<license type="expression">(.+?)<', manifest), re.search(r"<copyright>(.+?)<", manifest)
            if not kind or kind[1] != "MIT":
                raise SystemExit(f"Confira a licença de {name}.")
            texts[name] = f"{owner[1] if owner else ''}\n\n" + texts["Alvis"][texts["Alvis"].index("Permission is hereby granted"):]
    joined = {}
    for name, text in texts.items():
        joined.setdefault(text.strip(), []).append(name)
    return "\n\n---\n".join("\n".join(names) + "\n\n" + text for text, names in joined.items()).replace("\r\n", "\n").encode()


def build(runtime, label, version, shared, stage):
    published = ROOT / "dist/mac" / runtime
    subprocess.run(["dotnet", "publish", str(HERE / "Alvis.Mac.csproj"), "-c", "Release", "-r", runtime, "--self-contained", "true",
                    "-p:DebugType=none", "-p:UseAppHost=true", "-o", str(published), "-v", "q", "--nologo"], check=True)
    files = {}
    for file in sorted(published.rglob("*")):
        if file.is_file():
            files["Alvis.app/Contents/MacOS/" + file.relative_to(published).as_posix()] = file.read_bytes()
    files.update({"Alvis.app/Contents/Resources/" + name: data for name, data in relay_files(runtime).items()})
    native = {name: signed(data) for name, data in files.items() if data[:4] in (b"\xcf\xfa\xed\xfe", b"\xca\xfe\xba\xbe")}
    loose = [name for name, state in native.items() if not state]
    if runtime == "osx-arm64" and loose:
        raise SystemExit("Sem assinatura válida: " + ", ".join(loose))
    if "Alvis.app/Contents/MacOS/Alvis" not in native:
        raise SystemExit("O executável do Mac não foi gerado.")
    files["Alvis.app/Contents/Info.plist"] = (HERE / "Info.plist").read_text(encoding="utf-8").replace("@VERSION@", version).encode()
    files["Alvis.app/Contents/PkgInfo"] = b"APPL????"
    files["Alvis.app/Contents/Resources/Alvis.icns"] = (HERE / "Alvis.icns").read_bytes()
    files.update({"Alvis.app/Contents/Resources/" + name: data for name, data in shared.items()})
    files["Alvis.app/Contents/Resources/LICENSES.txt"] = notices(runtime)
    files["Leia-me.txt"] = (HERE / "Leia-me.txt").read_bytes().replace(b"\r\n", b"\n")
    output = stage / f"Alvis-{version}-{label}.zip"
    with zipfile.ZipFile(output, "w") as archive:
        for name, data in sorted(files.items()):
            info = zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            info.create_system = 3  # the permissions below are read as the ones of a Unix system
            runs = name in native or name.endswith("/createdump")
            info.external_attr = (0o100755 if runs else 0o100644) << 16
            archive.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED)
    print(f"{output.name}: {output.stat().st_size / 1e6:.0f} MB, {len(native)} programas nativos conferidos, {hashlib.sha256(output.read_bytes()).hexdigest()}")


if __name__ == "__main__":
    number = re.search(r"<Version>(.+?)</Version>", (HERE / "Alvis.Mac.csproj").read_text(encoding="utf-8"))[1]
    sys.path.insert(0, str(ROOT / "tools"))
    from alvis_release import release
    variants = (("osx-arm64", "Apple-Silicon"), ("osx-x64", "Intel"))
    with release("mac", [f"Alvis-{number}-{label}.zip" for _, label in variants]) as stage:
        parts = service()
        for runtime, label in variants:
            build(runtime, label, number, parts, stage)
