# Roadmap

**What happened on this issue, who acted and what changed?**

Start with a topic. Readers can also look up an official or enter a ZIP code.

## Work queue

### Immediate reviews

1. **Interface and usability.** Use Impeccable to audit Home, search, issues, officials, records and source links.
   Apply Nielsen's ten usability heuristics. Explain how hierarchy, cognitive load, feedback and consistency affect each task.
   Check keyboard use, both themes, loading and error states. Resize through breakpoints and measure layout shifts.
   Fix the largest distractions and jumps. Repeat the same tasks to verify each fix.
2. **Code quality.** Use Aye and Ponytail to check public reads, responsive styles, browser state, publication and retention.
   Trace callers and failure paths. Remove dead work, measure costly reads and protect evidence and recovery with focused tests.
   Each substantive fix needs independent review and green CI.

### Active initiative: Connected Records

1. **Verify the private sample.** The maintainer reviews the 72 drafts and repeats a blind subset.
   Keep the frozen draw. Report gaps and uncertainty.
2. **Test the links.** After [approval](connected-records/evaluation.md#compare-methods), compare methods against the [lexical baseline](architecture/statements.md#relationship-retrieval-baseline).
   Count mistakes, missed evidence and review time. Keep an inconclusive result private.
3. **Test a timeline.** Six readers try [three cases](connected-records/reader.md#decision-test).
   Can they tell what a vote decided and what remains unknown?
4. **Ship one issue timeline.** Connect a quote to the bill passage, motion, vote and sources.
   Show enactment and implementation only with evidence for each. Pass the [route checks](connected-records/delivery.md#acceptance-trial).

See the [evidence plan](connected-records.md). Use the [runbook](operations.md#production-runbook) for outages, data loss and citation errors.

## Scope limits

Keep records, review, verification, corrections and recovery working. Keep maps on vote pages.
Compare Congresses only across equivalent periods and decisions. Party control alone cannot predict results.

New sources, official rankings, district comparisons, additional AI models, MCP, a hosting move and a new frontend fall outside this release.
Reopen work only when a reader test, evidence gap or measured operating problem requires it.

## Accepted decisions

| Topic | Rule |
|---|---|
| Pilot (D-18, D-23, D-26, D-30 to D-32, D-35, D-37, D-38) | Follow the [study design](connected-records/evaluation.md#study-design-for-a-solo-maintainer) and [decision thresholds](connected-records/evaluation.md#pilot-decision-and-feedback). Only the maintainer can finalize labels. Holdout retrieval needs separate owner approval. |
| Replay (D-22, D-27, D-33) | Keep the frozen snapshot, labels and [reports](operations.md#relationship-retrieval-replay) in private files. No pilot database or review panel. |
| Review (D-19 to D-21, D-34) | Preserve [revision bindings](connected-records/pipeline.md#connection-model) and the run context. Keep human approval for links. |
| Delivery (D-24, D-28) | Use the existing site. Derive vote effects from the stored kind. A package vote cannot prove a position on one provision. |
