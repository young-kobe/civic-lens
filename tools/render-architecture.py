#!/usr/bin/env python3
"""Generate Mermaid references and an offline HTML explorer from one graph source."""
import argparse
import html
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
VIEWS = [
    {
        "title": "Collection to publication",
        "relation": "Next",
        "description": "Each record needs evidence and approval. The publisher writes data. PublicApi builds the pages.",
        "nodes": [
            ("config", "Coverage configuration", "People, roles, sources and tracked issues set the scope of collection."),
            ("app", "Collection jobs", "The application schedules work and controls budgets, retries and recovery."),
            ("collector", "Collector", "A separate C# process fetches sources within the request limits. It returns raw captures and discovered links."),
            ("evidence", "Verified evidence", "The application checks each receipt and capture before import. Postgres and content-addressed files retain the evidence."),
            ("analysis", "Drafts and fact records", "Code prepares official facts. Models can draft summaries and suggest links. A suggestion cannot approve a record."),
            ("review", "Approval", "Code checks eligible records. People review records that need judgment. Every approval binds to the exact revision and evidence."),
            ("release", "Published release", "The worker verifies approved records, writes release data and switches the active release."),
            ("public", "Public pages and API", "PublicApi renders pages from published views and uses a separate search database. Caddy serves release photos."),
        ],
        "edges": [("config", "app"), ("app", "collector"), ("collector", "evidence"), ("evidence", "analysis"), ("analysis", "review"), ("review", "release"), ("release", "public")],
    },
    {
        "title": "Project dependencies",
        "relation": "References",
        "description": "The list shows direct project references. Architecture tests enforce these boundaries.",
        "nodes": [
            ("host", "Host", "The CLI, private review workspace and worker share application handlers. The worker publishes releases."),
            ("infra", "Infrastructure", "Runs the collector, verifies captures and implements the Postgres and model adapters."),
            ("app", "Application", "Use cases, durable job policy and external interfaces. Logging abstractions are its only package."),
            ("core", "Core", "Domain rules for evidence, identity and review. No dependencies."),
            ("cc", "Collection.Contracts", "Requests, capture metadata, limits and receipts. No dependencies."),
            ("pc", "Publication.Contracts", "Published records, limits and shared rules for readers and publication. No dependencies."),
            ("web", "PublicWeb", "Razor components for public pages and shared controls for the private workspace."),
            ("api", "PublicApi", "Serves public pages and records. Only the public_api views provide access to operational data. Search uses its own database."),
            ("collector", "Collector", "Independent executable. Its only project reference is Collection.Contracts."),
        ],
        "edges": [("host", "app"), ("host", "infra"), ("host", "web"), ("infra", "app"), ("app", "core"), ("app", "cc"), ("app", "pc"), ("collector", "cc"), ("web", "pc"), ("api", "pc"), ("api", "web")],
    },
]


def markdown():
    blocks = []
    for view in VIEWS:
        lines = [f'### {view["title"]}', "", view["description"], "", "```mermaid", "flowchart LR"]
        lines += [f'    {key}["{label}"]' for key, label, _ in view["nodes"]]
        lines += [f"    {a} --> {b}" for a, b in view["edges"]]
        lines += ["```", ""]
        blocks.append("\n".join(lines))
    return "\n".join(blocks)


def render_html():
    links = []
    sections = []
    for i, view in enumerate(VIEWS):
        title = html.escape(view["title"])
        links.append(f'<a href="#view-{i}">{title}</a>')
        labels = {key: html.escape(label) for key, label, _ in view["nodes"]}
        rows = []
        for key, _, description in view["nodes"]:
            targets = [f'<a href="#view-{i}-{target}">{labels[target]}</a>'
                       for source, target in view["edges"] if source == key]
            related = f'<p>{html.escape(view["relation"])} {", ".join(targets)}</p>' if targets else ""
            rows.append(f'<li id="view-{i}-{key}" tabindex="-1"><h3>{labels[key]}</h3>'
                        f'<div>{html.escape(description)}{related}</div></li>')
        sections.append(f'<section id="view-{i}"><h2>{title}</h2><p>{html.escape(view["description"])}</p>'
                        f'<ol>{"".join(rows)}</ol><a href="#top">Back to top</a></section>')
    return '''<!doctype html>
<html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Civic Lens architecture</title>
<style>
:root{color-scheme:light dark}body{max-width:62rem;margin:auto;padding:clamp(1rem,4vw,3rem);font:1rem/1.55 system-ui,sans-serif;overflow-wrap:anywhere}
h1,h2,h3{line-height:1.2;letter-spacing:-.02em}h1{margin:0 0 1rem}h2{margin:0}h3{font-size:1.1rem;margin:0}
nav{display:flex;flex-wrap:wrap;gap:.25rem 1.5rem}a{display:inline-block;padding-block:.3rem;text-underline-offset:.16em}
section{margin:2.5rem 0;scroll-margin-top:1rem}ol{padding:0;list-style:none}li{display:grid;gap:.4rem 1.5rem;padding:1rem .75rem;border-top:1px solid GrayText;scroll-margin-top:1rem}
li p{margin:.25rem 0 0}li:target,:focus-visible{outline:2px solid LinkText;outline-offset:2px}
@media(min-width:45rem){li{grid-template-columns:15rem 1fr}}
</style>
<main id="top"><h1>Civic Lens architecture</h1><nav>''' + ''.join(links) + '</nav>' + ''.join(sections) + '</main></html>'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    path = ROOT / 'docs/architecture.md'
    original = path.read_text()
    start, tail = original.split('<!-- diagrams:start -->', 1)
    _, end = tail.split('<!-- diagrams:end -->', 1)
    expected = start + '<!-- diagrams:start -->\n' + markdown() + '\n<!-- diagrams:end -->' + end
    if args.check:
        if original != expected:
            raise SystemExit('Architecture diagrams are stale; run tools/render-architecture.py.')
        print('Architecture diagrams match their source definitions.')
        return
    path.write_text(expected)
    output = ROOT / 'artifacts/architecture.html'
    output.parent.mkdir(exist_ok=True)
    output.write_text(render_html())
    print(output)


if __name__ == '__main__':
    main()
