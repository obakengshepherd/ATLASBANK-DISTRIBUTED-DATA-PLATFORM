CREATE TABLE reference_transactions
(
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source text NOT NULL,
    source_transaction_id text NOT NULL,
    amount numeric(20, 4) NOT NULL,
    currency character(3) NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    CONSTRAINT uq_reference_transactions_source_transaction_id
        UNIQUE (source, source_transaction_id)
);
