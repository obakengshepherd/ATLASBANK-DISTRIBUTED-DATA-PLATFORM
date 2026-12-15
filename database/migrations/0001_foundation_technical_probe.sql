-- ATB-P1-FOUNDATION-001: technical migration that proves DbUp execution and journaling.
-- This script intentionally contains NO business schema (no source systems, batches, transactions,
-- idempotency, rejections, lifecycle, reconciliation or reporting objects).

CREATE SCHEMA atlasbank_system;

CREATE TABLE atlasbank_system.foundation_probe (
    probe_id   smallint    NOT NULL,
    applied_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT pk_foundation_probe PRIMARY KEY (probe_id),
    CONSTRAINT ck_foundation_probe_single_row CHECK (probe_id = 1)
);

INSERT INTO atlasbank_system.foundation_probe (probe_id) VALUES (1);
