# Roadmap

**What did this official say, what did Congress decide and how did the official vote?**

## Work queue

### Active initiative: Connected Records

1. **Now, verify the private sample.** Keep the frozen draw. The maintainer reviews each proposal and repeats a blind subset.
   Report the actual mix of answerable and insufficient cases. Do not expand the sample to improve a result.
2. **Test the links.** After [approval](connected-records/evaluation.md#compare-methods), compare methods against the [lexical baseline](architecture/statements.md#relationship-retrieval-baseline).
   Count mistakes, missed evidence and review time. Keep an inconclusive result private.
3. **Test understanding.** Six readers try the [three cases](connected-records/reader.md#decision-test).
   Check whether they can distinguish a direct vote, a broader decision and missing evidence.
4. **Deliver one path.** On one issue page, connect the quote, bill passage, vote and sources.
   Finish when the [route checks](connected-records/delivery.md#acceptance-trial) pass, including withdrawal and rollback.

The [plan](connected-records.md) gives the evidence required at each step.
Fix service outages, data loss and citation errors whenever they occur. Use the [runbook](operations.md#production-runbook).

## Scope limits

Keep current records, review, search, corrections, backups and recovery working.
Remove obsolete experiments and unused code when their last caller is gone.
Do not remove evidence, verification tools or recovery files to meet a size target.

New sources, official rankings, district comparisons, additional AI models, MCP, a hosting move and a new frontend fall outside this release.
Reopen work only when a reader test, evidence gap or measured operating problem requires it.

## Accepted decisions

| Topic | Rule |
|---|---|
| Pilot (D-18, D-23, D-26, D-30 to D-32, D-35, D-37, D-38) | Follow the [study design](connected-records/evaluation.md#study-design-for-a-solo-maintainer) and [decision thresholds](connected-records/evaluation.md#pilot-decision-and-feedback). Only the maintainer can finalize labels. Holdout retrieval needs separate owner approval. |
| Replay (D-22, D-27, D-33) | Keep the frozen snapshot, labels and [reports](operations.md#relationship-retrieval-replay) in private files. No pilot database or review panel. |
| Review (D-19 to D-21, D-34) | Preserve [revision bindings](connected-records/pipeline.md#connection-model) and the run context. Keep human approval for links. |
| Delivery (D-24, D-28) | Use the existing site. Derive vote effects from the stored kind. A package vote cannot prove a position on one provision. |

## Pending decisions

No new architecture decision blocks label review. Review any change to public wording, contracts or storage before implementation.
