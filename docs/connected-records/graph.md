# Phase 2. Follow published records

## Which questions need a graph?

For the first reader question, follow the approved statement link to the bill and vote.
Show the exact edition, motion and member cast. Limit the result to evidence available at the cutoff.
A shared issue or similar text can suggest a candidate. Neither establishes an approved relationship.

## Tool choice

Use bounded PostgreSQL reads through `public_api` views.
The [cast query](experiments/lateral-cast-query.sql) uses correlated `LATERAL` joins.
The [release audit](experiments/release-1470-audit.md) measured 13.7 ms on two bills and 115.1 ms cold on 20 votes.
Measure the actual reader query on a development copy before changing storage.

Only consider a projection through `ReleaseIngest` if that query exceeds its latency budget.
First verify identical eligibility, revisions and withdrawals. Keep review data private.
The [evidence guide](evidence-interface.md) covers which facts the views can supply.

## Which AI or statistical study comes next?

Use the [private comparison](evaluation.md#pilot-decision-and-feedback) to test retrieval and abstention.
The [full-corpus trial](experiments/setup-experiments-results.md#4-full-corpus-distractor-retrieval-check) already showed that a small bill set overstates retrieval quality.
Use the same evidence cutoff, five candidate slots and review budget for each method.

No graph engine, map interface or new statistical study is needed to test this path.
