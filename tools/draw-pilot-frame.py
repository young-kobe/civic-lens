#!/usr/bin/env python3
"""Draw the pre-registered holdout frame of the Connected Records pilot (D-23, D-30).

Run it with the private Release 1533 export folder and an output path:
    python3 tools/draw-pilot-frame.py EXPORT_DIR OUTPUT_TSV

The folder holds release-1533-pilot-frame.tsv and release-1533-officials.tsv. The tool verifies the SHA-256 of both
files against the pins in this script and refuses a mismatch. It writes a private TSV and prints only counts.
The order inside a stratum is the ascending SHA-256 hex of "<seed>|<candidate_id>". Nothing else affects it.
The script needs only the Python standard library.
"""
import argparse
import hashlib
import json
import sys
from collections import Counter
from datetime import date
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCES_FILE = ROOT / 'docs/connected-records/experiments/evidence-trials/sources.json'
FRAME_FILE = 'release-1533-pilot-frame.tsv'
OFFICIALS_FILE = 'release-1533-officials.tsv'
PINS = {
    FRAME_FILE: '323be163c9ae44ff7ff6d192669eb7c968efac8f8643158d874c3f27d84cba71',
    OFFICIALS_FILE: 'c90cce888789c43d3efac7831babf2562c4b12a4ff0370cc967a609ec70c816e',
}

SEED = 20261214
WINDOW_START = date(2025, 1, 3)
WINDOW_END = date(2026, 11, 30)

CHAMBERS = {'rep': 'House', 'sen': 'Senate'}
PARTIES = ('Democrat', 'Republican')
STRATA = [f'{chamber} {party}' for chamber in CHAMBERS.values() for party in PARTIES]

REASON_OUTSIDE_WINDOW = 'outside window or no date'
REASON_NO_OFFICIAL = 'no official'
REASON_NO_CHAMBER = 'no chamber in roster'
REASON_PRESIDENT = 'President'
REASON_DEVELOPMENT = 'development source'


class FrameError(Exception):
    """The input is not the file that this script expects."""


def sha256_hex(data):
    return hashlib.sha256(data).hexdigest()


def read_pinned(directory, name):
    """Return the lines of a private file after its SHA-256 matches the pin."""
    path = Path(directory) / name
    if not path.is_file():
        raise FrameError(f'{name} is missing in {directory}.')
    data = path.read_bytes()
    if sha256_hex(data) != PINS[name]:
        raise FrameError(f'{name} does not match its pin in this tool.')
    return data.decode('utf-8').splitlines()


def read_manifest():
    return json.loads(SOURCES_FILE.read_text(encoding='utf-8'))


def development_urls(manifest):
    return {source['url'] for source in manifest.values() if 'url' in source}


def split_row(line, fields, name):
    parts = line.split('|')
    if len(parts) != fields:
        raise FrameError(f'A row of {name} does not have {fields} fields.')
    return parts


def read_officials(lines):
    """Map each official slug to its stratum parts: (chamber, party). Chamber is None when the roster names none."""
    officials = {}
    for line in lines:
        slug, party, chamber, caucus = split_row(line, 4, OFFICIALS_FILE)
        officials[slug] = (chamber, caucus if party == 'Independent' else party)
    return officials


def parse_date(text):
    try:
        return date.fromisoformat(text)
    except ValueError:
        return None


def exclusion_reason(official_id, statement_date, url, officials, development):
    """Return the reason for an exclusion, or None. The checks run in a fixed order. The first reason that applies wins."""
    parsed = parse_date(statement_date)
    if parsed is None or not WINDOW_START <= parsed <= WINDOW_END:
        return REASON_OUTSIDE_WINDOW
    if not official_id:
        return REASON_NO_OFFICIAL
    chamber = officials.get(official_id, (None, None))[0]
    if chamber == 'prez':
        return REASON_PRESIDENT
    if chamber not in CHAMBERS:
        return REASON_NO_CHAMBER
    if url in development:
        return REASON_DEVELOPMENT
    return None


def stratum_of(official_id, officials):
    chamber, party = officials[official_id]
    stratum = f'{CHAMBERS[chamber]} {party}'
    if stratum not in STRATA:
        raise FrameError(f'The roster puts {official_id} in a stratum that the frame does not define.')
    return stratum


def rank_key(candidate_id):
    return sha256_hex(f'{SEED}|{candidate_id}'.encode('utf-8'))


def draw(frame_lines, officials, development):
    """Return (strata, excluded). strata maps a stratum to rows in rank order. excluded holds (reason, row) pairs."""
    members = {stratum: [] for stratum in STRATA}
    excluded = []
    for line in frame_lines:
        row = split_row(line, 5, FRAME_FILE)
        candidate_id, official_id, statement_date, _ticks, url = row
        reason = exclusion_reason(official_id, statement_date, url, officials, development)
        if reason:
            excluded.append((reason, candidate_id, statement_date, url))
        else:
            members[stratum_of(official_id, officials)].append((candidate_id, statement_date, url))
    ranked = {stratum: sorted(rows, key=lambda row: rank_key(row[0])) for stratum, rows in members.items()}
    return ranked, sorted(excluded, key=lambda row: (row[0], row[1]))


def write_output(path, ranked, excluded):
    lines = ['stratum\trank\tcandidate_id\tstatement_date\turl']
    for stratum, rows in ranked.items():
        lines += [f'{stratum}\t{rank}\t{candidate_id}\t{statement_date}\t{url}'
                  for rank, (candidate_id, statement_date, url) in enumerate(rows, 1)]
    lines += [f'excluded: {reason}\t\t{candidate_id}\t{statement_date}\t{url}'
              for reason, candidate_id, statement_date, url in excluded]
    Path(path).write_text('\n'.join(lines) + '\n', encoding='utf-8')


def counts_report(ranked, excluded):
    lines = [f'{stratum}: {len(rows)}' for stratum, rows in ranked.items()]
    reasons = Counter(reason for reason, *_ in excluded)
    lines += [f'excluded, {reason}: {count}' for reason, count in sorted(reasons.items())]
    return '\n'.join(lines)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument('export_dir', help='the private Release 1533 export folder')
    parser.add_argument('output', help='the private TSV to write')
    args = parser.parse_args(argv)
    try:
        manifest = read_manifest()
        officials = read_officials(read_pinned(args.export_dir, OFFICIALS_FILE))
        frame_lines = read_pinned(args.export_dir, FRAME_FILE)
        ranked, excluded = draw(frame_lines, officials, development_urls(manifest))
    except FrameError as error:
        print(error, file=sys.stderr)
        return 1
    write_output(args.output, ranked, excluded)
    print(counts_report(ranked, excluded))
    return 0


if __name__ == '__main__':
    sys.exit(main())
