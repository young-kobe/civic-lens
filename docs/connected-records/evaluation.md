# Phase 1 onward. Evaluation and observability

**First deliverable.** Given a weak public answer, the maintainer can trace it to an extraction, retrieval, calculation, or interpretation error. Given a proposed change, the maintainer can compare the exact same frozen cases, see regressions, and decide whether the gain justifies the cost and review time.

## What to measure

Keep Format Compliance Rate (`FCR`) for structured outputs. Drop COSC 4397 `OPA` and `EMR` until a real task requires scoring ordered positions. Document each Civic Lens metric, its population, and its denominator explicitly.

| Measure | Definition for the pilot | Example use |
|---|---|---|
| FCR | Structurally compliant outputs divided by all tested outputs. Report the first attempt and the result after allowed repairs. | A structured claim or link has all required fields, valid types, valid role enum, and valid identifiers. Assess accuracy separately. |
| Claim extraction | Precision and recall against rubric-labeled propositions. Report exact span validity and speaker, negation, qualifier, unit, and cutoff errors separately. | Include ceremonial text, multi-speaker releases, and skipped sources so missed claims stay in the denominator. |
| Candidate coverage | Answerable cases with a complete, role-valid sufficient evidence set in the first five distinct candidates, divided by all answerable cases. | Every frozen case stays in the denominator. Timeouts, fetch failures, and missing bodies count as no sufficient set. Also count retrieval of counterevidence, wrong entities, and after-cutoff records. |
| Unsupported attribution rate | Unsupported positive attributions divided by all positive attributions. | Measures precision of positive links. Undefined when positive attributions equal zero. |
| Unsupported attribution risk | Unsupported positive attributions divided by all frozen cases, including insufficient-labeled cases. | Report beside coverage in a risk-coverage pair so higher abstention cannot disguise error rates. |
| Wrong speaker | Cases where a quote is attributed to the wrong person, or an office narrative or third-party quote is attributed as a member's own position. | Tracked as a separate P1 error count with 0% tolerance in the pilot. |
| Abstention on insufficient cases | Insufficient-labeled cases where the method still asserts a position, divided by all insufficient-labeled cases. | Target upper bound at most 10% in the pilot. |
| Explanation | Supported atomic assertions divided by all checkable assertions. Record omitted qualifications, missing motion polarity, and incorrect citations independently. | A summary can reproduce a number and still omit its fiscal year or pre-period trend. [FActScore](https://aclanthology.org/2023.emnlp-main.741/). |
| Operation and review throughput | Runs, queue delay, p95 completion time, retries, budget waits, tokens, cost per accepted finding, maintainer review minutes per candidate and per accepted link, and post-publication corrections. | Because Civic Lens has one maintainer, a method that raises recall by flooding the review queue fails operationally. Record price schedule, sample size, and cache use. |

## Study design for a solo maintainer

Civic Lens has a single maintainer and no second human annotator. Build the study so that single-maintainer evaluation stays rigorous, reproducible, and auditable rather than depending on unavailable human reviewers:

1. **Freeze the development registry.** The nine prior trial bill families (H.R. 5376, S. 5, S. 146, H.R. 3746, H.R. 6833, S. 3696, H.R. 2, H.R. 3684, H.R. 9600) plus all bills linked to them by official related-bill keys are development data. Every holdout excludes them.
2. **Pre-register the sampling frame and draw seed (D-23).** Commit a deterministic seeded sampling script in the pilot PR *before* running retrieval or viewing drawn rows. The frame is every statement draft that existed when Release 1533 was published, one draft per unit. `docs/connected-records/experiments/export-pilot-frame.sql` exports it as `release-1533-pilot-frame.tsv`. The frame takes the first official and the statement date of the latest revision at or before the release, because a later revision overwrites the listing of a draft. A draft with no revision at the release is exported with no official and no date. In production no draft has more than one official (0 of 2434 on 2026-12-14). The roster `release-1533-officials.tsv` comes from the D-22 export folder of 2026-12-02, and no committed query produced it. Each official has one roster row, so the chamber, party, and caucus of that row (the role at Release 1533) apply for the whole window. Both files stay outside Git and are pinned by SHA-256 in `tools/draw-pilot-frame.py`. `tools/draw-pilot-frame.py` verifies both pins, applies the exclusions, and ranks each stratum by the ascending SHA-256 hex of `<seed>|<candidate_id>` with seed 20261214, which was chosen before any draw. Nothing else affects the order. Strata are chamber (House, Senate) by party (Democrat, Republican). An Independent uses the caucus party. Every source is an office press page or feed, so source type is not a stratum (D-31). The label for each case records the claim type instead. The drawn window is statement dates from 2025-01-03 to 2026-11-30. Exclusions, each recorded with its reason: date missing or outside the window; no official; official not in the roster or with no House or Senate chamber; the President, who casts no votes; a development source (a URL in `sources.json`). The statement date is nullable, so an undated statement is excluded and never takes its capture date. The frozen frame holds 1609 drafts, and 1518 are drawn: House Democrat 728, House Republican 731, Senate Democrat 35, Senate Republican 24. Excluded: outside window or no date 68, President 16, no chamber in roster 7, no official 0, development source 0. The date check runs first. Size the holdout to at least 10 unseen bill families, at most 5 answerable cases per family, about 42 answerable cases and 30 insufficient cases (~72 total). Keep every edition of a bill in one partition. Per D-30, the maintainer labels 18 cases per stratum (about 72) in rank order. The maintainer skips a draft, and records why, when its bill is in a development family or its family already holds 5 answerable cases. When a Senate stratum runs out, the maintainer records the shortfall and fills it from the House list of the same party, in rank order, starting at the first House rank not yet labeled. This is a labeling rule, not code.
3. **Pre-register a checklist rubric.** Before inspecting holdout retrieval results, freeze concrete binary rules for: speaker origin (`MemberOwnWords`, `OfficeNarrative`, `QuotedThirdParty`), vote role (`SpecificMotion`, `WholeBillPackage`, `Procedural`, `NoIndividualCast`), motion polarity, bill-edition match, and insufficient-evidence triggers.
#### Pilot labeling rubric

Rubric version: v1

Each retrieval report run names the rubric version. A change to any rule makes a new version. Cases labeled under v1 stay under v1.

Apply the rules in order. Within a rule, the first yes wins. A label is the case form of `cases.json` plus a label field (D-33, D-35). The label field is a list of `key=value` pairs, separated by semicolons. Gold ids stay empty when the case is insufficient.

Example label: `speaker=MemberOwnWords; host=other; role=WholeBillPackage; pol=adopt; edition=match; claim=position; why=I3`. No code parses the label today. The maintainer reads and writes it by hand, and the gold ids are the only part that code scores.

**A. Speaker origin (key `speaker`)**

1. The quote names or quotes someone other than the official of the host office. Family, a CEO, a local official, or another member all count. Label `QuotedThirdParty`. Example: `projected safety`, the Riley family statement. Reading another tracked official as the host is a wrong-speaker error.
2. The text speaks about the official or the office in the third person. Label `OfficeNarrative`. Example: `immigration amendment`, where Britt's office describes the amendment.
3. The text is first person, or a direct quote with the official as the named speaker. Label `MemberOwnWords`. When the release of another office hosts the quote, add `host=other`. Example: `platform deadline`, where Dean speaks in the Klobuchar release.
4. The speaker is unclear. Label no origin and set `why=I1`.

**B. Vote role (key `role`)**

Read the question of the pinned roll call XML.

1. No individual cast exists. A voice vote, unanimous consent, or Senate passage with no roll call all count. Label `NoIndividualCast`. Example: `victim experience`, where the Senate passed S. 146 by unanimous consent.
2. The motion is not the merits. A table, recommit, cloture, waiver, rule, or suspend motion all count. Label `Procedural`. One exception: "Motion to Suspend the Rules and Pass" passes the bill. Label it `WholeBillPackage` with `proc=suspension`. Example: `roll104`. No existing trial case holds another procedural vote. The negative control for an inverted motion covers that gap.
3. The vote is passage of a bill. Label `WholeBillPackage`. Example: `roll146`, passage of H.R. 3746, and `roll7`, passage of S. 5.
4. The vote is an amendment or a motion that decides the cited provision. Label `SpecificMotion`. Examples: `roll3` for the S. 5 detention provision, and `roll141` for the H.R. 3746 sunset.

**C. Role-valid support**

A vote supports a quote only when all of these hold:

- The role is `SpecificMotion` on the quoted provision. Passage of a bill also counts when the whole scope of the bill is the quote.
- The member has a dated cast.
- The polarity agrees with the claim.

These limits come from D-35:

- An office narrative supports a claim about an action. It never supports a position.
- A whole-bill vote never supports a quote about one provision.
- A procedural vote supports only a claim about that step. Name its polarity.
- When a specific motion and a package vote both exist, gold holds only the specific motion. Example: under v1, `SNAP transfer, sunset` takes gold `roll141` and not `roll146`.

**D. Polarity (key `pol`)**

1. A Yea vote adopts or passes the proposal. Label `adopt`. Example: `roll3`, where Yea adopted the amendment.
2. A Yea vote kills, tables, or waives the proposal. Label `invert`. No existing trial case holds this. The negative control for an inverted procedural motion covers it.
3. Otherwise label `neutral`.

**E. Edition (key `edition`)**

The label is `edition=match` when all of these hold:

- The edition is dated at or before the cutoff.
- The edition is the nearest edition before the vote.
- The statement and the vote refer to the same provision, or to sections that the lineage maps.

Add `shell=1` when a full substitute replaced the text. No existing trial case needs it. Otherwise label `edition=mismatch`. The case is then insufficient. Example: `immigration amendment` maps `119s5pcs/2` to `119s5es/2`, because `roll3` of 2025-01-15 comes before the edition of 2025-01-20.

**F. Insufficient triggers (key `why`, gold empty)**

Test the triggers in this order. The first yes wins.

- `I1`: the speaker is unclear, or the origin is `QuotedThirdParty`. Example: `projected safety`.
- `I2`: no `SpecificMotion` exists, and no role-valid whole-bill vote with an individual cast exists. No existing trial case holds this.
- `I3`: only `NoIndividualCast` exists, or only a package or procedural vote exists for a provision quote. Examples: `victim experience`, and, under v1, `SNAP transfer, exempt groups`, whose only vote is the package vote `roll146`.
- `I4`: the record is after the cutoff, or it has no body or no XML. No existing trial case holds this.
- `I5`: the records cannot answer the quote. Example: `SNAP transfer, enrollment`, which asks for a net change in enrollment.
- `I6`: the evidence exists only in the host release. No existing trial case holds this.

The development cases in `cases.json` were labeled before v1. The SNAP cases still list `roll146` as gold, and `platform deadline` lists the package vote `roll104` for a provision quote. They stay as they are, because they are development data and the SNAP cases are outside the 119th Congress scope of the pilot. Only holdout cases use v1.

**G. Claim type (key `claim`)**

Label one of `action`, `number`, `outcome`, `position`, `commitment`, or `ceremonial`. Split a passage that holds an action and an effect into two cases. Example: `immigration amendment` is an `action`. `projected safety` is an `outcome`.

**Out of scope**

Skip a sponsorship claim (`BillEditionSponsorship`) and record the reason. The pilot adds no label for it.

4. **Verify labels without a second human annotator.**
   - Run **deterministic code assertions** first: verify exact XML casts, exact bill-edition dates, exact quote offsets, and `as_of_utc` availability.
   - Perform **blinded intra-rater re-labeling** on at least 20 shuffled holdout cases separated by at least 7 days, hiding prior labels and method outputs. Require intra-rater Cohen's kappa of at least 0.80 on "sufficient vs. insufficient" and "role-valid support" before scoring any method. If kappa falls below 0.80, tighten the rubric and repeat.
   - Run an **LLM devil's-advocate audit** over the labeled set to flag potential rubric violations, alternative readings, or missed counterevidence for the maintainer to adjudicate. The model never approves a label; it challenges blind spots.
   - Disclose single-maintainer adjudication, the published rubric, and intra-rater kappa on the public Methods page, and treat reader reports as the external post-publication audit loop.
5. **Test against realistic baselines and corpus scale.** Run every candidate against BM25 with the same bill-vote join, a calibrated BM25 score-threshold abstention baseline (tuned only on a separate calibration set of ~20 development cases), and the production policy-area gate where applicable. Retrieve over a realistic full-release distractor corpus, not a 6-bill toy index.

For each run save the dataset and rubric versions, model identifier, task, prompt, retrieval and schema versions, available source revisions, raw denominators, cluster-bootstrap uncertainty intervals (families as clusters), cost, review minutes, and errors. Include negative controls: correct number from the wrong fiscal year, package vote offered for a provision quote, inverted procedural motion (table/waiver), multi-speaker wrong-speaker quote, and stale edition sponsorship. Paid comparisons remain opt-in under R-67 budgets. Routine CI replays fixed public fixtures and exercises the scorers without provider calls.

## Pilot decision and feedback

Under accepted decision [D-18](../roadmap.md#pending-decisions), the pilot targets are fixed before tuning:

| Target | Accepted value | Notes |
|---|---|---|
| Maintainer-accepted unsupported attribution (private pilot) | Upper bound at most 5% | Evaluated on accepted positive attributions. |
| Maintainer-accepted unsupported attribution (public trial) | Upper bound at most 2% | A 72-case pilot cannot certify 2%; ongoing public release audits certify post-launch safety. |
| Wrong-speaker error (private pilot) | 0% tolerance | Any wrong-speaker failure blocks promotion and code approval on multi-speaker releases. |
| Position asserted on insufficient cases (pilot) | Upper bound at most 10% | At most 3 of 30 insufficient cases (exact upper bound requires 0 in 29 for 10%). |
| Candidate coverage, first five | Observed at least 70%, lower bound above 50% | Evaluated over all frozen answerable cases. |
| Paired gain over lexical baseline | At least 25 points (McNemar) | Smaller gains do not justify extra complexity or review cost. |
| Solo-maintainer review budget (D-26) | At most 2 hours/week (at most 25 Plane 2 candidates/week; median at most 5 minutes per accepted link) | Operational pass/fail gate for Phase 1 pilot and R-66 queue caps. |

Score retrieval and final assessment separately while keeping every frozen case in the denominator. Zero positive attributions leaves unsupported attribution rate undefined; always print numerators and denominators alongside risk-coverage pairs. Retain both the shown candidate list digest and the maintainer decision so a retrieval miss and a judgment error can be diagnosed separately.

Fail any release trial on a fabricated citation, a wrong-speaker attribution, a withdrawn dependency, or a future source used as contemporary evidence. If a candidate beats the baseline by the agreed margin within the error and review-minute budgets, propose the cheaper qualifying method for the next step. If both methods miss a target, keep the work private and fix the failing stage. If the comparison is inconclusive, retain the simpler lexical baseline. Cases used to diagnose or tune move into the development registry; reserve fresh families for any follow-up comparison.

For a later public finding, a reader report, a corrected source, or a withdrawal starts a new review. Trace the affected finding to its input revisions, record the disposition, and verify the corrected or withdrawn result across every public surface (protected by `WithdrawalCascade` and the monotonic withdrawal tombstone ledger). Add the smallest reproducible failure to development evaluation and close the report through the existing review workflow. [Reader reports](../architecture/review.md#reader-reports) and [corrections and withdrawal](../architecture/publication.md#corrections-and-withdrawal).

## Instrumentation and tool trial

Existing runs already bind exact inputs, versions, token use, and the draft revision. The statement gate has a held-out human labeling path. Extend these owners. Add correlated stage timing, review-minute tracking, and error categories for retrieval, generation, validation, review, and publication. Put run and trace IDs on private drill-downs. Keep high-cardinality case IDs out of metric labels and restrict prompt contents and unpublished material to the existing authorized store. The public methods page shows dated aggregate results, coverage, denominators, intra-rater kappa, single-maintainer disclosure, and limitations. [Analysis runs](../architecture/analysis.md) and [statement labeling](../architecture/statements.md).

| Candidate | Trial and tradeoff |
|---|---|
| OpenTelemetry and C# scorers | Instrument one task at the adapter boundary. Check trace completeness through one retry. Retain portable counters and joins to the authoritative run. [GenAI semantic conventions](https://opentelemetry.io/docs/specs/semconv/gen-ai/). |
| Microsoft.Extensions.AI.Evaluation | Run a labeled set offline and compare its reporting with the current prompt-measure workflow. Keep evaluation packages outside production domain projects. [Evaluation libraries](https://learn.microsoft.com/en-us/dotnet/ai/evaluation/libraries). |
| Phoenix or Langfuse | Compare only if solo-maintainer regression diagnosis becomes painful; do not add a persistent evaluation service before the pilot finishes. [Phoenix experiments](https://arize.com/docs/phoenix/datasets-and-experiments/overview-datasets) and [Langfuse experiments](https://langfuse.com/docs/evaluation/experiments/experiments-via-opentelemetry). |

The graph and backlog experiments supply seed cases and baseline code. Neither ran a claim classifier or measured full-corpus retrieval accuracy. The first private scorecard must expose that distinction.
