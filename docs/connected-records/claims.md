# Phase 1. Claims and evidence

A quote can describe a bill, a vote or a result. Check each claim against the record that can answer it.
A bill can show what Congress proposed. A vote can show what a member did. Neither proves a later outcome.

## Proposed workflow and ownership

1. **Find the words.** Use the saved page and publication date. Mark the exact quote and identify its speaker.
   Separate office narration, another office's hosting and quoted third parties.
2. **Identify the question.** Use the [rubric](evaluation.md#pilot-labeling-rubric) to separate actions, numbers, outcomes, positions, commitments and ceremonial remarks.
3. **Check the records.** Find the edition and passage available on that date.
   Read the question, determine what a Yea did and check the official's recorded cast.
4. **Record the limit.** If any necessary evidence is missing, identify it. Keep the case in the results.
   Report a measured change separately from a claim about its cause.

## Proposed relational design

The [file pilot](../roadmap.md#accepted-decisions) uses frozen case IDs and exact evidence references.
It writes no operational claim, relationship or approval.
Holdout retrieval follows [label verification and owner approval](evaluation.md#compare-methods).

For later publication, use the existing [relationship model](pipeline.md#connection-model) and version checks.
A quote about both a provision and a vote needs a separate reference to each.
A correction or withdrawal must reach both links.

## How to add an issue

Keep the same rules across issues. Use definitions, examples and stable IDs in `config/issues.json`.
Do not exclude a provision because the bill's primary policy area differs from the issue.
Verify the speaker, passage, motion and cast against their sources.
The [cross-issue replay](experiments/issue-mapping.md) uses development examples. Keep those families out of the holdout.

## Evidence limits

| Claim | Evidence required |
|---|---|
| A member backed a provision | A direct decision on that provision and the member's cast. Passage of the full bill alone is insufficient. |
| A senator voted for a measure | A recorded cast in the Senate. A House roll call or unanimous consent cannot supply it. |
| A backlog fell during a term | One [consistent series](experiments/va-backlog.md), stated dates, prior trend, new cases and completions. Timing cannot establish cause. |
| A grant delivered a project | A [completion record](experiments/evidence-trials/results.md#3-from-a-charging-grant-to-an-operating-site) tied to the award and site. An obligation alone cannot prove delivery. |
