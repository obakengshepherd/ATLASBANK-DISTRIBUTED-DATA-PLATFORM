# ATB-P2-INGESTION-DESIGN-001 — Phase 2 Transaction Ingestion Design

**Status:** DRAFT — Product Owner decisions D1–D8 approved; independent review and design freeze pending  
**Phase:** 2 — Transaction Ingestion and Provenance  
**Authority:** Product Owner  
**Repository:** `obakengshepherd/ATLASBANK-DISTRIBUTED-DATA-PLATFORM`  
**Baseline:** `3073cbf9072e712c3d1f61fb31198bdc99299c07`  
**Implementation status:** NOT STARTED — NOT AUTHORISED

## 1. Purpose

Define the source intake boundary that receives synthetic transaction batches and preserves exactly what was submitted, when it was received, and under which registered source and batch identity.

A receipt proves only that the submitted request was received and durably preserved. It does not prove that records are valid, accepted as financial transactions, authorised, settled, reconciled or otherwise processed.

## 2. Scope and non-goals

In scope:
- Controlled source registration and source namespace resolution.
- Source-scoped batch identity.
- Versioned UTF-8 JSON transport envelope and bounded request size.
- Atomic batch receipt.
- Exact original request and individual raw-record byte preservation.
- SHA-256 fingerprints and receipt metadata.
- Deterministic repeat-submission and concurrent-request behaviour.
- Local-only receipt and raw-record inspection.
- Stable transport errors, synthetic fixtures and verification.

Out of scope:
- Domain validation and normalisation (Phase 3).
- Transaction-level identity, idempotency and conflict resolution (Phase 4).
- Accepted financial transaction persistence.
- Authorisation, settlement, payment execution or real bank integration.
- Background processing, retry workers, reconciliation or reporting.
- Production deployment or non-local exposure.

## 3. Approved Product Owner decisions

All eight decisions were explicitly approved on 23 December 2026.

| ID | Decision | Approved outcome |
|---|---|---|
| D1 | Source registration | Controlled registration through seed/configuration; no public registration API. |
| D2 | Batch receipt | Atomic: entire batch and all raw records persist or none do. |
| D3 | Repeat batch | Same source and source batch ID with identical original request bytes returns original receipt; changed bytes return 409. |
| D4 | Raw preservation | Preserve complete original request and each individual record's exact bytes; SHA-256 fingerprints. |
| D5 | Limits | UTF-8 JSON; maximum 1 MiB request, 500 records, nesting depth 32; reject empty batches. |
| D6 | Processing | Synchronous transport checks and synchronous database receipt; no background processing. |
| D7 | Authentication | Source code identifies namespace only and is not a credential; local-only intake pending separate security approval. |
| D8 | Retention | Indefinite retention in local development DB until explicit local DB reset; no automatic expiry, scheduled deletion or deletion API. |

## 4. Source registration and identity

A source system is registered through controlled configuration or a database seed/migration. There is no public source-registration endpoint.

Proposed source fields:
- AtlasBank-generated `source_system_id` UUID primary key.
- `source_code` unique lowercase ASCII identifier, maximum 64 characters.
- `display_name` maximum 128 characters.
- Active/inactive status.
- Server-generated creation timestamp.

The source code selects a namespace. It is not authentication or proof of sender identity. Intake and raw inspection are restricted to the local synthetic development environment.

## 5. Batch identity and repeat semantics

- Source supplies `sourceBatchId`, a UUID.
- AtlasBank generates `ingestion_batch_id`, a UUID.
- Unique identity: `(source_system_id, source_batch_id)`.
- A transaction identifier inside a record is preserved as raw content only; Phase 2 does not enforce transaction-level uniqueness.

A repeat is identical only when the complete original request body is byte-for-byte identical. JSON semantic equivalence is insufficient: whitespace, property ordering, metadata or record-byte changes make the request different.

For an existing source/batch identity:
1. Compare the stored SHA-256 digest as a fast check.
2. If digests match, compare the original request bytes.
3. If bytes are identical, return the original receipt without inserting records.
4. If bytes differ, return 409 Conflict and preserve the existing receipt unchanged.

The PostgreSQL unique constraint is authoritative. Concurrent submissions may race: the transaction that inserts the unique source/batch key wins. A losing request must load the winning row and perform the same byte comparison. Do not rely on application check-then-insert logic alone.

Identical source batch UUIDs from different registered sources are independent identities.

## 6. HTTP contract

### 6.1 Submit a batch

```http
POST /api/v1/sources/{sourceCode}/batches
Content-Type: application/json
```

Request envelope:

```json
{
  "sourceBatchId": "8a35b2e7-08b8-4b7b-9d9e-6b6aef5c1c10",
  "schemaVersion": "1.0",
  "submittedAt": "2026-12-23T10:30:00Z",
  "records": [
    {
      "transactionId": "SYN-TXN-001",
      "amount": 1250.50,
      "currency": "ZAR"
    }
  ]
}
```

This record is illustrative synthetic transport content. Phase 2 does not validate the transaction fields or monetary semantics.

