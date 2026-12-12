"""Small desktop preferences shared by the native app and local web settings."""
import json
import os
from pathlib import Path
import re
import tempfile


def directory():
    if os.name == 'nt':
        return Path(os.environ.get('LOCALAPPDATA', Path.home() / 'AppData/Local')) / 'Opus Agent'
    return Path(os.environ.get('XDG_CONFIG_HOME', Path.home() / '.config')) / 'opus-agent'


def read_file(path):
    try:
        value = json.loads(path.read_text(encoding='utf-8'))
        return value if isinstance(value, dict) else {}
    except (OSError, ValueError):
        return {}


def preferences(body=None, root=None):
    root = Path(root) if root is not None else directory()
    if body is not None:
        if not isinstance(body, dict) or not set(body).issubset({'theme', 'notifications'}):
            raise ValueError('Preferência desconhecida.')
        if 'theme' in body and body['theme'] not in ('light', 'dark', 'system'):
            raise ValueError('Escolha claro, escuro ou acompanhar o sistema.')
        if 'notifications' in body and type(body['notifications']) is not bool:
            raise ValueError('Escolha se os avisos ficam ligados ou desligados.')
        for key, filename, field in (('theme', 'appearance.json', 'theme'), ('notifications', 'notifications.json', 'enabled')):
            if key not in body:
                continue
            root.mkdir(parents=True, exist_ok=True)
            descriptor, temporary = tempfile.mkstemp(prefix='.preferences-', dir=root)
            try:
                with os.fdopen(descriptor, 'w', encoding='utf-8') as output:
                    json.dump({field: body[key]}, output)
                os.replace(temporary, root / filename)
            finally:
                Path(temporary).unlink(missing_ok=True)
    theme = read_file(root / 'appearance.json').get('theme', 'light')
    skill = Path(__file__).resolve().parents[1] / 'SKILL.md'
    match = re.search(r'^  version: [\"\x27]?(\d+)', skill.read_text(encoding='utf-8'), re.M)
    return {'ok': True, 'theme': theme if theme in ('light', 'dark', 'system') else 'light',
            'notifications': read_file(root / 'notifications.json').get('enabled', True) is not False,
            'nativeNotifications': os.name == 'nt', 'version': match[1] if match else ''}
