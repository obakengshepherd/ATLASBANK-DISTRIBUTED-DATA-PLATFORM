CREATE TABLE transaction_batches
(
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source text NOT NULL,
    received_at timestamp with time zone NOT NULL,
    transaction_count integer NOT NULL
);

CREATE TABLE transaction_records
(
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    batch_id bigint NOT NULL REFERENCES transaction_batches (id) ON DELETE CASCADE,
    source_transaction_id text NOT NULL,
    amount numeric(20, 4) NOT NULL,
    currency character(3) NOT NULL,
    occurred_at timestamp with time zone NOT NULL
);

CREATE INDEX ix_transaction_records_batch_id
    ON transaction_records (batch_id);
