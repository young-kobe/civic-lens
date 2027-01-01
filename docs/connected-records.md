# Connected Records

Can a reader check what an official said, what Congress decided and how that official voted?
Start with one dated claim. Show the exact passage, the vote question and the original sources.
Explain what the vote can establish. Leave the conclusion to the reader.

## Current stage

**Phase 1 is private.** The [setup checks](connected-records/experiments/setup-experiments-results.md) are complete.
Release 1533 is frozen. The [retrieval baseline](architecture/statements.md#relationship-retrieval-baseline) runs on local files.
The [published links](architecture/statements.md#relationship-review) still require human review.

The next step is to verify the draft labels. Keep the frozen sample private and report its uncertainty.
Holdout retrieval requires final labels and the owner's explicit approval.
An inconclusive result is valid. It keeps the simpler method private.

## First assignment

1. **Review the sample.** Follow the [draw and rubric](connected-records/evaluation.md#study-design-for-a-solo-maintainer).
   The maintainer accepts or edits each draft. Record skipped cases, missing evidence and the edit rate.
   Check the speaker, host, date, exact bill edition, motion, effect and individual cast.
2. **Check consistency.** Verify citations and cutoffs. Have the maintainer resolve challenges to the labels.
   After at least seven days, label at least 20 shuffled cases again without seeing prior answers.
   Both agreement checks must reach 0.80 before scoring.
3. **Compare methods.** After the maintainer finalizes the labels, get the owner's approval for [holdout retrieval](connected-records/evaluation.md#compare-methods).
   Then [replay the pinned bundle](operations.md#relationship-retrieval-replay) with the same cutoff and five slots per case.
   Compare the lexical baseline, calibrated abstention and any proposed method. Keep misses and insufficient cases in the counts.
4. **Decide.** Report coverage, unsupported attributions, wrong speakers, abstentions, uncertainty and review time.
   Include the input and candidate digests, method and rubric versions, unresolved cases and missing evidence.
   Apply the [decision rules](connected-records/evaluation.md#pilot-decision-and-feedback) before proposing any public change.

Use the [development cases](connected-records/experiments/evidence-trials/cases.json) to check four different outcomes.

| Case | What the evidence permits |
|---|---|
| Immigration amendment | Connect the quoted claim to the specific motion. |
| Platform deadline | Show the whole-bill vote. It cannot establish a separate vote on one provision. |
| Projected safety | Reject attribution to the host official. Someone else spoke. |
| Victim experience | The Senate used unanimous consent. The House vote cannot supply a senator's cast. |

## Phases

| Phase | Finish condition |
|---|---|
| 0. [Evidence rules](connected-records/pipeline.md) throughout | Each link names its type, role, basis, limit and exact source versions. Corrections and withdrawals reach every surface. |
| 1. [Claims](connected-records/claims.md) and [evaluation](connected-records/evaluation.md) | Reproduce the private comparison and explain the result, gaps and review cost. Keep outcome claims separate from votes. |
| 2. [Data access](connected-records/graph.md) | Verify the cited path on published data. Measure the existing SQL before adding storage. |
| 3. [Reader test](connected-records/reader.md#decision-test) | Six new readers test a direct motion, a package or procedural vote and missing evidence. Revise and retest if two infer a provision position from the broader vote. |
| 4. [One issue route](connected-records/delivery.md#acceptance-trial) | Verify sources, accessibility, privacy, deep links, panel failures, withdrawals and rollback. Keep navigation and the answer usable without JavaScript. |

Use the existing Mosaic v2 site, `PublicApi` and `PublicWeb`.
See the [roadmap](roadmap.md#scope-limits) for the scope limits.
The [evidence guide](connected-records/evidence-interface.md) distinguishes existing facts from links that still need judgment.