### 6.2 Receipt response

New receipt: HTTP 201 Created. The response identifies the AtlasBank ingestion batch, registered source, source batch ID, receipt timestamp, record count and receipt status `RECEIVED`.

Identical repeat: HTTP 200 OK and the original receipt identity/metadata. No additional batch or raw records are inserted.

Conflicting reuse: HTTP 409 Conflict. Existing evidence is not changed.

### 6.3 Retrieval

- Receipt: `GET /api/v1/ingestion/batches/{ingestionBatchId}`
- Raw record: `GET /api/v1/ingestion/batches/{ingestionBatchId}/records/{recordOrdinal}`

These retrieval surfaces are local synthetic development only. They must not expose raw payloads beyond the approved local boundary.

## 7. Transport validation and limits

- Content type: `application/json` (UTF-8).
- Maximum complete request body: 1 MiB.
- Maximum records: 500.
- Maximum JSON nesting depth: 32.
- `records` must be a non-empty array of JSON objects.
- `sourceBatchId` must be a valid UUID.
- `schemaVersion` must be a supported version; initial supported version is `1.0`.
- `submittedAt` must be a parseable timestamp with explicit offset/UTC designator.
- Unknown or inactive source is rejected.
- Enforce body size while streaming/reading, not only after unbounded buffering.
- Reject malformed UTF-8/JSON and invalid envelope structure.
- Phase 2 transport checks do not validate business transaction fields.

### Stable error outcomes

| HTTP | Error code | Meaning |
|---:|---|---|
| 400 | `invalid_request` | Malformed JSON or invalid envelope structure |
| 400 | `unsupported_schema_version` | Schema version is not supported |
| 404 | `source_not_found` | Source code is not registered |
| 409 | `source_inactive` | Registered source is inactive |
| 409 | `batch_identity_conflict` | Existing source/batch identity has different request bytes |
| 413 | `payload_too_large` | Request exceeds 1 MiB |
| 415 | `unsupported_media_type` | Request is not supported UTF-8 JSON |
| 503 | `ingestion_unavailable` | Receipt could not be completed because intake persistence is unavailable |

Use ProblemDetails-style responses with stable error code and correlation ID. Never return or log the complete raw request or record payload.

## 8. Raw payload preservation

Preserve:
1. The complete original UTF-8 request body, byte-for-byte.
2. Each individual record's exact byte range from that original request.

Do not parse and re-serialise JSON to reconstruct raw evidence. Use a UTF-8 JSON reader/token byte offsets to identify each record's original byte range. Tests must include whitespace, escaped characters, nested objects and arrays, and non-ASCII UTF-8 content.

Store raw payloads as PostgreSQL `bytea`. Store SHA-256 fingerprints as 32-byte values for both complete request and each record. Hashes are comparison aids and traceability evidence; byte equality remains authoritative after a digest match.

Source provenance is derivable through the parent batch; do not duplicate source identity on every raw record without a demonstrated need.

## 9. Proposed relational design

This is the proposed Phase 2 physical design and is subject to independent review and design freeze before implementation.

### `ref.source_system`

- `source_system_id` UUID primary key.
- `source_code` VARCHAR(64), unique and constrained to the agreed lowercase ASCII format.
- `display_name` VARCHAR(128).
- `status` constrained to ACTIVE or INACTIVE.
- `created_at` TIMESTAMPTZ generated by the server.

### `ingest.ingestion_batch`

- `ingestion_batch_id` UUID primary key.
- `source_system_id` UUID foreign key to `ref.source_system`.
- `source_batch_id` UUID supplied by source.
- `schema_version` VARCHAR(32).
- `submitted_at` TIMESTAMPTZ.
- `received_at` TIMESTAMPTZ generated by server.
- `record_count` INTEGER.
- `receipt_status` constrained to `RECEIVED`.
- `raw_payload` BYTEA containing the complete original request.
- `payload_sha256` BYTEA constrained to exactly 32 bytes.
- Unique constraint on `(source_system_id, source_batch_id)`.

### `ingest.raw_record`

- `raw_record_id` UUID primary key.
- `ingestion_batch_id` UUID foreign key to `ingest.ingestion_batch`.
- `record_ordinal` INTEGER, zero-based and non-negative.
- `raw_payload` BYTEA containing exact original record bytes.
- `payload_sha256` BYTEA constrained to exactly 32 bytes.
- Unique constraint on `(ingestion_batch_id, record_ordinal)`.

Use foreign keys, non-negative count/ordinal constraints, digest-length constraints and explicit receipt status constraints. The batch and all raw records are written in one database transaction. Exact names/types/defaults and indexes must be confirmed in the frozen data dictionary/migration plan.

## 10. Atomic persistence and concurrency

The persistence transaction creates the batch receipt and all raw records together. Any failure before commit rolls back the complete batch.

The unique source/batch key protects concurrency. Handle unique-constraint races by loading the existing receipt and comparing original bytes. A losing identical request returns the original receipt; a changed request returns 409. Never overwrite or partially append records to an existing batch.

Do not add a queue, worker, retry engine, distributed lock, broker or background process.

