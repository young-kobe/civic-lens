# Reuse published evidence

Start with the question. Use existing typed facts when they answer it.
A new interpretation needs its own evidence and review.

| Question | What the record supplies | What still needs a check |
|---|---|---|
| Which issue appears on a record? | The release stores its issue IDs, names, definitions and examples. | A shared tag gives no position or direction. |
| What did the official say? | The cited statement revision holds the exact quote. | Check who spoke and who published the page. |
| How did the official vote? | The cited roll call gives the question, date and recorded cast when available. | Determine what the motion did and whether it decided the quoted provision. |
| Does one record support another? | An approved relationship binds revisions, a quote and a cited fact. | Check the [evidence limit](pipeline.md#rules-for-every-connection) and current publication status. |

## Ownership

- Editors maintain definitions in `config/issues.json`. Keep the release copies in `release_issues`.
  The [measurement](experiments/measure-issue-definition-reuse.sql) found no reason for a new versioning table.
  If a legacy ID lacks a definition, fix it in `PublicationCatalog`.
- Feature stores own typed rows and foreign keys. Preserve the source version, exact passage, date and cutoff.
- `PublicApi` reads restricted views for one release. Use [bounded reads](graph.md#tool-choice) and enforce withdrawals before returning data.
  A failed read never establishes absence. Never send a private candidate to a public client.

## Offline interface check

The [SQLite example](experiments/reuse-issue-facts.sql) reuses six member casts across three House roll calls.
The [fixture check](experiments/setup-experiments-results.md#6-fixture-casts-verification-reuse-issue-factssql) matched all six against Clerk XML.
A poll can supply context. It cannot establish that a member endorsed a survey answer.

```sh
python3 -c "import sqlite3, pathlib; c = sqlite3.connect(':memory:'); c.executescript(pathlib.Path('docs/connected-records/experiments/reuse-issue-facts.sql').read_text())"
```

This tests fixed inputs only. Verify latency, access and rollback separately.
