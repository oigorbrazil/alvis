"""Publish complete Alvis builds, then prune only generated release/test artifacts."""
from contextlib import contextmanager
from pathlib import Path
import os
import re
import shutil
import stat
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]
SETUP = "Alvis-Setup-x64.exe"
MAC = re.compile(r"Alvis-\d+(?:\.\d+){1,3}-(?:Apple-Silicon|Intel)\.zip")
TEST_LOG = re.compile(r"[\w.-]*?(?:smoke|test|tests|recheck|full|check|build|installer|installed|small)(?:-[\w.-]+)?\.log")
RUNTIME = {".exe", ".dll", ".so", ".pdb", ".dylib", ".aar", ".lib", ".a", ".winmd"}


def linked(path):
    info = path.lstat()
    return stat.S_ISLNK(info.st_mode) or bool(getattr(info, "st_file_attributes", 0) & 1024)


def generated(dist, path, platform):
    parts = path.relative_to(dist).parts
    folder, name = parts[0], path.name
    if len(parts) == 1:
        return bool(TEST_LOG.fullmatch(name))
    if folder in {"previews", "gesture-preview", "job-preview"}:
        return path.suffix.lower() in {".png", ".gif", ".webp", ".jpg", ".html"}
    if folder in {"test-results", "test-temp"}:
        return path.suffix.lower() in {".png", ".gif", ".log", ".tmp", ".trx"}
    if len(parts) == 2:
        if platform == "mobile" and folder == "mobile":
            return name in {"Opus-Agent-Mobile.zip", "Opus-Agent.apk", "Opus-Agent.apk.idsig"} or bool(
                re.fullmatch(r"Alvis(?:-Mobile)?-\d+(?:\.\d+)*(?:\.apk(?:\.idsig)?|\.zip)", name))
        if platform == "mac" and folder == "mac":
            return bool(MAC.fullmatch(name))
        if platform == "windows":
            if not folder.startswith("mobile-") and re.fullmatch(r"[a-z]+-backup-[0-9a-f]{8}", folder):
                return name in {SETUP, "native-editor.zip"}
            if folder == "windows":
                return name in {"Opus-Agent-Setup-x64.exe", "Coding-Opus-Setup-x64.exe"} or bool(
                    re.fullmatch(r"Alvis-Setup-x64-\d+(?:\.\d+)*\.exe", name))
            if folder.startswith("windows-"):
                return name == SETUP
    # Ad hoc dotnet builds used by the native smoke tests. Never remove source or data.
    if folder.endswith(("-pet", "-test", "-smoke")) and len(parts) >= 2:
        base = dist / folder
        return ((base / "Alvis.runtimeconfig.json").is_file() and (base / "Alvis.dll").is_file()
                and (path.suffix in RUNTIME or name in {"Alvis.deps.json", "Alvis.runtimeconfig.json",
                     "Microsoft.Web.WebView2.Core.xml"} or (parts[1] == "runtimes" and path.suffix == ".zip")))
    return False


def prune(dist, platform, keep, started):
    if linked(dist) or dist.resolve() != dist:
        return
    # Protect checked-in fixtures even when their names look like generated output.
    if (dist.parent / ".git").exists():
        result = subprocess.run(["git", "ls-files", "-z", "--", "dist"], cwd=dist.parent,
                                stdout=subprocess.PIPE)
        if result.returncode:
            raise OSError("Cannot check tracked files")
        keep.update(dist.parent / os.fsdecode(p) for p in result.stdout.split(b"\0") if p)
    count = size = skipped = 0
    candidates = []
    for directory, children, files in os.walk(dist):
        parent = Path(directory)
        children[:] = [d for d in children if not linked(parent / d) and (
            parent != dist or d in {"mac", "mobile", "windows", "previews", "test-results", "test-temp",
                                   "gesture-preview", "job-preview"} or
            d.startswith("windows-") or "-backup-" in d or d.endswith(("-pet", "-test", "-smoke")))]
        for name in files:
            path = parent / name
            if path not in keep and not linked(path) and generated(dist, path, platform):
                candidates.append(path)
    empty = set()
    for path in candidates:
        try:
            info = path.lstat()
            if not stat.S_ISREG(info.st_mode) or info.st_mtime_ns >= started or path.resolve() != path:
                continue
            path.unlink()
            count += 1
            size += info.st_size
            for folder in path.parents:
                if folder == dist:
                    break
                empty.add(folder)
        except OSError:
            skipped += 1
    for folder in sorted(empty, key=lambda d: len(d.parts), reverse=True):
        try:
            if folder.resolve() == folder:
                folder.rmdir()  # only empty directories
        except OSError:
            pass
    print(f"Alvis: removed {count} generated files ({size / 1e6:.1f} MB), skipped {skipped} locked files.")


def publish(dist, platform, output, stage, names, started):
    sources = [stage / name for name in names]
    if not sources or any(not p.is_file() or not p.stat().st_size for p in sources):
        raise RuntimeError("Incomplete Alvis release")
    targets = [output / p.name for p in sources]
    output.mkdir(parents=True, exist_ok=True)
    # Stage on the output volume. Roll back earlier replacements if a later one fails.
    with tempfile.TemporaryDirectory(dir=output, prefix=".alvis-") as scratch:
        tmp = Path(scratch)
        for p in sources:
            shutil.copyfile(p, tmp / p.name)
        changed = []
        try:
            for dest in targets:
                backup = tmp / (dest.name + ".old")
                if dest.exists():
                    shutil.copy2(dest, backup)
                os.replace(tmp / dest.name, dest)
                changed.append(dest)
        except OSError:
            for dest in reversed(changed):
                backup = tmp / (dest.name + ".old")
                if backup.exists():
                    os.replace(backup, dest)
                else:
                    dest.unlink()
            raise
    try:
        # A custom Windows output must not discard the standard release.
        managed = output == dist / platform or (
            platform == "windows" and output.parent == dist and output.name.startswith("windows-"))
        scope = platform if managed else "tests"
        prune(dist, scope, set(targets), started)
    except OSError as exc:
        print(f"Alvis cleanup skipped: {exc}", file=sys.stderr)


@contextmanager
def release(platform, names=None):
    started = time.time_ns()
    dist = ROOT / "dist"
    with tempfile.TemporaryDirectory() as tmp:
        stage = Path(tmp)
        yield stage
        if platform == "mobile" and not all((stage / name).is_file() for name in ("Alvis.apk", "Alvis-Mobile.zip")):
            raise RuntimeError("Incomplete Android release")
        publish(dist, platform, dist / platform, stage,
                names if names is not None else [p.name for p in stage.iterdir() if p.is_file()], started)


if __name__ == "__main__":
    stage, output, started = sys.argv[1:]
    publish(ROOT / "dist", "windows", Path(output).resolve(), Path(stage), [SETUP], int(started) * 1_000_000)
