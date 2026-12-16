-- Export the pilot holdout frame: every statement draft that existed when Release 1533 was published (D-23, D-30).
-- Run with the read-only operator role (civic_lens_readonly). It reads no statement text.
-- Each row is candidate id, official id, statement date, creation ticks, and source URL, joined by '|'.
-- Save the rows outside Git as release-1533-pilot-frame.tsv, without the header and the row count, and pin the file in
-- tools/draw-pilot-frame.py. That tool applies the frame rules; this export applies none of them.
-- Both the official and the statement date come from the latest revision created at or before the release, because a later
-- revision overwrites the listing on statement_drafts. The frame takes the first speaker of that revision. In production no
-- draft has more than one official (0 of 2434 on 2026-12-14). The date is the nullable statement_date, never
-- statement_drafts.event_on, which falls back to the capture date when a statement states no date. A draft with no revision
-- at the release stays in the export with an empty official and date, so the draw counts it as excluded.
select d.candidate_id || '|' || coalesce(s.official_id, '') || '|' || coalesce(to_char(r.statement_date, 'YYYY-MM-DD'), '')
       || '|' || d.created_at_utc_ticks || '|' || c.url as frame_row
from statement_drafts d
join statement_candidates c on c.candidate_id = d.candidate_id
left join lateral (
    select revision_number, statement_date
    from statement_revisions
    where candidate_id = d.candidate_id and created_at_utc_ticks <= 639318455119054620
    order by revision_number desc
    limit 1
) r on true
left join lateral (
    select official_id
    from statement_revision_speakers
    where candidate_id = d.candidate_id and revision_number = r.revision_number
    order by position
    limit 1
) s on true
where d.created_at_utc_ticks <= 639318455119054620
order by d.candidate_id;
