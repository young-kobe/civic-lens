"""Generate fts5-parity.json with SQLite FTS5 (tokenize='porter') and bm25(), and the paragraphs that the baseline's Paragraphs class reads from invented HTML.

Run once: python3 generate.py > fts5-parity.json
The passages and queries are invented for this test. They are not taken from any record.
The expected rankings come from the same statement the Python baseline uses in text-trials.py:
SELECT id FROM p WHERE p MATCH ? ORDER BY bm25(p), id, rowid, then the first row of each id.
"""
import json
import re
import sqlite3
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[4] / "docs/connected-records/experiments/evidence-trials"))
from inputs import Paragraphs  # the baseline's own paragraph reader

PASSAGES = [
    ("w/1", "The Secretary shall remove unlawful images from covered platforms within 48 hours of a valid notice."),
    ("w/1", "A platform that fails to remove the images faces civil penalties, and removal notices must be kept for two years."),
    ("w/2", "Nothing in this section limits the authority of a State to enforce its own criminal laws against offenders."),
    ("w/3", "Criminal offenses include assault of a law enforcement officer, and assaulted officers may report the offenses."),
    ("w/4", "Penalties for offenses: offenders removed from detention shall be reported. Detention reports are due yearly."),
    ("v1", "On the question: Will the Senate pass the platform removal bill? Result: passed, 48 yeas and no nays."),
    ("v2", "On the amendment: Will the Senate agree to the detention amendment? Result: rejected."),
    ("t/1", "Tie text alpha beta gamma delta."),
    ("t/2", "Tie text alpha beta gamma delta."),
    ("t/2", "Tie text alpha beta gamma delta."),
    ("u/1", "The café offered naïve visitors a résumé of the city's plan; the plan didn't cover 2025-26 budgets (B2B)."),
    ("u/2", "The mayor’s “smart” plan: removing barriers, funding libraries, and renewing 3 leases."),
    ("p/1", "Section 4. Grants. The agency may award grants, and each grantee shall report on the grants it awarded."),
    ("p/2", "Appropriations are authorized for 2024 through 2030. The appropriations remain available until expended."),
]

QUERIES = [
    ("removal of images", "will help remove images from the platforms within 48 hours"),
    ("criminal offenses", "expanded the list of criminal offenses to include assault of a law enforcement officer"),
    ("detention", "Detention of offenders removed"),
    ("repeated word", "plan plan plan budgets"),
    ("tie order", "alpha gamma"),
    ("accents", "cafe naive resume"),
    ("punctuation and digits", "The city's plan, B2B 2025-26!"),
    ("curly quotes", "the mayor's smart plan removes barriers"),
    ("grants", "grantee awarded grants"),
    ("appropriations", "appropriation authorized through 2030"),
    ("no match", "zebra xylophone"),
    ("no words", "?!"),
]

PAGES = [
    "<p>One <b>bold</b> &amp; two</p>",
    "<div><p>Curly &#8217;s &rsquo; &ldquo;quoted&rdquo;&nbsp;text &lt;tag&gt; &copy; 2025</p></div>",
    "<p>Before</p><!-- <p>hidden</p> --><script>var p = '<p>script</p>';</script><p>After comment</p>",
    "<p>Unclosed paragraph<p>Second wins</p>",
    "<p/><p>Empty one before</p>",
    "<P CLASS=\"x\">Upper case</P><p>a < b and c</p>",
    "<p title=\"a>b\" data-x='y>z'>Attribute with angle</p>",
    "<p>\n  Many\t\tspaces\n and\u00a0lines  </p><p>Trailing text only",
]

STEMS = """cats ponies ties caresses uses yes agreed feed plastered motoring sing conflated troubled sized hopping falling filing happy sky
relational conditional rational valenci digitizer operator formative formalize electrical goodness revival allowance inference airliner
adjustable defensible irritant replacement adjustment dependent adoption homologous communism activate angulariti effective bowdlerize
probate rate cease controll roll removal removing removed platforms enforcement criminal offenses assaulted offenders detention reports
penalties grantee awarded appropriations authorized expended renewing libraries barriers budgets leases visitors café naïve résumé
b2b 2025 the is as of agencies hospitals provisions amendments congressional legislation regulations national eventually generalization
organization organizational hesitation vileness triplicate hopefulness formality sensitivity sensibility decisions revisions reviewing""".split()


def ranking(query):
    db = sqlite3.connect(":memory:")
    db.execute("CREATE VIRTUAL TABLE p USING fts5(id UNINDEXED, body, tokenize='porter')")
    db.executemany("INSERT INTO p VALUES (?,?)", PASSAGES)
    words = re.findall(r"[a-z0-9]+", query.lower())
    if not words:
        return []
    match = " OR ".join(f'"{w}"' for w in words)
    rows = db.execute("SELECT id FROM p WHERE p MATCH ? ORDER BY bm25(p), id, rowid", (match,))
    return list(dict.fromkeys(r[0] for r in rows))


def paragraphs(html):
    page = Paragraphs()
    page.feed(html)
    return page.paragraphs


def stem(word):
    db = sqlite3.connect(":memory:")
    db.execute("CREATE VIRTUAL TABLE p USING fts5(body, tokenize='porter')")
    db.execute("CREATE VIRTUAL TABLE v USING fts5vocab(p, 'row')")
    db.execute("INSERT INTO p VALUES (?)", (word,))
    terms = [r[0] for r in db.execute("SELECT term FROM v")]
    return terms[0] if len(terms) == 1 else None


print(json.dumps({
    "provenance": f"Invented passages and queries. Rankings and stems generated once with Python sqlite3 {sqlite3.sqlite_version} FTS5 "
                  "(tokenize='porter', bm25() defaults) by generate.py in this folder.",
    "passages": [{"id": i, "text": t} for i, t in PASSAGES],
    "queries": [{"name": n, "query": q, "ranked": ranking(q)} for n, q in QUERIES],
    "stems": [[w, stem(w)] for w in STEMS],
    "pages": [{"html": h, "paragraphs": paragraphs(h)} for h in PAGES],
}, ensure_ascii=False, indent=1))
