"""Present subscription quotas for the CLI logins used by chat workers."""
import math
from datetime import datetime
from usage_refresh import utc_now, stamp

LABELS = {'5h': '5 horas', 'week': 'Semanal', 'month': 'Mensal', 'opus': 'Claude Opus'}
REASONS = {'sign-in-required': 'Entre novamente no CLI para consultar a cota.',
           'rate-limited': 'O provedor limitou as consultas. Aguarde a próxima verificação.',
           'network': 'Não foi possível consultar o provedor. Verifique a conexão.',
           'cli-unavailable': 'O CLI deste provedor não foi encontrado.',
           'timeout': 'O provedor demorou para responder.'}


def snapshot(payload, now=None):
    now = now or utc_now()
    result = {}
    for provider in ('codex', 'claude'):
        reading = payload.get('providers', {}).get(provider) or {}
        status = payload.get('statuses', {}).get(provider) or {}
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
        # The Opus-only window does not limit every Claude model.
        general = [w for w in valid if w['id'] != 'opus']
        result[provider] = {'name': 'Claude' if provider == 'claude' else 'Codex', 'account': 'default',
                            'state': 'ok' if valid else 'unavailable', 'observedAt': observed,
                            'nextCheckAt': status.get('retryAt'), 'windows': windows,
                            'remainingPercent': min((w['remainingPercent'] for w in general), default=None),
                            'message': '' if valid else REASONS.get(status.get('reason'), 'A cota não está disponível para este login.')}
    return {'providers': result}
