# Relationship pipeline

[Published relationships](../architecture/statements.md#relationship-review) and the [offline pilot](../architecture/statements.md#relationship-retrieval-baseline) have different inputs.
The worker pairs approved records. The pilot tests statement drafts against files.
Neither a retrieval score nor a shared topic proves a link.

## Four data planes

| Plane | Responsibility | Check |
|---|---|---|
| 1. Official facts | Keep the question, vote, cast, bill edition and passage method. | Code verifies identifiers and citations. |
| 2. Judged links | Connect a quote to a passage or decision. | The maintainer checks speaker, meaning, role and cutoff. |
| 3. Counts | Calculate release totals and comparable base rates. | Name the group, period, denominator and coverage limits. |
| 4. Public reads | Serve eligible records and source links from the same release. | Enforce corrections and withdrawals across pages and search. |

A reference identifies the record kind, ID, exact revision, relevant span or cell and evidence cutoff.
The planes reuse these facts. They do not require separate services.

## Connection model

[Relationship revisions](../architecture/statements.md#relationship-drafting) bind a statement to an action or vote.
When one quote needs both, use two links with the same quote span.
Keep the exact endpoint revisions, target passage, role, match basis and speaker origin.
The current private fields are optional. Require the applicable evidence before presenting a new link.

The pilot records the method, cutoff and candidate digest in a [file report](../operations.md#relationship-retrieval-replay).
It creates no operational revision. Keep the existing run fields for later review under D-34.
A rejection for insufficient evidence can reopen on changed inputs. Future review must also check for a changed cutoff.
Other rejections remain closed. Do not change public contracts during the pilot.

## Rules for every connection

- Name who spoke, who hosted the statement and who voted. An office narrative cannot establish a personal position.
- Identify the exact motion. Explain what a Yea did, especially when it blocked or delayed a proposal.
- Show a direct amendment vote ahead of a package vote. Never treat passage as a separate vote on one provision.
- Use the bill edition available at the cutoff. Identify full text replacements. Keep later events separate.
- Name missing evidence. Unanimous consent gives no individual vote. Keep private candidates out of every public response.
- Apply one rule across officials and issues. Disclose selection, coverage and the balance by chamber, party and topic.
- Distinguish a measured change, a speaker's claim of cause and an independent evaluation. Never infer cause from timing.
- Check withdrawal on every surface. Test rollback and cache removal in the [route trial](delivery.md#acceptance-trial).

## Rules for patterns

The first path needs no new statistical pattern. Keep these limits for any later comparison.

- Publish the base rate, stage, source coverage and underlying records. Use one series and disclose sensitivity to dates.
- For a term or signature date, include 12 months of prior trend. Show inflows and completions beside backlog counts.
- Compare groups against a baseline that preserves party, chamber, committee and activity. Test every single-record omission.
- Pre-register test families and control false discoveries. Require 10 events and 20 items at risk for time estimates.
- Replicate recurring patterns in a later window. Compare single-window anomalies with a trailing baseline and label their limits.

## Evaluation

Count every frozen case, including failures and misses. Only a predeclared exclusion can remove a case.
Coverage counts answerable cases with all required evidence in the first five distinct candidates.
Divide unsupported attributions by positive attributions for the error rate and by all cases for risk.
Report both with review time. The [study design](evaluation.md#study-design-for-a-solo-maintainer) owns sampling, labels and thresholds.

## Before the pilot opens its holdout

All nine [setup checks](experiments/setup-experiments-results.md) are complete.
The remaining work starts with [maintainer verification](../connected-records.md#first-assignment).
