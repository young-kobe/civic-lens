# Architecture

Civic Lens helps readers follow a US federal issue from a statement to a recorded decision.
Start with the relevant feature below. Each feature lists its rules, tests, storage and code.

## Lookup table

| Task | Start here | Implementation |
|---|---|---|
| Check the scope | [Product](#product-scope), [editorial rules](#editorial-rules), [roadmap](roadmap.md) | [Connected Records](connected-records.md) |
| Evaluate a connection | [Private pilot](connected-records/evaluation.md), [reader test](connected-records/reader.md) | [Retrieval baseline](architecture/statements.md#relationship-retrieval-baseline) |
| Check a boundary | [Layers](#layers-and-dependency-rules), [stack](#chosen-stack), [invariants](#invariants) | [Architecture tests](../tests/CivicLens.Tests/Architecture/ArchitectureTests.cs) |
| Trace a change | [Data flow](#data-flow), [versions](#behavior-versions), [glossary](#glossary) | [Worker](#shared-worker-mechanics), [lock order](#advisory-locks) |
| Configure coverage | [People and sources](architecture/configuration.md#people-and-sources), [issues](architecture/configuration.md#tracked-issues), [replay](architecture/configuration.md#revisions) | [Configuration](architecture/configuration.md#code-map) |
| Fetch evidence | [Protocol](architecture/collection.md#collector-protocol), [robots and pacing](architecture/collection.md#robots-and-pacing), [discovery](architecture/collection.md#discovery-and-admission) | [Collection](architecture/collection.md#code-map) |
| Recover a job | [Scheduling](architecture/collection.md#autonomous-collection-engine), [retries](architecture/collection.md#managed-collection-jobs), [receipts](architecture/collection.md#receipt-handoff-and-replay) | [Import](architecture/collection.md#collection-domain-and-import-rules) |
| Identify an official | [Terms](architecture/roster.md#behavior), [photos](architecture/roster.md#member-photos), [ZIP and district](architecture/districts.md#behavior) | [Roster](architecture/roster.md#code-map), [districts](architecture/districts.md#code-map) |
| Compare documents | [Extraction](architecture/documents.md#extraction), [history](architecture/documents.md#history), [evidence pages](architecture/documents.md#evidence-pages) | [Documents](architecture/documents.md#code-map) |
| Check a draft | [Analysis jobs](architecture/analysis.md#behavior), [prompts](architecture/analysis.md#prompt-and-output), [budgets](architecture/analysis.md#storage-and-contracts) | [Analysis](architecture/analysis.md#code-map) |
| Check a statement | [Issue gate](architecture/statements.md#issue-gate), [drafting](architecture/statements.md#statement-drafting), [review](architecture/statements.md#statement-review) | [Statements](architecture/statements.md#code-map) |
| Link two records | [Candidate pairs](architecture/statements.md#relationship-drafting), [review](architecture/statements.md#relationship-review) | [Published links](architecture/publication.md#relationship-record) |
| Follow a bill | [Daily window](architecture/bills.md#daily-window), [gate](architecture/bills.md#bill-gate), [status](architecture/publication.md#bill-status-line), [history](architecture/publication.md#bill-history-snapshots) | [Bills](architecture/bills.md#code-map) |
| Check a sponsorship | [Candidates](architecture/bills.md#action-candidate), [drafts](architecture/actions.md#step), [edits](architecture/actions.md#revision-and-append), [review](architecture/actions.md#action-review) | [Actions](architecture/actions.md#code-map) |
| Check a vote | [House](architecture/votes.md#parsing), [Senate](architecture/votes.md#voteview-senate-collection), [kind](architecture/votes.md#decisions), [member votes](architecture/votes.md#vote-review) | [Votes](architecture/votes.md#code-map) |
| Check a presidential document | [Federal Register](architecture/executive-actions.md#window-and-jobs), [admission](architecture/executive-actions.md#admission), [review](architecture/executive-actions.md#review) | [Executive actions](architecture/executive-actions.md#code-map) |
| Verify a brief | [Selection](architecture/briefs.md#selection), [citations](architecture/briefs.md#brief-check), [review](architecture/briefs.md#brief-review), [staleness](architecture/briefs.md#staleness) | [Briefs](architecture/briefs.md#code-map) |
| Review a revision | [Queue](architecture/review.md#lists-and-paging), [decisions](architecture/review.md#review-decisions), [approval](architecture/review.md#approval-check) | [Review](architecture/review.md#code-map), [Host](architecture/host.md#code-map) |
| Publish or recover | [Release](architecture/publication.md#publish), [automatic publication](architecture/publication.md#automatic-publication), [rollback](architecture/publication.md#rollback), [retention](architecture/publication.md#release-retention) | [Publication](architecture/publication.md#code-map) |
| Serve a page | [Design](architecture/public-site.md#decisions), [reader flows](architecture/public-site.md#behavior), [server pages](architecture/search.md#server-pages) | [Public site](architecture/public-site.md#code-map) |
| Search or read records | [Views](architecture/publication.md#public-api-views), [ingest](architecture/search.md#ingest), [search](architecture/search.md#search), [API](architecture/search.md#api) | [Search](architecture/search.md#code-map) |
| Resolve a reader report | [Import](architecture/search.md#operational-pull), [review](architecture/review.md#reader-reports), [corrections](architecture/publication.md#corrections-and-withdrawal) | [Report queue](operations.md#reader-report-queue) |
| Inspect tables, keys and indexes | [Generated schemas](architecture/schema/) | [Schema checks](../tests/CivicLens.Tests/Infrastructure/SchemaReferenceTests.cs) |
| Run or deploy | [Commands](operations.md), [production](operations.md#production-runbook), [backups](operations.md#backups) | [Host entry point](../src/CivicLens.Host/Program.cs) |

## Product scope

Readers can start with a topic, an official or a ZIP code.
Statements, actions, tracked document changes and weekly briefs share the same evidence.
Coverage comes from configuration. Adding an official on a supported source needs no code change.

### Record terms

- A **statement** covers one source document. It identifies the speaker, date and exact quotations.
- An **action** records what an official did, such as sponsoring a bill or casting a vote.
  How Congress later treated the bill is separate context.
- An **executive action** records a presidential document from the Federal Register.
  Original documents include their text. The optional [summary](architecture/executive-actions.md) defaults to off.
- A **relationship** links a statement to a specific action or vote. A person must approve the link.

### Editorial rules

- Distinguish a proposal, a procedural motion, a final decision and an observed effect.
  Timing alone cannot establish a link or a cause.
- Separate event, publication and observation dates. State any uncertainty about edits. Give each brief a period and cutoff.
- Explain coverage gaps and source failures. A missing record cannot establish inactivity.
- Keep exact citations. Code checks facts from Congress.gov, House Clerk XML, Voteview Senate files and the Federal Register.
  Code also approves [qualifying statements from an official's office](architecture/statements.md#statement-code-approval).
- A model can propose a draft. Only a person can make a human review decision.
  Bind approval to the exact revision and evidence. Publish separately. Identify model text on the page.

## Layers and dependency rules

| Project | Owns | Boundary |
|---|---|---|
| Core | Identity, evidence and review rules | No project or package dependencies |
| Collection.Contracts | Requests, receipts, limits and protocol versions | No storage, scheduling or dependencies |
| Publication.Contracts | Published data and shared rules such as `BillStatusMeaning` | No project or package dependencies |
| Collector | Bounded fetching, discovery and raw captures | Only Collection.Contracts and AngleSharp. No database, jobs or AI |
| Application | Use cases, job policy, budgets, approval and external interfaces | Core, both contracts and logging abstractions |
| Infrastructure | Process execution, capture checks, Postgres and provider adapters | References Application. Domain rules stay in Core |
| Host | CLI, worker, private review and publication | Composes Application, Infrastructure and PublicWeb |
| PublicWeb | Shared Razor components and public pages | Publication.Contracts and the ASP.NET shared framework. No storage access |
| PublicApi | Public pages, read API, search and report intake | Publication.Contracts, PublicWeb and Npgsql. Only published operational views |

`PublicApi` reads operational data through the `civic_lens_public` role and `public_api` views.
It uses its own search database. Caddy serves release photos.
An operational database outage stops live reads. Cached pages remain available.

Run `python3 tools/render-architecture.py` to update both diagrams and open `artifacts/architecture.html` for the interactive view.

<!-- diagrams:start -->
### Collection to publication

Each record needs evidence and approval. The publisher writes data. PublicApi builds the pages.

```mermaid
flowchart LR
    config["Coverage configuration"]
    app["Collection jobs"]
    collector["Collector"]
    evidence["Verified evidence"]
    analysis["Drafts and fact records"]
    review["Approval"]
    release["Published release"]
    public["Public pages and API"]
    config --> app
    app --> collector
    collector --> evidence
    evidence --> analysis
    analysis --> review
    review --> release
    release --> public
```

### Project dependencies

The list shows direct project references. Architecture tests enforce these boundaries.

```mermaid
flowchart LR
    host["Host"]
    infra["Infrastructure"]
    app["Application"]
    core["Core"]
    cc["Collection.Contracts"]
    pc["Publication.Contracts"]
    web["PublicWeb"]
    api["PublicApi"]
    collector["Collector"]
    host --> app
    host --> infra
    host --> web
    infra --> app
    app --> core
    app --> cc
    app --> pc
    collector --> cc
    web --> pc
    api --> pc
    api --> web
```

<!-- diagrams:end -->

## Conventions

Use the [repository rules](../AGENTS.md) for project structure, tests and ownership.
Share components through PublicWeb. Pass display data into them. Keep editorial decisions in application and domain code.
Verify imported evidence and keep its provenance. Never import credentials or operational files from a legacy system.

### Chosen stack

- [The SDK pin](../global.json), project files and package locks specify exact versions.
  [Build policy](../Directory.Build.props) applies across the [solution](../CivicLens.slnx).
- Collector and Infrastructure use separate AngleSharp adapters for discovery and text extraction.
  Neither runs scripts or loads linked resources. `HtmlParseParityTests` checks both against the same inputs.
  `CaptureDecoder` and `DiscoveryCandidates` own shared collector rules.
- Infrastructure owns EF Core, its private design tools and the Anthropic SDK.
  Application logs through `Microsoft.Extensions.Logging.Abstractions`. PublicApi uses Npgsql directly.
- Public pages use static server rendering with small JavaScript enhancements.
  Only the private Sources page needs interactive Blazor Server.
- Docker Compose runs the application, collector jobs and Postgres on the Jetson.
  The [production runbook](operations.md#production-runbook) covers deployment and recovery.

## Shared worker mechanics

`WorkerLoop`, at the Application project root, owns four shared mechanics:

- It waits for a wakeup and reconnects after a 2-second failure backoff. `CollectionJobWorker`, `AnalysisWorker`, and `StageWorker` use this. `StageWorker` runs the `publishing` stage and the report pull.
- It renews a lease while work runs. Only `EvidenceProcessingWorker` and `AnalysisWorker` use this, because collection jobs keep `CollectionJobLeaseGuard`.
- It passes the loop heartbeat to the wait. `WorkerBeat` writes the beat, and every worker loop uses it. See [collection](architecture/collection.md#autonomous-collection-engine).
- It owns the recoverable-exception rule and the type-name error code.

A refused renewal cancels the work at once. A failed renewal is tried again while time is left before the lease deadline. The deadline counts from when the last successful renewal request was sent. Each attempt stops at that deadline.

`RenewLeaseAsync` takes a `TimeProvider` for its waits, its deadline, and its attempt time limit. It defaults to the system clock. The recovered-renewal test uses a manual clock to drive lease timers without real-time sleeps.

The collection and evidence workers keep their own claim, checkpoint, and progress logic. `AnalysisWorker` owns that logic, and the budget and pause logic, for every analysis feature; see [analysis](architecture/analysis.md#behavior).

`IWorkerWakeup` is the one wakeup port. `DatabaseClock`, at the Infrastructure project root, owns the database clock expression and its read. Every store that reads database time uses it, and so does `PostgresDeadlineWakeup`. `PostgresDeadlineWakeup`, also at the project root, implements the port with a LISTEN connection and a deadline query.

`CodeVersion`, at the Application project root, owns the git commit SHA of the running build. The SDK property `SourceRevisionId` puts the SHA in the assembly. `BuildCodeVersion` in the Host reads it once at startup and Host composition hands it to the stores. A build with no valid SHA fails every Code revision write and every release write. The worker, `releases publish`, and the review workspace refuse to start without one. They exit with code 2, and the error names a SHA that is present but invalid.

Each wakeup factory gives `PostgresDeadlineWakeup` its own channel and deadline query. `PostgresCollectionPipelineWakeup` is a small factory in its feature folder. `PostgresAnalysisWakeup` is the one factory for analysis queues, and it takes the queue table name and task. `PostgresIntervalWakeup` and `PostgresBriefDraftStore.Wakeup` also build a `PostgresDeadlineWakeup`.

The analysis queues share the `civic_lens_analysis` channel. The notify trigger sends the payload `table:task`. Each analysis listener ignores every other payload and filters its deadline query to its own task.

## Advisory locks

`PostgresAdvisoryLock`, at the Infrastructure project root, owns every advisory lock that C# takes. It names each key and holds the one SQL statement that takes a key. Postgres hashes each text key with `hashtextextended(key, 0)` into one transaction lock. A transaction that needs several keys takes them one statement for each key, in the declared order. Every lock wait uses the default command timeout of the context, the import lock included.

The keys, in their declared order:

- `civic-lens-collection-jobs`: `PostgresCollectionJobStore` takes it at the start of each admission, claim, and settlement transaction. Discovery admission needs no other key, because this key already serializes every admission.
- Review keys: `civic-lens-document-change-review`, `civic-lens-statement-review`, `civic-lens-action-review`, `civic-lens-vote-review`, `civic-lens-executive-action-review`, `civic-lens-relationship-review`, and `civic-lens-brief-review`. Publication takes all seven of them in the order of `PostgresAdvisoryLock.ReviewKeysInOrder`. The vote key comes after the action key. The executive action key comes after the vote key and before the relationship key. Vote drafting, vote review, and vote publication take the vote key. The Federal Register document admission, executive action review, and publication take the executive action key. The admission takes the collection jobs key first.
- The relationship key comes after the vote key and before the brief key. Relationship drafting, relationship review, and publication take it. Publication takes it with the record keys, so the record keys come first, then the relationship key, then the brief key.
- Report row locks: an approval that closes reader reports updates `reader_reports` rows inside its transaction. It holds the review key of its record kind and the draft row lock first. It then updates only report rows of that one record, in one statement. A Dismiss updates one report row and takes no advisory key. The search pull inserts new rows and takes no review key. A report row lock never waits for a review key, so no cycle exists. A close and a Dismiss of the same row wait for each other for one statement. The second one sees the new status and changes nothing or gets a conflict.
- `civic-lens-collection-import`: the import store takes it for each write. No transaction holds it with another key.
- The search service has its own database and its own keys, in `SearchLocks`: `civic-lens-search-schema`, `civic-lens-search-ingest`, and `civic-lens-search-reports`. The report insert takes the reports key and holds it to the commit, so the identity sequence commits in order. `SchemaMigrator` takes the schema key as a session lock, because it runs several statements and one transaction for each file. `IndexTransaction` takes the ingest key as a transaction lock, so a second service cannot write a release at the same time. The search service does not reference Infrastructure, so these keys cannot join the order above. No transaction holds two search keys. See [search](architecture/search.md#behavior).

A transaction that takes a brief draft queue row lock takes it before `civic-lens-brief-review`. The worker settlement locks its row and then takes the brief key. The brief check queue row is the one exception: a transaction that appends a brief revision locks it after the brief key. A publication commit, a release activation, and a review decision that must requeue a brief therefore lock every brief queue row in key order first. They use `BriefStaleness.TakeLocksAsync` and then take the brief key. A decision on a statement, an action, or a vote has saved its decision row and draft status by then. The relationship hook runs first and needs the new state. The commit and the activation take the earlier review keys, which include the relationship key (`PostgresAdvisoryLock.ReviewKeysBeforeBriefs`), then the brief rows, then the brief key.

Extraction and comparison saves take no advisory lock. Each uses `INSERT ... ON CONFLICT DO NOTHING` in one ReadCommitted transaction. See [documents](architecture/documents.md#invariants).

No transaction holds a review key with a collection key.

An analysis settlement can add a draft row or append a revision. It then takes its queue row lock (`FOR UPDATE` in `PostgresAnalysisQueue`) before the review key of its record kind. An action or vote settlement of an unchanged or no-tracked candidate also takes the review key. It does so when its record is rejected or holds a refused-update block. It reads the block under that key. Review and publication writes take review keys only. One exception exists: a save of a brief revision also locks the brief check queue row, after the brief key. No transaction locks a check row and then takes a review key, so no lock cycle exists. An action or vote settlement that code approves then runs the same hooks as a person decision. It locks the relationship queue rows, takes the relationship key, locks the brief queue rows, and takes the brief key, in that order.

A review decision on a statement, an action, or a vote finds the relationship pairs of its record. It saves the decision first. It holds the key of its own record kind, and a record that is not approved ends the hook. Otherwise it locks only the relationship queue rows of its record in pair key order. Then it takes the relationship key. The brief hook comes last, with the brief rows and the brief key. For these three stores, the decision and draft writes happen before the brief locks. `AfterDecisionHooks.InOrder` keeps this order. A settlement that appends a relationship revision locks its own row and then takes the relationship key.

A new brief revision queues a brief check (`BriefCheckQueue`). A person save holds the brief key and then locks the check queue row of its brief. A brief draft settlement locks its draft row, takes the brief key, and then locks the check row. A check settlement and a check claim lock only their own row and take no review key. A save that writes no revision does not queue a check.

The requeue of stale briefs takes the brief key last. A review decision takes the key of its own record kind first. The requeue changes only the queue rows of finished weeks, which no worker holds.

## Invariants

These rules cross features. Each line gives the rule, what enforces it, and the test that protects it. Feature invariants are in each feature doc.

- A capture never changes after import. Enforced by the primary key of `collection_captures` and the insert-only `PostgresCollectionAttemptStore`. Test: `PostgresCollectionAttemptStoreTests.SerializesConcurrentSameAndDistinctAttemptsAndRejectsHashLengthConflict`.
- A model prediction is never a human approval. Enforced by `ReviewPolicy`, which refuses decisions by the analysis author. Test: `ReviewPolicyTests.TheAiDrafterCannotRecordAnyDecisionEvenOnItsOwnDraft`.
- Only the worker path approves by code. It approves actions, House votes, Senate votes, executive actions, and statements from the own office of their official. The reserved subject `civic-lens:code` is the actor. A person cannot act as it. It publishes any record kind through the `publishing` worker stage. Enforced by `ReviewAuthor.IsReserved`, `ReviewAuthorization`, `ReviewWriteRules`, `ReviewRecords.AppendCodeApprovedAsync`, and `PublishRelease`. Tests: `PostgresBillStreamTests.APersonCannotActAsTheCodeSubject`, `PostgresStatementDraftStoreTests.AStatementAiRevisionFromASourceThatIsNotTheOfficialsOwnOfficeWaitsForAPersonBecauseCoverageIsNotAuthorship`, and `PublishApprovedRecordsTests.TheCodeSubjectCanPublishAnyKindBecauseTheWorkerPublishesEveryApprovedRecord`.
- A release holds the exact approved revision. Enforced by `PublishedRecordRules` and `PostgresPublicationStore`, which recheck the review state at commit. Test: `PostgresPublicationStoreTests.ASaveAfterTheBuildBlocksTheCommitBecauseTheServedRevisionWouldBeStale`.
- The collector depends on Collection.Contracts only. Enforced by the dependency map in `ArchitectureTests`. Test: `ArchitectureTests.ProductionProjectsHaveOnlyApprovedDependencies`.
- PublicWeb references Publication.Contracts only. Enforced by the dependency map in `ArchitectureTests`. Tests: `ArchitectureTests.ProductionProjectsHaveOnlyApprovedDependencies` and `ArchitectureTests.ThePublicWebReferencesOnlyThePublicationContracts`.
- Only the current lease holder moves queue work. Each claim issues a new token and a higher fence, and a stale write fails. Enforced by `PostgresCollectionJobStore`, `EvidenceProcessingLifecycle`, and `AnalysisLifecycle`. Test: `PostgresDocumentChangeAnalysisStoreTests.AnExpiredLeaseIsRecoveredAsAnInterruptedRunAndTheStaleOwnerIsFenced`.

## Data flow

One document change moves from a source check to a published release. Each step names the table it writes and the doc that owns it.

1. The worker admits a due source check as a job: `collection_jobs` ([collection](architecture/collection.md#managed-collection-jobs)).
2. The job starts an attempt, and the collector returns a receipt and a capture: `collection_job_attempts`.
3. The import stores the observation and the capture: `collection_attempts` and `collection_captures` ([collection](architecture/collection.md#collection-domain-and-import-rules)).
4. Settlement queues evidence processing: `evidence_processing` ([collection](architecture/collection.md#preparation)).
5. Preparation of a feed or listing admits article jobs: `collection_discoveries`, `collection_admission_batches`, and `collection_candidate_jobs` ([collection](architecture/collection.md#discovery-and-admission)).
6. Extraction stores the text: `document_extractions` ([documents](architecture/documents.md#extraction)).
7. Comparison stores the diff and queues AI drafting: `document_comparisons` and `document_change_analysis` ([documents](architecture/documents.md#history)).
8. The analysis worker records a run and a draft revision: `document_change_analysis_runs`, `document_change_drafts`, and `document_change_revisions` ([analysis](architecture/analysis.md#behavior)).
9. A reviewer records a decision: `document_change_review_decisions` ([review](architecture/review.md#review-decisions)).
10. The owner publishes a release, or the `publishing` stage publishes every approved record: `publication_releases` and the release files ([publication](architecture/publication.md#publish)).

Statements branch at step 6: an admitted article becomes a candidate in `statement_candidates` ([statements](architecture/statements.md)). Bills branch at step 4: a passed bill becomes a candidate in `action_candidates` ([bills](architecture/bills.md)).

## Behavior versions

Each version below has one owner. This table only points to the owners. No shared version file exists, because layers must not depend on one. Bump a version when its behavior changes in a way that old stored data would no longer match. Keep the old behavior readable. A bump-guard test next to each owner pins sample output and the current value. It fails with the name of the constant to bump. The collection protocol and the collection configuration have no bump guard. The API extraction rows are guarded by the preparation tests, which pin each version beside its sample rendered text.

The protocol, configuration, schema, parser, and behavior versions start at the baseline version 1, with one initial EF migration. No reader of an older version exists. Each extraction has one extraction version that names its behavior, for example `html-text-v1`. Versions only grow from now on. A development database from before the baseline needs the [dev database reset](operations.md#dev-database-reset).

| Version | Current value | Owner | Binds | Bump when |
| --- | --- | --- | --- | --- |
| Collection protocol | `1` (`Version`) | `src/CivicLens.Collection.Contracts/CollectionProtocol.cs` | Collector requests, receipts, saved handoffs, job definitions | Collector fetch, parse, or receipt rules change |
| Receipt handoff | `2` | `src/CivicLens.Application/Collection/PendingCollectionHandoff.cs` | Spool files of unimported receipts | The envelope shape changes |
| Publication schema | `1` | `src/CivicLens.Publication.Contracts/PublicationProtocol.cs` | Release manifests and record JSON | The published JSON shape changes |
| Bill history projection | `1`, with legacy copies at `0` | `src/CivicLens.Application/Publication/BillHistoryCapture.cs` | Immutable history copies and release bindings | The stored history representation changes |
| Collection configuration | `1` | `src/CivicLens.Application/Collection/CollectionConfiguration.cs` | Configuration files and stored revision snapshots | Coverage or source fields change meaning |
| Issue configuration | `1` | `src/CivicLens.Application/Issues/IssueConfiguration.cs` (revisions in `IssueConfigurationRevision.cs`) | `config/issues.json` and revision IDs | The snapshot format changes |
| HTML and text extraction | `html-text-v1` | `src/CivicLens.Infrastructure/Documents/CaptureDocumentTextExtractor.cs` | Extraction IDs, text, and citations | Decoding, whitespace, or block-separator output changes |
| Bill detail extraction | `congress-bill-detail-v1` | `src/CivicLens.Application/Collection/Bills/CongressBillParser.cs` | Extraction IDs and text of a bill detail | The parse or the rendered text of a bill detail changes |
| Bill cosponsors extraction | `congress-bill-cosponsors-v1` | `src/CivicLens.Application/Collection/Bills/CongressBillCosponsorsParser.cs` | Extraction IDs and text of a cosponsors page | The parse or the rendered text of a cosponsors page changes |
| Bill actions extraction | `congress-bill-actions-v1` | `src/CivicLens.Application/Collection/Bills/CongressBillActionsParser.cs` | Extraction IDs and text of an actions page | The parse or the rendered text of an actions page changes |
| Bill subjects extraction | `congress-bill-subjects-v1` | `src/CivicLens.Application/Collection/Bills/CongressBillSubjectsParser.cs` | Extraction IDs and text of a subjects page | The parse or the rendered text of a subjects page changes |
| Bill text extraction | `congress-bill-text-v1` | `src/CivicLens.Application/Collection/Bills/CongressBillTextParser.cs` | Extraction IDs and text of a bill text | The decode, the header, or the window rule changes |
| Bill summaries extraction | `congress-bill-summaries-v1` plus the version of the HTML extraction | `src/CivicLens.Application/Collection/Bills/CongressBillSummariesParser.cs` | Extraction IDs and text of a summaries page | The parse or the rendered text of a summaries page changes |
| House vote detail extraction | `congress-house-vote-v1` | `src/CivicLens.Application/Collection/HouseVotes/HouseVoteParser.cs` | Extraction IDs, text, and citations of a House vote | The parse or the rendered text of a vote changes |
| House vote members extraction | `congress-house-vote-members-v1` | `src/CivicLens.Application/Collection/HouseVotes/HouseVoteMembersParser.cs` | Extraction IDs, text, and citations of a House member list | The parse or the rendered text of a member list changes |
| Feed item statement extraction | `feed-item-statement-v1` plus the version of the HTML extraction | `src/CivicLens.Application/Collection/FeedStatements/FeedStatementExtractions.cs` | Extraction IDs, text, and citations of a feed item | The parse or the rendered text of a feed item changes |
| Voteview Senate vote extraction | `voteview-senate-vote-v1` | `src/CivicLens.Application/Collection/VoteviewVotes/VoteviewParser.cs` | Extraction IDs, text, and citations of a Voteview Senate vote | The parse or the rendered text of a roll call changes |
| Federal Register document extraction | `federal-register-document-v2` | `src/CivicLens.Application/Collection/FederalRegister/FederalRegisterDocumentParser.cs` | Extraction IDs, text, and citations of a Federal Register document | The parse or the rendered text of a document changes |
| Federal Register text extraction | `federal-register-text-v1` plus the version of the HTML extraction | `src/CivicLens.Application/Collection/FederalRegister/FederalRegisterTextParser.cs` | Extraction IDs and text of the body of an original document | The extractor profile, the header, or the window rule changes |
| Comparison algorithm | `line-lcs-context-v1` | `src/CivicLens.Core/Documents/DocumentComparison.cs` | Stored comparison IDs and hunks | Hunk or word-edit output changes |
| Comparison settings | `bounded-lines-2000-...-v1` | same file | Limits recorded with each comparison | Any limit constant changes |
| Draft task | `document-change-draft-v1` | `src/CivicLens.Application/Analysis/DocumentChangeDraftTask.cs` | Analysis runs | Task flow or output handling changes |
| Draft prompt | `document-change-draft-prompt-v3` | same file | Analysis runs | Prompt text or input framing changes |
| Draft schema | `document-change-draft-schema-v1` | same file | Analysis runs | The model output schema changes |
| Statement draft task | `statement-draft-v1` | `src/CivicLens.Application/Statements/StatementDraftTask.cs` | Statement analysis runs | Task flow or output handling changes |
| Statement draft prompt | `statement-draft-prompt-v4` | same file | Statement analysis runs | Prompt text or input framing changes, for either speaker shape |
| Statement draft schema | `statement-draft-schema-v1` | same file | Statement analysis runs | The model output schema changes, for either speaker shape |
| Action draft task | `action-draft-v1` | `src/CivicLens.Application/Actions/ActionDraftTask.cs` | Action analysis runs | Task flow or output handling changes |
| Action draft prompt | `action-draft-prompt-v7`, retired: no request sends it, and its drafts stay current | same file | Action analysis runs | Never; the prompt text is deleted |
| Action issue prompt | `action-issue-prompt-v4` | same file | Action analysis runs | Prompt text or input framing changes |
| Action text prompt | `action-text-prompt-v10`, or `action-text-prompt-v11` for a bill with a definitions section when key terms are on; v10 stays current then | same file | Action analysis runs | Prompt text or input framing changes |
| Action draft schema | `action-draft-schema-v2`, retired with its prompt | same file | Action analysis runs | Never; the schema is not sent |
| Action issue schema | `action-issue-schema-v1` | same file | Action analysis runs | The model output schema changes |
| Action text schema | `action-text-schema-v2` | same file | Action analysis runs | The model output schema changes |
| Vote draft task | `vote-draft-v1` | `src/CivicLens.Application/Votes/VoteDraftTask.cs` | Vote analysis runs | Task flow or output handling changes |
| Vote draft prompt | `vote-draft-prompt-v7` | same file | Vote analysis runs | Prompt text or input framing changes |
| Vote draft schema | `vote-draft-schema-v2` | same file | Vote analysis runs | The model output schema changes |
| Vote member list identity | `vote-member-list-v1` | `src/CivicLens.Infrastructure/Votes/VoteMemberLists.cs` | The ID of a stored vote member list | The canonical text of the list changes |
| Vote fingerprint | `vote-fingerprint-v1` | `src/CivicLens.Application/Votes/VoteFingerprint.cs` | The run input hash of a draft that makes no call | The canonical text of the fingerprint changes |
| Sponsorship fingerprint | `action-fingerprint-v1` | `src/CivicLens.Application/Collection/Bills/ActionFingerprint.cs` | The fingerprint in each action revision | The canonical text of an entry changes |
| Relationship draft task | `relationship-draft-v1` | `src/CivicLens.Application/Relationships/RelationshipDraftTask.cs` | Relationship analysis runs | Task flow or output handling changes |
| Relationship draft prompt | `relationship-draft-prompt-v2` | same file | Relationship analysis runs | Prompt text or input framing changes |
| Relationship draft schema | `relationship-draft-schema-v1` | same file | Relationship analysis runs | The model output schema changes |
| Relationship fingerprint | `relationship-fingerprint-v1` | `src/CivicLens.Application/Relationships/RelationshipFingerprint.cs` | The last settled input of a pair | The canonical text of the fingerprint changes |
| Relationship pair key | `relationship-v1` | `src/CivicLens.Application/Relationships/RelationshipPair.cs` | The queue key and record ID of a relationship | The canonical text of the key changes |
| Brief draft task | `brief-draft-v1` | `src/CivicLens.Application/Briefs/BriefDraftTask.cs` | Brief analysis runs | Task flow or output handling changes |
| Brief draft prompt | `brief-draft-prompt-v2` | same file | Brief analysis runs | Prompt text or input framing changes |
| Brief draft schema | `brief-draft-schema-v1` | same file | Brief analysis runs | The model output schema changes |
| Brief check task | `brief-check-v1` | `src/CivicLens.Application/Briefs/BriefCheckTask.cs` | Brief analysis runs | Task flow or output handling changes |
| Brief check prompt | `brief-check-prompt-v2` | same file | Brief analysis runs | Prompt text or input framing changes |
| Brief check schema | `brief-check-schema-v1` | same file | Brief analysis runs | The model output schema changes |
| Brief fingerprint | `brief-fingerprint-v1` | `src/CivicLens.Application/Briefs/BriefFingerprint.cs` | The fingerprint in each brief revision | The canonical text of the fingerprint changes |
| Gate task | `statement-gate-v1` | `src/CivicLens.Application/Statements/StatementGateTask.cs` | Statement analysis runs | Task flow or output handling changes |
| Gate prompt | `statement-gate-prompt-v1` | same file | Statement analysis runs | Prompt text or input framing changes |
| Gate schema | `statement-gate-schema-v1` | same file | Statement analysis runs | The model output schema changes |

## Glossary

- **Job**: one durable collection task for one source and URL, in `collection_jobs`.
- **Attempt**: one collector run of a job. A retry makes a new attempt with a new ID.
- **Receipt**: the verified result that the collector returns for an attempt.
- **Handoff**: a saved receipt on disk, kept until its import is confirmed.
- **Capture**: the raw bytes of a response, stored once by SHA-256.
- **Observation**: the stored record of an attempt, with its outcome and response metadata.
- **Pacing key**: the origin or pacing group that limits how often jobs reach one host.
- **Extraction**: the normalized text of one capture under one extraction version and profile.
- **Comparison**: the stored diff of two compatible extractions of one source and URL.
- **Candidate**: one item that analysis may draft: an article, a bill version, or a changed comparison.
- **Gate**: a step that decides whether a candidate goes on to drafting.
- **Run**: one model call or bypass, stored insert-only with its versions and tokens.
- **Lease**: a time-limited claim on a queue entry, held by one token.
- **Fence**: a number that each claim increases, so a stale owner cannot write.
- **Checkpoint**: a fenced write that records the progress or the outcome of claimed work.
- **Settlement**: the final write of an attempt or a run, with its accounting.
- **Reservation**: the tokens or allowance held before a call and settled after it.
- **Draft**: the review record of one candidate, with its current revision and status.
- **Revision**: one immutable saved version of a draft.
- **Decision**: one immutable review action bound to one revision.
- **Review state version**: a counter that each revision and decision increases.
- **Release**: one numbered, immutable set of published records.