## 11. Security and operational boundary

- Bind intake to loopback/local development; do not expose it to an untrusted network.
- Source code is a namespace selector, not a credential.
- Raw inspection endpoints remain local-only.
- Do not log raw payloads, credentials or secrets.
- Use parameterised SQL.
- Do not commit local secrets or real customer/financial data.
- Preserve the existing PostgreSQL persistent volume during normal development.
- Any exposure beyond local synthetic development requires a separate Product Owner-approved security design, including authentication and authorisation.

## 12. Raw payload retention policy — D8

**Decision: APPROVED**

AtlasBank retains all raw ingestion evidence indefinitely within the local development database, until an explicit local database reset.

This applies to:
- Complete original ingestion batch request payloads.
- Individually preserved raw transaction record payloads.
- Associated SHA-256 fingerprints and receipt metadata.

Operational rules:
1. No automatic payload expiry or retention-based deletion.
2. No scheduled cleanup or background deletion process.
3. No API endpoint for deleting batches or raw records.
4. Ordinary ingestion, application restarts and routine development must not delete previously received evidence.
5. Database reset is an explicit developer operation separate from normal application functionality.
6. The existing PostgreSQL persistent volume must be preserved during ordinary development and verification.

This policy applies exclusively to the local synthetic development environment. Before any deployment beyond that environment, retention must be reviewed against the intended environment, applicable obligations, security requirements and data-management rules. It is not authorisation for indefinite retention of real customer or production financial data.

## 13. Receipt semantics and traceability

The only Phase 2 receipt state is `RECEIVED`. Receipt records identify the source, source batch, AtlasBank batch, submitted and received timestamps, schema version, record count, and payload fingerprint.

A receipt must never be labelled processed, validated, accepted, authorised, settled or reconciled. Those concepts belong to later phases.

Correlation IDs are diagnostic identifiers only; they are not batch identity or transaction identity.

## 14. Synthetic fixtures and verification strategy

Fixtures must be deterministic and synthetic. They must not contain real personal, customer, payment or bank data.

Required verification includes:
- Registered active source succeeds; unknown and inactive sources are rejected.
- Valid request produces exactly one receipt and the expected raw records.
- Every raw record belongs to exactly one batch and source provenance is unambiguous through the batch.
- Complete request and individual raw-record bytes are retrievable exactly.
- Fingerprints match independently calculated SHA-256 values.
- Whitespace, property order, escaped characters, nested structures and non-ASCII UTF-8 are preserved.
- Malformed JSON, invalid envelope, unsupported schema version/media type, empty records, depth overflow and oversized body produce stable errors.
- Identical repeat returns original receipt without additional inserts.
- Same identity with changed bytes returns 409 and does not overwrite.
- Same source batch UUID under different sources is independent.
- Concurrent identical submissions result in one persisted receipt.
- Injected persistence failure rolls back batch and all raw records.
- Receipt never implies business validation or acceptance.
- Existing PostgreSQL volume survives ordinary application restart and ingestion operations.

## 15. Acceptance criteria

| ID | Acceptance criterion |
|---|---|
| P2-AC-01 | Only registered active sources can submit. |
| P2-AC-02 | Source-scoped batch identity is unique and database-enforced. |
| P2-AC-03 | A valid new batch creates exactly one receipt. |
| P2-AC-04 | Every raw record belongs to exactly one batch. |
| P2-AC-05 | Source provenance is traceable through the parent batch. |
| P2-AC-06 | Original request and individual record bytes are preserved and retrievable exactly. |
| P2-AC-07 | Receipt is explicitly `RECEIVED` and does not imply transaction validation/acceptance. |
| P2-AC-08 | Malformed transport requests produce stable documented errors. |
| P2-AC-09 | Oversized requests are safely rejected within the approved limit. |
| P2-AC-10 | Byte-identical repeated submissions return the original receipt without new inserts. |
| P2-AC-11 | Conflicting reuse of a source/batch identity returns 409 and never overwrites. |
| P2-AC-12 | Batch and raw-record persistence is atomic. |
| P2-AC-13 | Receipt metadata and SHA-256 fingerprints are traceable and correct. |
| P2-AC-14 | Synthetic fixtures are deterministic and repeatable. |

## 16. Implementation gate and handoff boundary

The specification must pass one independent read-only Claude review. Findings are classified NON-BLOCKING, BLOCKING or PRODUCT OWNER DECISION. Resolve blockers and material decisions before presenting the specification for Product Owner design-freeze approval.

After design freeze, a separate bounded implementation handoff must explicitly authorise implementation. It must identify the latest main SHA, exact files Claude may create/modify, exclusions, acceptance criteria, commands, expected results, complete-file return format, assembly steps and stop conditions.

Until that authorisation:
- No Phase 2 business schema or migration.
- No ingestion API or retrieval endpoint implementation.
- No application/domain/infrastructure code for Phase 2.
- No Phase 2 tests or fixtures added to the repository.
- No later-phase functionality.

Phase 2 progress remains 0% implementation until authorised implementation begins and evidence supports a progress change.
