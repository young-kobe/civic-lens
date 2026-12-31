# Civic Lens

Civic Lens helps people check what U.S. officials said and did against the original records.
Readers can follow a statement to a related bill or vote and inspect the cited evidence.
The site also covers executive actions, document changes and weekly briefs.

**[Connected Records](docs/connected-records.md)** is the active project.
The private pilot tests when a vote supports a link to a statement.
A vote on a whole bill cannot establish a position on each provision.

- See the [roadmap](docs/roadmap.md) for priorities and decisions.
- Use the [architecture lookup table](docs/architecture.md#lookup-table) to find a feature, its rules and its tests.
- Use [operations](docs/operations.md) for local runs, deployment and recovery.
- Read [AGENTS.md](AGENTS.md) before changing the code.

## Start here

Install the SDK in `global.json`. The full suite uses Docker for disposable Postgres databases.
See [operations](docs/operations.md) for checks that need no database.
Ordinary tests make no paid model calls.

```sh
dotnet restore --locked-mode
dotnet build --no-restore --configuration Release
dotnet test --no-build --configuration Release
dotnet run --project src/CivicLens.Collector -- --help
```

## Navigate the repository

Projects under `src/` share the `CivicLens.` prefix. Feature folders follow the same names across layers.

| Project | Responsibility |
|---|---|
| Core | Domain rules and immutable records |
| Collection.Contracts and Collector | Capture format, bounded fetching and source evidence |
| Application | Use cases, job policy, approval checks and external interfaces |
| Infrastructure | Postgres stores, parsers and provider adapters |
| Host | CLI, worker, private review workspace and release publisher |
| Publication.Contracts | Published record types, schema and limits |
| PublicApi | Public pages, read API, search and reader reports |
| PublicWeb | Shared Razor components for public pages |

Tests mirror these layers under `tests/CivicLens.Tests/`. Architecture tests enforce project boundaries.
Keep private captures, pilot files and generated releases outside Git.

Code uses [AGPL-3.0](LICENSE). Published record text and data files use CC BY 4.0.
