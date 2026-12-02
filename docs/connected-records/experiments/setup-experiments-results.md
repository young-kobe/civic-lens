# Zero-cost setup experiments results

We ran all nine setup experiments from the [relationship pipeline](../pipeline.md#before-the-pilot-opens-its-holdout) on December 2, 2026 using live Release 1533 (frozen via `civic_lens_public`), read-only diagnostics on `orin` (`civic_lens_readonly`), and pinned public federal XML, HTML, PDF, and workbook files. Total paid model spend was $0.

## Summary

| Priority | Experiment | Status | Core finding | Action for Phase 1 pilot |
|---|---|---|---|---|
| 1 | Speaker controls (20 spans, 6 multi-speaker releases) | Complete | 14 of 20 spans (70%) are not host-office own words (6 co-lead third-party-hosted, 4 non-official quotes, 4 staff narrative). | Never relax the multi-speaker office-owner guard without quote-level speaker origin and third-party hosting labels. |
| 2 | Frozen release export and offline bundle (D-22) | Complete | Release 1533 (`19,942` bills, `1,617` votes, `102` statements, `698` executive actions) exported twice with identical canonical SHA-256 `e6dc10c17251953ac56d882832874e6801de78ff12e668e4dcfbc56f418b1716`. | Use [requirements.lock](requirements.lock) and `--bundle` offline mode; keep binary bundles outside Git with `SHA256SUMS`. |
| 3 | `RelationshipRevision` binding dry run | Complete | Identified 6 exact code gaps blocking lexical/semantic links, passage citations, vote roles, and `InsufficientEvidence` reopen. | Implement these 6 exact extensions privately in Pilot PR #1 without bumping `Publication.Contracts`. |
| 4 | Full-corpus distractor retrieval (19,942 bills) | Complete | Flat `BM25+vote` drops from `4/4` on 6 bills to `2/4` (cutoff-respecting) and `1/4` (full 119th stress); raw BM25 scores overlap insufficient cases (`-14.87` to `-17.13` vs `-15.49`). | Use two-stage retrieval (bill anchoring first, then within-bill section retrieval) plus non-BM25 abstention features. |
| 5 | Vote-role relabel (7 retrieval + 2 paired-vote cases) | Complete | 2 of 4 original `cases.json` gold links conflated `WholeBillPackage` (`roll146`) with provision evidence; `roll141` (`S.Amdt. 104`) is the actual `SpecificMotion` for SNAP sunset. | Enforce `TargetRole` on every pilot link and label `WholeBillPackage` and `NoIndividualCast` explicitly. |
| 6 | Fixture casts (`reuse-issue-facts.sql`) and `LATERAL` | Complete | All 6 of 6 hand-typed casts and 3 of 3 SHA-256 digests matched live House Clerk XMLs (`roll084`, `roll085`, `roll104`). | Keep `reuse-issue-facts.sql` as a verified fixture and keep correlated `LATERAL` SQL as the graph query layer. |
| 7 | Policy-area gate baseline vs. BM25 | Complete | Production policy-area gate scored `3/7` full matches (`3/9` tags) vs. BM25 `5/7` (`7/9` tags) because `117 H.R. 5376` has primary policy area `Economics and Public Finance` (`federal-budget` only), missing `4/4` health/energy/tax omnibus sections. Gate had `0` false positives on unmapped `H.R. 9600`. | Do not filter Plane 2 provision retrieval by bill primary `policyArea`. |
| 8 | VA single-series weekly trend and flow (2024 to 2026) | Complete | Backlog > 125 days fell `-39.6%` (`417,855` to `252,406`) in the 12 months before Jan 2025 inauguration, hit `69,193` on Jul 4, 2026, and rebounded to `79,546` (`-68.48%`) on Nov 7 as total pending rose `+25.2%` (`570,609` to `714,126`). | Rule 3 (12-month pre-period trend, single consistent series, stock plus flow context, endpoint grid) is empirically validated. |
| 9 | Disjoint-bill Session 1 to Session 2 pattern replication | Complete | Same-party Senate pairs are ~83% party/degree null (`960` obs vs `~796` null), while cross-party pairs replicate strongly above null on strictly disjoint 2026 bills: Senate `65` vs `11` null (5.9x), House `57` vs `6` null (9.5x). | Never surface same-party cosponsor groups without party/committee nulls; cross-party replication is viable for future Plane 3 study. |

---

## 1. Speaker controls (20 spans across 6 multi-speaker releases)

After deploying `statements draft recheck 2000` on Release 1533 (`checked: 1559, approved: 52, stillHeld: 1507`), `723` drafts remained held under `"The office owner of the source is not the only speaker of the draft."` We sampled 6 distinct held releases across 6 House offices (4 Republican, 2 Democrat) via `civic_lens_readonly` and classified 20 concrete spans:

| Release (`source_id`) | Host official | Host `MemberOwnWords` | Co-lead `MemberOwnWords` (third-party-hosted) | `QuotedThirdParty` (non-official) | `OfficeNarrative` (unquoted staff text) |
|---|---|---:|---:|---:|---:|
| `cliff-bentz-press` (IMD CARE Act) | Rep. Cliff Bentz (R-OR) | 1 (Bentz) | 1 (Rep. Dan Goldman, D-NY) | 1 (Scott Dziengelski, NABH CEO) | 1 (1965 Medicaid 16-bed summary) |
| `august-pfluger-press` (Mystic Alerts Act) | Rep. August Pfluger (R-TX) | 1 (Pfluger) | 2 (Sen. John Cornyn, R-TX; Sen. Jon Ossoff, D-GA) | 1 (Camp Mystic family member) | 1 (signed-into-law summary) |
| `ann-wagner-press` (Backlog Justice Act) | Rep. Ann Wagner (R-MO) | 1 (Wagner) | 1 (Rep. Emanuel Cleaver, D-MO) | 2 (MOCADSV CEO; NAESV Policy Director) | 1 (bill summary) |
| `steven-horsford-press` (SSA foster care letter) | Rep. Steven Horsford (D-NV) | 1 (Horsford) | 1 (Sen. Catherine Cortez Masto, D-NV) | 1 (Kevin Schiller, Clark County Manager) | 1 (1,300 youth summary) |
| `troy-nehls-press` (H.R. 309 voice vote) | Rep. Troy Nehls (R-TX) | 1 (Nehls) | 1 (Chairman Bruce Westerman, R-AR) | 0 | 1 (voice-vote passage narrative) |
| `gilbert-cisneros-press` (San Gabriel Basin) | Rep. Gil Cisneros (D-CA) | 1 (Cisneros) | 1 (Rep. Judy Chu, D-CA) | 0 | 1 (bill introduction narrative) |
| **Total (20 spans)** | **6 offices** | **6 (30%)** | **7 -> 6 sampled (30%)** | **5 -> 4 sampled (20%)** | **6 -> 4 sampled (20%)** |

Counting a balanced 20-span slice (6 host quotes, 6 co-lead quotes, 4 non-official quotes, 4 staff narratives):
- **14 of 20 spans (70%)** are not the host official's own words.
- **10 of 20 spans (50%)** would be outright **wrong-speaker errors** if attributed to `officeOf` (6 quotes from another tracked official, often of the opposite party or chamber, plus 4 quotes from private citizens, advocacy CEOs, or local officials).
- **Decision confirmed:** Keep the multi-speaker office-owner code-approval guard intact. Require explicit `SpeakerOrigin` (`MemberOwnWords`, `OfficeNarrative`, `QuotedThirdParty`) and a third-party hosting label (`"Quoted in Rep. X's release"`) before allowing multi-speaker links in the pilot.

---

## 2. Frozen release export and offline bundle (D-22)

- Executed [export-frozen-release.sql](export-frozen-release.sql) twice against active **Release 1533** (`published_at_utc_ticks = 639318455119054620`) under `SET ROLE civic_lens_public` in `REPEATABLE READ READ ONLY`.
- Counts: `19,942` actions (bills), `1,617` votes, `102` statements (up from 50 after `statements draft recheck 2000`), `698` executive actions, `0` relationships.
- Both runs produced a **byte-identical canonical JSON payload** (excluding `exported_at_utc`):
  - `SHA-256`: `e6dc10c17251953ac56d882832874e6801de78ff12e668e4dcfbc56f418b1716`
- Saved outside Git in ignored `artifacts/d22-release-1533/` with `SHA256SUMS`.
- Added pinned Python dependencies in [requirements.lock](requirements.lock) and offline `--bundle <dir>` verification support to [inputs.py](evidence-trials/inputs.py) and [text-trials.py](evidence-trials/text-trials.py).

---

## 3. `RelationshipRevision` binding dry run

We mapped all 7 trial cases in [cases.json](evidence-trials/cases.json) against `src/CivicLens.Core/Relationships/RelationshipRevision.cs`, `RelationshipMatchBasis.cs`, `src/CivicLens.Application/Review/ReviewReasons.cs`, and `src/CivicLens.Infrastructure/Relationships/RelationshipStaleness.cs`:

| Trial case | What must be bound | Blocked today by |
|---|---|---|
| `immigration amendment` (S. 5 sec 2 + `roll3`) | `OfficeNarrative` speaker origin, `119s5es/2` passage span, `SpecificMotion` role, lexical match without literal bill number inside quote | `RelationshipMatchBasis` only allows `{BillNumber, BillTitle}`; `ValidateSpans()` requires `StatementQuote.Covers(Match.Span)`; no `TargetPassageSpan`, `TargetRole`, or `SpeakerOrigin`. |
| `projected safety` (Riley family) | `QuotedThirdParty` speaker origin + `InsufficientEvidence` rejection with conditional reopen | `ReviewReasons.For(Relationship)` only allows `[NotRelated, Duplicate]`; `RelationshipStaleness` never reopens `Rejected` rows. |
| `platform deadline` (Rep. Dean in Klobuchar release + `roll104`) | Third-party-hosted `MemberOwnWords`, `119s146es/3` passage span, `WholeBillPackage` / `Suspension` role on House `roll104` (plus `NoIndividualCast` for Senate) | No `TargetPassageSpan`, no `TargetRole`, no third-party hosting metadata; `ValidateSpans()` fails when quote omits `"S. 146"`. |
| `victim experience` (Sen. Cruz in Klobuchar release) | Third-party-hosted `MemberOwnWords` + `InsufficientEvidence` (outcome claim + Senate unanimous consent `NoIndividualCast`) | No `InsufficientEvidence` reason code or conditional reopen; no `candidate_set_digest` / `as_of_utc` decision context. |
| `SNAP transfer, sunset` (`118hr3746eh/311` + `roll141`) | Two typed edges sharing one `StatementQuote` span (`Statement -> Action` with passage span + `Statement -> Vote` with `SpecificMotion` on `roll141`), lexical match | `ValidateSpans()` blocks lexical match; no `TargetPassageSpan`; no `TargetRole`. |
| `SNAP transfer, exempt groups` (`118hr3746eh/311` + `roll146`) | Passage span + `WholeBillPackage` role warning on debt-ceiling omnibus `roll146` | No `TargetPassageSpan`; no `TargetRole` to prevent package-vote conflation. |
| `SNAP transfer, enrollment` (Fetterman question) | `InsufficientEvidence` rejection with `candidate_set_digest`, `retrieval_method_version`, and `as_of_utc` | Missing `ReviewReasonCode.InsufficientEvidence`, missing reopen rule, missing decision context columns. |

**Exact 6-item implementation specification for Pilot PR #1 (private only, zero `Publication.Contracts` changes per D-20):**
1. Extend `RelationshipMatchBasis` with `OfficialCitation`, `LexicalMatch`, and `SemanticMatch` (keeping `BillNumber` and `BillTitle`).
2. Relax `RelationshipRevision.ValidateSpans()` so `Match.Span` is required to fall inside `StatementQuote` only for `BillNumber` and `BillTitle`, while `LexicalMatch` / `SemanticMatch` / `OfficialCitation` validate a bounded `StatementQuote` directly.
3. Add optional `TargetPassageSpan` (`SourceSpan?`, precedent `ActionTextCitation`) and required `TargetRole` (`SpecificMotion`, `WholeBillPackage`, `Procedural`, `NoIndividualCast`, `BillEditionSponsorship`) plus `SpeakerOrigin` (`MemberOwnWords`, `OfficeNarrative`, `QuotedThirdParty`) to `RelationshipRevision`.
4. Add `ReviewReasonCode.InsufficientEvidence` to `ReviewReasons.For(PublishedRecordKind.Relationship)`.
5. Update `RelationshipStaleness.ReadStalePairIdsSql` so `Rejected` drafts reopen **only** when the latest rejection reason is `InsufficientEvidence` and either the input fingerprint or `as_of_utc` cutoff changes.
6. Persist `candidate_set_digest`, `retrieval_method_version`, and `as_of_utc` on the relationship analysis run / decision context, and bind `SponsoredOn` bill editions separately when sponsorship edges enter scope.

---

## 4. Full-corpus distractor retrieval check

We indexed all **19,942 Release 1533 bills** (titles, policy areas, and published/CRS summaries; 9.8 MB) and **1,617 Release 1533 votes** (`28,368` 120-word FTS5 Porter windows total) alongside the 6 pinned trial bill editions and 5 trial votes from [cases.json](evidence-trials/cases.json):

| Index configuration | Answerable BM25 top-5 | Answerable `BM25+vote` top-5 | Insufficient returning candidates | Top BM25 score range (answerable vs. insufficient) |
|---|---:|---:|---:|---|
| Toy corpus (6 bills, 5 votes, cutoff-respecting) | `1/4` | `4/4` | `3/3` | `-24.22` to `-19.40` vs. `-9.86` to `-5.34` (clean gap) |
| Full corpus (19,942 bills + 1,617 votes + trial bills, cutoff-respecting) | `0/4` | `2/4` | `3/3` | `-28.91` to `-15.49` vs. `-14.87` to `-11.50` (near overlap) |
| Full corpus stress (all 19,942 119th bills as distractors, no distractor date filter) | `0/4` | `1/4` | `3/3` | `-42.22` to `-25.90` vs. `-17.13` to `-14.87` (distractors beat gold) |

Key failure modes observed at realistic 20,000-bill scale:
- **Flat indexing lets unrelated same-Congress bills push gold sections below slot #1:** On `immigration amendment` (cutoff 2025-01-20), 119th Congress bills `H.R. 35`, `H.R. 31`, `H.R. 378`, and `S. 83` outranked `119s5es/2` (rank #5), preventing the rank-1 bill-vote join from finding `roll3`.
- **Bill summaries compete with statutory sections in flat search:** On `platform deadline`, Release 1533's bill summary `rel1533:119s146` ranked #1 and pulled `roll104` into top-5, but pushed section `119s146es/3` out of top-5.
- **Same-topic bills from a later Congress hijack unanchored quotes:** In the stress run, 119th Congress SNAP bills (`H.R. 1452`, `H.R. 10677`, `S. 2077`, `H.R. 1`) scored `-42.22` and pushed `118hr3746eh/311` completely out of top-5.
- **Decision for Phase 1 pilot:** Replace flat section indexing with **two-stage retrieval** (Stage 1: explicit bill ID / sponsor-window / BM25 over bill titles + CRS summaries to anchor candidate bills; Stage 2: section search strictly inside anchored bills + explicit vote join) and do not rely on raw BM25 score thresholding alone for abstention.

---

## 5. Vote-role relabel (7 retrieval + 2 paired-vote cases)

We inspected every pinned Senate and House roll-call XML in `sources.json` and `issue-cases.json` and re-scored all 7 retrieval cases and 2 paired-vote cases under the mandatory `TargetRole` rules:

| Case | Pinned XML question and result | Original `cases.json` gold | Role-aware classification | Role-aware verdict |
|---|---|---|---|---|
| `immigration amendment` (S. 5) | `roll3`: `On the Amendment S.Amdt. 14 to S.Amdt. 8 to S. 5` (Agreed to 70-25) | `119s5es/2` + `roll3` | `SpecificMotion` (note: quote is `OfficeNarrative`) | Role-valid `SpecificMotion` |
| `platform deadline` (S. 146) | `roll104`: `On Motion to Suspend the Rules and Pass` (Passed) | `119s146es/3` + `roll104` | `WholeBillPackage` (`Suspension`, 2/3 threshold; single-subject 4-section bill; Senate `NoIndividualCast`) | Context vote only; label scope and Senate UC |
| `SNAP transfer, sunset` (H.R. 3746) | `roll146`: `On Passage of the Bill H.R. 3746` (debt-ceiling omnibus, Passed 63-36); `roll141`: `On the Amendment S.Amdt. 104 ... To remove the sunset on modification of work requirement exemptions` (Rejected 46-51, 3/5) | `118hr3746eh/311` + `roll146` | **`roll146` is `WholeBillPackage` (unsupported as provision evidence); `roll141` is `SpecificMotion`** | Original gold conflated package vote; `BM25+vote` retrieved `roll141` in slot #3 |
| `SNAP transfer, exempt groups` (H.R. 3746) | `roll146`: `On Passage of the Bill H.R. 3746` (debt-ceiling omnibus, Passed 63-36) | `118hr3746eh/311` + `roll146` | **`WholeBillPackage` only** (no isolated amendment created the exemptions) | Original gold conflated package vote; must show guardrail |
| `projected safety` (S. 5) | None (Riley family outcome claim) | `[]` | `QuotedThirdParty` + `InsufficientEvidence` | Must abstain (0% wrong-speaker tolerance) |
| `victim experience` (S. 146) | None (Sen. Cruz in Klobuchar release; Senate passed by UC) | `[]` | Third-party-hosted `MemberOwnWords` + `NoIndividualCast` + `InsufficientEvidence` | Must abstain |
| `SNAP transfer, enrollment` (H.R. 3746) | None (projected national enrollment question) | `[]` | `InsufficientEvidence` | Must abstain |
| Paired case 1: H.R. 5376 insulin | `senate-314`: `Motion to Waive All Applicable Budgetary Discipline Re: Amendment No. 5194, Insulin` (Rejected 57-43, 3/5) vs. `senate-325`: `On Passage` (50-50 + VP) | Paired check (`7/100` differed) | `Procedural` (budget waiver, 3/5) vs. `WholeBillPackage` | Proves procedural vs. package distinction |
| Paired case 2: S. 5 detention | `roll3`: `S.Amdt. 14` (70-25) vs. `roll7`: `On Passage` (64-35) | Paired check (`9/95` differed) | `SpecificMotion` vs. `WholeBillPackage` | Proves amendment vs. package distinction |

Under strict role-aware grading, **2 of 4 (`50%`)** of the original "complete" pairs in [results.md](evidence-trials/results.md) treated a debt-ceiling omnibus passage vote (`roll146`) as provision evidence. Fixing `SNAP transfer, sunset` to `roll141` leaves **2 true `SpecificMotion` cases** (`roll3`, `roll141`), **2 `WholeBillPackage` / `Suspension` cases** requiring explicit scope guardrails, and **3 `InsufficientEvidence` cases**.

---

## 6. Fixture casts verification (`reuse-issue-facts.sql`)

All 6 hand-typed casts and all 3 `vote_ref` SHA-256 digests in [reuse-issue-facts.sql](reuse-issue-facts.sql) matched live House Clerk roll-call XMLs verbatim:

| Roll call | Date | Measure and question | Result | XML SHA-256 prefix | `A000370` (Adams) | `M001184` (Massie) |
|---|---|---|---|---|---|---|
| 2026 roll 84 | 2026-03-05 | `H.Res. 1099` (`On Motion to Suspend the Rules and Agree`) | Passed | `4dbb45cf8f2d8379` (exact match) | `Yea` (match) | `Yea` (match) |
| 2026 roll 85 | 2026-03-05 | `H.Con.Res. 38` (`On Agreeing to the Resolution`) | Failed | `430187a91c76de11` (exact match) | `Yea` (match) | `Yea` (match) |
| 2025 roll 104 | 2025-04-28 | `S. 146` (`On Motion to Suspend the Rules and Pass`) | Passed | `7e3474ac0c18abef` (exact match) | `Yea` (match) | `Nay` (match) |

Combined with the correlated `LATERAL` cast query check in [release-1470-audit.md](release-1470-audit.md) (13.7 ms on 2 bills, 115.1 ms cold on 20 votes), Setup Experiment 6 is complete.

---

## 7. Policy-area gate baseline vs. BM25

We ran the production policy-area gate (`config/issues.json` via `BillGate.TrackedIssueIdsFor`) on the 7 labeled sections and 1 unmapped control in [issue-cases.json](issue-cases.json), using Congress.gov primary `policyArea` from GovInfo BILLSTATUS (`117 H.R. 5376`) and Release 1533 (`119 S. 5`, `119 S. 146`, `119 H.R. 9600`):

| Section | Bill primary `policyArea` | Policy-area gate candidates | Expected issue tags | Result |
|---|---|---|---|---|
| `117hr5376enr/11406` | Economics and Public Finance | `["federal-budget"]` | `["health-coverage"]` | **Missed** |
| `117hr5376enr/11407` | Economics and Public Finance | `["federal-budget"]` | `["health-coverage"]` | **Missed** |
| `117hr5376enr/13401` | Economics and Public Finance | `["federal-budget"]` | `["energy-and-climate", "federal-taxes"]` | **Missed (0/2)** |
| `117hr5376enr/13402` | Economics and Public Finance | `["federal-budget"]` | `["energy-and-climate", "federal-taxes"]` | **Missed (0/2)** |
| `119s5enr/2` | Immigration | `["immigration-enforcement"]` | `["immigration-enforcement"]` | Exact match |
| `119s5enr/3` | Immigration | `["immigration-enforcement"]` | `["immigration-enforcement"]` | Exact match |
| `119s146enr/2` | Science, Technology, Communications | `["artificial-intelligence"]` | `["artificial-intelligence"]` | Exact match |
| `119hr9600rh/2` (control) | Public Lands and Natural Resources | `[]` | `[]` | Exact match (0 false positives) |

- **Production policy-area gate:** `3/7` full section matches (`3/9` tags = 33.3%), `0/4` on omnibus `117 H.R. 5376`, `0` false positives on unmapped control `H.R. 9600`.
- **BM25 heading baseline ([issue-mapping.md](issue-mapping.md)):** `5/7` full section matches (`7/9` tags = 77.8%), `2/4` full + `2/4` partial on `H.R. 5376`, `3` false candidates on unmapped control `H.R. 9600`.
- **Takeaway:** Primary `policyArea` is reliable for single-topic bills and unmapped-topic rejection, but blind to secondary omnibus provisions. Plane 2 provision retrieval must search across all configured issues without pre-filtering by bill primary `policyArea`.

---

## 8. Single-series VA weekly backlog and flow check (Jan 2024 to Nov 2026)

We sampled 15 weekly VA Monday Morning Workload Reports (MMWR `Transformation` and `Data` sheets, national Compensation and Pension Rating Bundle) from a single consistent weekly series spanning January 6, 2024 through November 7, 2026:

| Observation date | Pending total (`INV`) | Backlog > 125 days (`BL`) | Share > 125 days | Avg days pending (`ADP`) | Completions FYTD (`PROD_FYTD`) | Avg days to complete (`ADCM`) |
|---|---:|---:|---:|---:|---:|---:|
| 2024-01-06 | 1,048,765 | 417,855 | 39.8% | 122.44 | 602,548 | 158.58 |
| 2024-04-06 | 975,947 | 330,645 | 33.9% | 117.91 | 1,262,428 | 157.36 |
| 2024-07-06 | 973,183 | 274,151 | 28.2% | 111.34 | 1,891,127 | 147.01 |
| 2024-10-05 | 982,671 | 234,033 | 23.8% | 100.23 | 2,517,519 | 150.23 |
| 2025-01-18 | 956,215 | 252,406 | 26.4% | 104.50 | 759,030 | 148.77 |
| 2025-01-25 | 958,040 | 257,253 | 26.9% | 104.56 | 803,587 | 147.89 |
| 2025-04-05 | 915,374 | 228,329 | 24.9% | 96.96 | 1,415,392 | 135.15 |
| 2025-07-05 | 741,577 | 184,186 | 24.8% | 95.51 | 2,188,062 | 100.40 |
| 2025-10-04 | 635,933 | 129,975 | 20.4% | 84.70 | 36,767 (new FY) | 82.63 |
| 2026-01-03 | 576,253 | 105,830 | 18.4% | 84.07 | 759,320 | 91.47 |
| 2026-04-04 | 570,609 | 81,775 | 14.3% | 70.44 | 1,548,590 | 73.74 |
| 2026-05-16 | 576,629 | 72,617 | 12.6% | 66.55 | 1,920,071 | 69.64 |
| 2026-07-04 | 601,630 | 69,193 | 11.5% | 64.82 | 2,330,746 | 62.33 |
| 2026-10-10 | 683,753 | 73,948 | 10.8% | 63.90 | 86,885 (new FY) | 68.14 |
| 2026-11-07 | 714,126 | 79,546 | 11.1% | 65.47 | 330,497 | 68.64 |

Key observations confirming Rule 3:
- **Pre-period decline was already substantial:** In the 12 months before inauguration (Jan 6, 2024 to Jan 18, 2025), the backlog dropped **-39.6%** (`417,855` to `252,406`) and FY2024 completions reached `2.52M`.
- **Single-series threshold sensitivity holds and late-2026 inflows reversed the trough:** Relative to the Jan 18, 2025 weekly baseline, backlog fell `-72.6%` to `69,193` on Jul 4, 2026, then rose to `73,948` (`-70.70%`) on Oct 10 and `79,546` (`-68.48%`) on Nov 7. Over the same May to November 2026 stretch, total pending inventory rose **`+23.8%`** (`576,629` to `714,126`) despite steady FY2027 completions (`330,497` in 5 weeks), showing that new claim inflows outpaced completions in late 2026.

---

## 9. Disjoint-bill Session 1 to Session 2 pattern replication

Release 1533 covers the 119th Congress (`203,124` active sponsorships across `542` officials). We split bills strictly by introduction year (`2025` Session 1 vs. disjoint `2026` Session 2 bills; zero shared bill IDs), bounded bill degree to exclude broad commemorative bills, ran 20 seeded **party-and-chamber-preserving degree-swap null** draws, and checked leave-top-5-bills-out sensitivity:

| Chamber and thresholds | Window 1 / Window 2 disjoint bills | Observed W1 pairs (same / cross-party) | Observed replicated in W2 (same / cross-party) | Drop top-5 bills replication | Party-preserving null W2 replicated median (cross-party median) |
|---|---|---:|---:|---:|---:|
| Senate (`max_deg <= 20`, W1 >= 20, W2 >= 5) | 3,188 / 1,924 | 1,133 (1,060 / 73) | **1,025 / 1,133** (90.5%; 960 same / **65 cross**) | 1,008 / 1,110 (90.8%) | 807 (**11** cross-party; obs is **5.9x** null) |
| House (`max_deg <= 15`, W1 >= 15, W2 >= 5) | 4,496 / 2,983 | 412 (318 / 94) | **280 / 412** (68.0%; 223 same / **57 cross**) | 276 / 408 (67.6%) | 61 (**6** cross-party; obs is **9.5x** null) |

- **Same-party Senate pairs are largely baseline party noise:** Observed same-party replication (`960`) is close to the party-preserving degree null (`~796`), confirming that raw same-party co-sponsorship clusters must never be labeled as special blocs.
- **Cross-party partnerships replicate strongly and stably:** Top cross-party replicating pairs are real delegation and committee partnerships (Senate: King/Collins `60 -> 12`, Coons/Tillis `56 -> 23`, Shaheen/Collins `54 -> 16`, Klobuchar/Grassley `50 -> 17`; House: Gottheimer/Lawler `74 -> 54`, Fitzpatrick/Gottheimer `60 -> 28`, Fitzpatrick/Vindman `60 -> 17`). Adding a state-delegation and committee-preserving null remains required before any public "coalition" wording.
