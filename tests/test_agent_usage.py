import datetime as dt
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'skills/coding/scripts'))
from agent_usage import snapshot
from usage_refresh import UsageRefresh


class AgentUsageTest(unittest.TestCase):
    def test_remaining_is_per_window_and_opus_does_not_limit_other_claude_models(self):
        now = dt.datetime(2030, 1, 1, tzinfo=dt.timezone.utc)
        payload = {'statuses': {'claude': {'state': 'ok'}}, 'providers': {'claude': {
            'observedAt': now.isoformat(), 'windows': {
                '5h': {'usedPercent': 20, 'resetsAt': '2030-01-01T04:00:00Z'},
                'week': {'usedPercent': 35.5, 'resetsAt': '2030-01-02T00:00:00Z'},
                'opus': {'usedPercent': 99, 'resetsAt': '2030-01-02T00:00:00Z'}}}}}
        entry = snapshot(payload, now)['providers']['claude']
        self.assertEqual(entry['remainingPercent'], 64.5)
        self.assertEqual(entry['windows'][-1]['remainingPercent'], 1)
        self.assertEqual(entry['account'], 'default')

    def test_expired_or_failed_readings_never_claim_current_remaining_quota(self):
        now = dt.datetime(2030, 1, 1, tzinfo=dt.timezone.utc)
        for status, reset in [('ok', '2029-12-31T20:00:00Z'), ('error', '2030-01-02T00:00:00Z')]:
            value = snapshot({'statuses': {'codex': {'state': status, 'reason': 'sign-in-required'}},
                              'providers': {'codex': {'windows': {'5h': {'usedPercent': 0, 'resetsAt': reset}}}}}, now)['providers']['codex']
            self.assertIsNone(value['remainingPercent'])
            self.assertIsNone(value['windows'][0]['remainingPercent'])
            self.assertEqual(value['state'], 'unavailable')
        self.assertIsNone(snapshot({}, now)['providers']['claude']['remainingPercent'])

    def test_chat_refresh_uses_the_cli_login_even_when_another_account_is_selected(self):
        now = dt.datetime(2030, 1, 1, tzinfo=dt.timezone.utc)
        reading = {'windows': {'5h': {'usedPercent': 10, 'resetsAt': '2030-01-02T00:00:00Z'}}, 'observedAt': now.isoformat(), 'source': 'test'}
        with tempfile.TemporaryDirectory() as directory, mock.patch('usage_refresh.selected_account') as selected, \
                mock.patch('usage_refresh.fetch_codex', return_value=reading) as fetch:
            service = UsageRefresh(Path(directory) / 'policy.json', clock=lambda: now)
            service.refresh(['codex'], cli_accounts=True)
            service.refresh(['codex'], cli_accounts=True)
            selected.assert_not_called()
            fetch.assert_called_once()
            self.assertEqual(service.contexts['codex'], ('default', None))


if __name__ == '__main__': unittest.main()
