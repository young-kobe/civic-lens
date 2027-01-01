import subprocess
import tempfile
import unittest
from pathlib import Path


SCRIPT = Path(__file__).resolve().parents[2] / 'deploy/scripts/backup.sh'


class BackupTests(unittest.TestCase):
    def run_backup(self, health):
        # Run the backup body without root or Docker. The database stays in recovery after the last line.
        body = SCRIPT.read_text().split('\numask 077\n', 1)[1]
        shell = '''
set -euo pipefail
CIVIC_LENS_ROOT=$PWD
sleep() { echo "wait $1" >> calls; }
compose() {
  echo "$1" >> calls
  case "$1" in
    ps) read -r health || health=starting; echo "$health" ;;
    exec) echo 'new dump' ;;
    run) : ;;
    *) exit 99 ;;
  esac
}
'''
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            backup = root / 'backup'
            backup.mkdir()
            dump, stamp = backup / 'operational.dump', backup / 'last-success'
            dump.write_text('original')
            stamp.write_text('previous')
            result = subprocess.run(['bash', '-c', shell + body], cwd=root, text=True, timeout=5,
                                    input=health, capture_output=True)
            return result, (root / 'calls').read_text().splitlines(), dump.read_text(), stamp.read_text()

    def test_missed_timer_waits_for_recovery_before_running_the_dump(self):
        result, calls, dump, stamp = self.run_backup('starting\nhealthy\n')
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(['ps', 'wait 5', 'ps', 'exec', 'run', 'run'], calls)
        self.assertEqual('new dump\n', dump)
        self.assertNotEqual('previous', stamp)

    def test_unready_database_preserves_the_previous_dump_and_success_time(self):
        result, calls, dump, stamp = self.run_backup('')
        self.assertNotEqual(0, result.returncode)
        self.assertIn('not healthy', result.stderr)
        self.assertEqual(['ps', 'wait 5'] * 24 + ['ps'], calls)
        self.assertEqual(('original', 'previous'), (dump, stamp))
