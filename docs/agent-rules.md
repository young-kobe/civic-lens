# Agent working rules

Use these project rules with [AGENTS.md](../AGENTS.md) and the decisions in the task brief.

## Git

- Start each branch from fresh `origin/main` with `aye worktree <branch>`.
- Stack PRs only at the owner's request. Keep the base on main and write "Stacked on #N, merge after #N".
- Merge main into the feature branch. Do not rebase or use a bare `git stash`.
- Push only authorized feature branches. Never push main.
- Only merge at the owner's request. Use `aye pr merge <number>` to check CI on the exact head and enforce the merge gate.
- Keep commits and PRs free of co-author lines, session notes and session links.

## Decisions

- Ask the owner before you change a contract, lock order, schema shape, config convention, image, or public wording, unless the brief decides it.
- Finish the independent parts first. Then report the options, the precedent you checked, the tradeoffs, and a recommendation.
- A model prediction is never a human approval.

## Code and data

- Remove code that loses its last caller. Reuse shared UI components. Write for first-time readers.
- Store application data in columns and child tables. Keep JSON only when the exact text matters.
  Examples include hashed configuration, byte-compared documents and raw model or collector messages.
  Explain why each stored JSON column is necessary.
- Store links as rows with stable IDs and foreign keys. Do not put IDs inside JSON.
- Do not add compatibility shims, dual reads, dual writes, or tolerant parsers for old shapes. Use a one-time backfill instead. A production data move can keep an old reader for one deploy only.
- Write a code comment only when the code cannot show the reason, for example lock order, security, or a platform quirk. Put test intent in test names and assertion messages.
- A parallel UI route PR changes only its own components and CSS. It puts a needed shared change under "Open questions" and never copies a shared component.
- Do not run a new paid measure when a result is already proven. State on the PR what you did not measure.

## Checks

- Run a locked restore, a Release build, and the test classes that the change touches. CI runs the full suite.
- On the shared machine use `aye run` for heavy commands. It enforces the memory limit and holds the machine lock.
- Use one `FullyQualifiedName~<Class>` filter in each test command, with no `|`.
- Check docs with `python3 tools/check-docs.py --check` and `python3 tools/render-architecture.py --check`.
  Check formatting with `dotnet format CivicLens.slnx --verify-no-changes --no-restore`.
- Regenerate the schema docs after a migration.
- For a public UI change, check the pages in a browser at 360 and 1280 px, in light and dark themes. View the screenshots.
- Report what you did not run. Report skipped tests.

## Writing

Write commits, docs, and comments in ASD-STE100 Simplified Technical English. Use the active voice and short sentences. Do not use em or en dashes.

- Put commands, environment variables, and recovery steps in `docs/operations.md`. Feature docs hold behavior.
- Keep each rule and its ID in a feature doc. Remove decision dates and rejected options. Git holds history.
- Keep a measurement only when an open roadmap item depends on it. Delete measurement logs.
- Let generated schema files own column and table lists. Docs keep the rule, its enforcer, and its test.

## Limits

- Cloud agents get no secrets and no access to production systems.
- Do not read or print a credential. Do not add one to a command line, a log, or a commit.
- Add a new source only through an official API, bulk file, or feed, after a terms and robots check. Do not get around a blocked site.
- Do not send a personal email address in a request.
