"""Present subscription quotas for the CLI logins used by chat workers."""
import math
from datetime import datetime
from usage_refresh import utc_now, stamp

LABELS = {'5h': '5 horas', 'week': 'Semanal', 'month': 'Mensal', 'opus': 'Claude Opus', 'argon': 'Gemini Argon',
          '3p-5h': 'Outros modelos · 5 horas', '3p-week': 'Outros modelos · semanal'}
NAMES = {'codex': 'Codex', 'claude': 'Claude', 'agy': 'Antigravity'}
REASONS = {'sign-in-required': 'Entre novamente no CLI para consultar a cota.',
           'rate-limited': 'O provedor limitou as consultas. Aguarde a próxima verificação.',
           'network': 'Não foi possível consultar o provedor. Verifique a conexão.',
           'cli-unavailable': 'O CLI deste provedor não foi encontrado.',
           'timeout': 'O provedor demorou para responder.'}


def snapshot(payload, now=None):
    now = now or utc_now()
    result = {}
    for provider in NAMES:
        reading = payload.get('providers', {}).get(provider) or {}
        status = payload.get('statuses', {}).get(provider) or {}
        # Antigravity is optional: without its CLI it adds nothing to the page or to the rings.
        if provider == 'agy' and not reading and status.get('reason') in (None, 'cli-unavailable'):
            continue
        observed = stamp(reading.get('observedAt'))
        current = status.get('state') == 'ok'
        windows = []
        for key, value in (reading.get('windows') or {}).items():
            if not isinstance(value, dict):
                continue
            used, reset = value.get('usedPercent'), stamp(value.get('resetsAt'))
            if type(used) not in (int, float) or not math.isfinite(used) or not 0 <= used <= 100:
                continue
            # A past renewal cannot establish the quota in the new window.
            valid = current and (not reset or datetime.fromisoformat(reset) > now)
            windows.append({'id': key, 'label': LABELS.get(key, key), 'usedPercent': used,
                            'remainingPercent': round(100-used, 2) if valid else None,
                            'resetsAt': reset, 'current': valid})
        valid = [w for w in windows if w['current']]
        # The Opus-only window does not limit every Claude model, nor the windows of one model family every Antigravity model.
        general = [w for w in valid if w['id'] not in ('opus', 'argon', '3p-5h', '3p-week')]
        result[provider] = {'name': NAMES[provider], 'account': 'default',
                            'state': 'ok' if valid else 'unavailable', 'observedAt': observed,
                            'nextCheckAt': status.get('retryAt'), 'windows': windows,
                            'remainingPercent': min((w['remainingPercent'] for w in general), default=None),
                            'message': '' if valid else REASONS.get(status.get('reason'), 'A cota não está disponível para este login.')}
    return {'providers': result}
