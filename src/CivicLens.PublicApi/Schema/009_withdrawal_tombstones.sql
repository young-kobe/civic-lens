CREATE TABLE withdrawal_tombstones (
    kind text NOT NULL,
    record_id text NOT NULL,
    withdrawn_revision_number integer NOT NULL CHECK (withdrawn_revision_number >= 1),
    PRIMARY KEY (kind, record_id, withdrawn_revision_number)
);
