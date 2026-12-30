CREATE TABLE reconciliation_runs
(
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source text NOT NULL,
    created_at timestamp with time zone NOT NULL
);

CREATE TABLE reconciliation_results
(
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    reconciliation_run_id bigint NOT NULL
        REFERENCES reconciliation_runs (id) ON DELETE CASCADE,
    transaction_record_id bigint
        REFERENCES transaction_records (id) ON DELETE RESTRICT,
    reference_transaction_id bigint
        REFERENCES reference_transactions (id) ON DELETE RESTRICT,
    outcome text NOT NULL,
    CONSTRAINT ck_reconciliation_results_outcome CHECK
    (
        (outcome = 'matched' AND transaction_record_id IS NOT NULL AND reference_transaction_id IS NOT NULL)
        OR
        (outcome = 'discrepant' AND transaction_record_id IS NOT NULL AND reference_transaction_id IS NOT NULL)
        OR
        (outcome = 'unmatched_ingested' AND transaction_record_id IS NOT NULL AND reference_transaction_id IS NULL)
        OR
        (outcome = 'unmatched_reference' AND transaction_record_id IS NULL AND reference_transaction_id IS NOT NULL)
    ),
    CONSTRAINT uq_reconciliation_results_run_transaction
        UNIQUE (reconciliation_run_id, transaction_record_id),
    CONSTRAINT uq_reconciliation_results_run_reference
        UNIQUE (reconciliation_run_id, reference_transaction_id)
);
