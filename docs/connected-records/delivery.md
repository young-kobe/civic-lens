# Phase 4. One issue route

## One route before a stack decision

Use the existing `PublicApi` and `PublicWeb` server-rendered pages under [D-24](../roadmap.md#accepted-decisions).
Choose one eligible reviewed finding by a published rule. Keep the [answer and its limit](reader.md#three-layer-progressive-disclosure) in HTML.
Show dated steps in order. Cite each action separately. Flag any missing evidence of implementation.
Keep optional panels on existing JSON reads.

`PublicApi` checks eligibility and withdrawals against published views.
Bind the answer, evidence revisions, cutoff, review status, corrections and source links to one release.
If a panel sees a different release, retry coherently or show it as unavailable.
A failed read never means zero.

## Acceptance trial

| Check | Required result |
|---|---|
| Evidence | Readers can distinguish the proposal, vote, law and any verified effect. Dates alone cannot prove causation. |
| Deep links and cache | Test cold, warm and empty pages. Without JavaScript, readers can navigate, read the answer and open each primary source. |
| Panel failure | Keep the page and methods usable. Distinguish loading, unavailable, empty, insufficient and withdrawn states. |
| Withdrawal | Test rollback and roll-forward. Check Home, issue and record pages, panels, search, old links and share previews. No withdrawal can reverse. Purge shared caches within 15 minutes. |
| Privacy | Only published material enters public HTML or shared caches. Keep ZIP results and personal state private. |
| Accessibility | Verify keyboard and screen reader access, current location, 360 px reading order and both themes. |
| Performance | Record mobile time to meaningful content, bytes, requests and server p95. |

Keep the plain page if a panel fails a check or does not help readers.
