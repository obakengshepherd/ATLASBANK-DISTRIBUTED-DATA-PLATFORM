ALTER TABLE transaction_records
    ADD COLUMN source text;

UPDATE transaction_records AS records
SET source = batches.source
FROM transaction_batches AS batches
WHERE batches.id = records.batch_id;

ALTER TABLE transaction_records
    ALTER COLUMN source SET NOT NULL;

ALTER TABLE transaction_records
    DROP CONSTRAINT transaction_records_batch_id_fkey;

ALTER TABLE transaction_batches
    ADD CONSTRAINT uq_transaction_batches_id_source UNIQUE (id, source);

ALTER TABLE transaction_records
    ADD CONSTRAINT fk_transaction_records_batch_source
    FOREIGN KEY (batch_id, source)
    REFERENCES transaction_batches (id, source)
    ON DELETE CASCADE;

ALTER TABLE transaction_records
    ADD CONSTRAINT uq_transaction_records_source_transaction_id
    UNIQUE (source, source_transaction_id);
