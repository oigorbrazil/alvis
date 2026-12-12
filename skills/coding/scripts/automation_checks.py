"""Explicit local automation checks. Their output never enters the model prompt."""
from hashlib import sha256
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time


def capture(command, directory, timeout):
    environment = {k: v for k, v in os.environ.items() if k.upper() in {
        'PATH', 'SYSTEMROOT', 'WINDIR', 'TEMP', 'TMP', 'USERPROFILE', 'HOME', 'LANG', 'PATHEXT'}}
    environment.update(PYTHONUTF8='1', GIT_TERMINAL_PROMPT='0')
    with tempfile.TemporaryFile() as output:
        process = subprocess.Popen(command, cwd=str(directory), env=environment, stdin=subprocess.DEVNULL,
                                   stdout=output, stderr=output,
                                   creationflags=subprocess.CREATE_NO_WINDOW if os.name == 'nt' else 0)
        try:
            deadline = time.monotonic() + timeout
            while process.poll() is None:
                if time.monotonic() > deadline or os.fstat(output.fileno()).st_size > 65536:
                    raise RuntimeError('A checagem excedeu o tempo ou 64 KB de saída.')
                time.sleep(.025)
            if process.returncode != 0:
                raise RuntimeError(f'A checagem saiu com código {process.returncode}.')
            output.seek(0)
            data = output.read(65537)
            if len(data) > 65536:
                raise RuntimeError('A checagem excedeu 64 KB de saída.')
            return data
        finally:
            if process.poll() is None:
                process.kill()
            process.wait(timeout=5)


def git_fingerprint(path, timeout):
    git = shutil.which('git')
    if not git:
        raise RuntimeError('Git indisponível para a checagem.')
    head = capture([git, 'rev-parse', 'HEAD'], path, timeout)
    status = capture([git, 'status', '--porcelain=v1', '-z', '--untracked-files=all'], path, timeout)
    entries = status.split(b'\0')
    digest = sha256(head + status)
    for entry in entries:
        if len(entry) < 4:
            continue
        # Status and rename destination are both in the digest; stat changes detect same-line edits.
        name = os.fsdecode(entry[3:] if entry[2:3] == b' ' else entry)
        try:
            candidate = (path / name).resolve()
            candidate.relative_to(path)
            stat = candidate.stat()
            digest.update(f'{stat.st_size}:{stat.st_mtime_ns}'.encode())
        except (OSError, ValueError):
            digest.update(b'missing-or-external')
    return digest.hexdigest()


def script_wakes(path, relative, timeout):
    script = Path(relative)
    if script.is_absolute():
        raise RuntimeError('Escolha um script dentro da pasta do projeto.')
    script = (path / script).resolve()
    script.relative_to(path)
    if not script.is_file():
        raise RuntimeError('O script de checagem não existe.')
    if script.suffix.lower() == '.py':
        command = [sys.executable, str(script)]
    elif script.suffix.lower() == '.ps1':
        powershell = shutil.which('pwsh') or shutil.which('powershell')
        if not powershell:
            raise RuntimeError('PowerShell indisponível.')
        command = [powershell, '-NoProfile', '-NonInteractive', '-File', str(script)]
    else:
        raise RuntimeError('A checagem aceita um arquivo .py ou .ps1.')
    output = capture(command, path, timeout).decode('utf-8', errors='replace').strip().splitlines()
    try:
        value = json.loads(output[-1]) if output else None
    except ValueError as error:
        raise RuntimeError('A checagem não retornou uma linha JSON válida.') from error
    if not isinstance(value, dict) or type(value.get('wakeAgent')) is not bool:
        raise RuntimeError('A checagem deve retornar wakeAgent como true ou false.')
    return value['wakeAgent']
