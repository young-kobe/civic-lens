-- Export the pilot holdout frame: every statement draft that existed when Release 1533 was published (D-23, D-30).
-- Run with the read-only operator role (civic_lens_readonly). It reads no statement text.
-- Each row is candidate id, official id, statement date, creation ticks, and source URL, joined by '|'.
-- Save the rows outside Git as release-1533-pilot-frame.tsv, without the header and the row count, and pin the file in
-- evidence-trials/sources.json. tools/draw-pilot-frame.py applies the frame rules; this export applies none of them.
select d.candidate_id || '|' || coalesce(d.official_ids[1], '') || '|' || coalesce(to_char(d.event_on, 'YYYY-MM-DD'), '')
       || '|' || d.created_at_utc_ticks || '|' || c.url as frame_row
from statement_drafts d
join statement_candidates c on c.candidate_id = d.candidate_id
where d.created_at_utc_ticks <= 639318455119054620
order by d.candidate_id;
