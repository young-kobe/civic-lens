import contextlib
import hashlib
import importlib.util
import io
import random
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('draw_pilot_frame', ROOT / 'tools/draw-pilot-frame.py')
tool = importlib.util.module_from_spec(spec)
spec.loader.exec_module(tool)

OFFICIALS = [
    'rep-d|Democrat|rep|Democrat',
    'rep-r|Republican|rep|Republican',
    'sen-d|Democrat|sen|Democrat',
    'sen-r|Republican|sen|Republican',
    'sen-i|Independent|sen|Democrat',
    'prez|Republican|prez|Republican',
    'nochamber|Republican||Republican',
]
DEV_URL = 'https://example.test/development'
IN_WINDOW = '2025-06-01'


def row(candidate_id, official='rep-d', statement_date=IN_WINDOW, url=None):
    return f'{candidate_id}|{official}|{statement_date}|1|{url or "https://example.test/" + candidate_id}'


def digest(lines):
    return hashlib.sha256(('\n'.join(lines) + '\n').encode()).hexdigest()


class DrawPilotFrameTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)

    def run_tool(self, frame, officials=OFFICIALS, tamper=False):
        directory = Path(self.folder.name)
        (directory / tool.FRAME_FILE).write_text('\n'.join(frame) + '\n')
        (directory / tool.OFFICIALS_FILE).write_text('\n'.join(officials) + '\n')
        manifest = {'dev.html': {'url': DEV_URL, 'sha256': 'x'}}
        pins = {tool.FRAME_FILE: digest(frame), tool.OFFICIALS_FILE: digest(officials)}
        if tamper:
            pins[tool.FRAME_FILE] = '0' * 64
        output = directory / 'draw.tsv'
        with mock.patch.object(tool, 'read_manifest', return_value=manifest), mock.patch.object(tool, 'PINS', pins), \
                contextlib.redirect_stdout(io.StringIO()) as printed, contextlib.redirect_stderr(io.StringIO()) as errors:
            code = tool.main([str(directory), str(output)])
        text = output.read_text() if output.exists() else ''
        return code, text, printed.getvalue(), errors.getvalue()

    def order(self, text):
        return [line.split('\t')[2] for line in text.splitlines()[1:] if not line.startswith('excluded')]

    def test_the_order_depends_only_on_the_seed_and_the_id_so_shuffled_input_gives_the_same_file(self):
        frame = [row(f'c{number}') for number in range(30)]
        shuffled = random.Random(1).sample(frame, len(frame))
        self.assertEqual(self.run_tool(frame)[1], self.run_tool(shuffled)[1])

    def test_the_order_is_the_ascending_sha256_of_seed_and_id(self):
        frame = [row(f'c{number}') for number in range(10)]
        expected = sorted((f'c{number}' for number in range(10)), key=lambda c: hashlib.sha256(f'20261214|{c}'.encode()).hexdigest())
        self.assertEqual(expected, self.order(self.run_tool(frame)[1]))

    def test_another_seed_gives_another_order_so_the_seed_is_what_fixes_the_draw(self):
        frame = [row(f'c{number}') for number in range(30)]
        with mock.patch.object(tool, 'SEED', 1):
            other = self.order(self.run_tool(frame)[1])
        self.assertNotEqual(self.order(self.run_tool(frame)[1]), other)

    def test_a_row_with_each_exclusion_reason_is_excluded_with_that_reason(self):
        frame = [
            row('late', statement_date='2026-12-01'),
            row('early', statement_date='2025-01-02'),
            row('undated', statement_date=''),
            row('unowned', official=''),
            row('unknown', official='ghost'),
            row('chamberless', official='nochamber'),
            row('president', official='prez'),
            row('development', url=DEV_URL),
            row('kept'),
        ]
        _, text, printed, _ = self.run_tool(frame)
        reasons = {line.split('\t')[2]: line.split('\t')[0] for line in text.splitlines() if line.startswith('excluded')}
        self.assertEqual({
            'late': 'excluded: outside window or no date', 'early': 'excluded: outside window or no date',
            'undated': 'excluded: outside window or no date', 'unowned': 'excluded: no official',
            'unknown': 'excluded: no chamber in roster', 'chamberless': 'excluded: no chamber in roster',
            'president': 'excluded: President', 'development': 'excluded: development source'}, reasons)
        self.assertEqual(['kept'], self.order(text))
        self.assertIn('excluded, no chamber in roster: 2', printed)

    def test_the_window_includes_both_end_dates(self):
        frame = [row('first', statement_date='2025-01-03'), row('last', statement_date='2026-11-30')]
        self.assertEqual({'first', 'last'}, set(self.order(self.run_tool(frame)[1])))

    def test_an_independent_is_drawn_into_the_stratum_of_the_caucus_party(self):
        _, text, printed, _ = self.run_tool([row('independent', official='sen-i')])
        self.assertIn('Senate Democrat\t1\tindependent', text)
        self.assertIn('Senate Democrat: 1', printed)

    def test_each_chamber_and_party_has_its_own_stratum_with_ranks_from_one(self):
        frame = [row('a', 'rep-d'), row('b', 'rep-r'), row('c', 'sen-d'), row('d', 'sen-r')]
        lines = self.run_tool(frame)[1].splitlines()[1:]
        self.assertEqual(['House Democrat\t1\ta', 'House Republican\t1\tb', 'Senate Democrat\t1\tc', 'Senate Republican\t1\td'],
                         [line.split('\t')[0] + '\t' + line.split('\t')[1] + '\t' + line.split('\t')[2] for line in lines])

    def test_a_pin_mismatch_refuses_and_writes_nothing(self):
        code, text, printed, errors = self.run_tool([row('a')], tamper=True)
        self.assertEqual(1, code)
        self.assertEqual('', text)
        self.assertEqual('', printed)
        self.assertIn(tool.FRAME_FILE, errors)

    def test_a_missing_file_refuses(self):
        directory = Path(self.folder.name)
        with mock.patch.object(tool, 'read_manifest', return_value={}), contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(1, tool.main([str(directory), str(directory / 'draw.tsv')]))

    def test_the_printed_report_holds_counts_only_and_no_ids_or_urls(self):
        printed = self.run_tool([row('secret-id', url='https://example.test/secret-page')])[2]
        self.assertNotIn('secret', printed)

    def test_a_party_outside_the_two_strata_refuses_so_no_row_is_dropped_silently(self):
        code, _, _, errors = self.run_tool([row('a', 'sen-l')], OFFICIALS + ['sen-l|Libertarian|sen|Libertarian'])
        self.assertEqual(1, code)
        self.assertIn('sen-l', errors)

    def test_an_independent_with_no_caucus_refuses_so_no_row_is_dropped_silently(self):
        code, _, _, errors = self.run_tool([row('a', 'sen-x')], OFFICIALS + ['sen-x|Independent|sen|'])
        self.assertEqual(1, code)
        self.assertIn('sen-x', errors)

    def test_an_excluded_row_with_two_reasons_reads_the_first_check_so_the_order_is_fixed(self):
        text = self.run_tool([row('both', official='prez', statement_date='2027-01-01')])[1]
        self.assertIn('excluded: outside window or no date\t\tboth', text)

    def test_a_malformed_row_refuses_with_a_clear_error(self):
        code, _, _, errors = self.run_tool(['only|three|fields'])
        self.assertEqual(1, code)
        self.assertIn('5 fields', errors)


if __name__ == '__main__':
    unittest.main()
