# ATB-P2-INGESTION-DESIGN-001 — Phase 2 Transaction Ingestion Design

**Status:** FROZEN — Product Owner approved 2026-12-24; implementation separately gated  
**Phase:** 2 — Transaction Ingestion and Provenance  
**Authority:** Product Owner  
**Repository:** `obakengshepherd/ATLASBANK-DISTRIBUTED-DATA-PLATFORM`  
**Review baseline:** `b721b45b9ab50da0f0ad51744f44796935089d80`  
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
| 400 | `invalid_request` | Empty records array, more than 500 records, depth overflow, malformed route identifier or negative ordinal |
| 404 | `source_not_found` | Source code is not registered |
| 409 | `source_inactive` | Registered source is inactive |
| 409 | `batch_identity_conflict` | Existing source/batch identity has different request bytes |
| 413 | `payload_too_large` | Request exceeds 1 MiB |
| 415 | `unsupported_media_type` | Request is not supported UTF-8 JSON |
| 403 | `local_only_access_denied` | Request arrived through a non-loopback remote address |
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
- Complete request bytes are verified through direct SQL inspection of ingest.ingestion_batch.raw_payload in an isolated integration-test database; individual raw-record bytes are returned exactly by the raw-record GET endpoint. There is no complete-request HTTP endpoint.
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
| P2-AC-06 | Complete request bytes are verified through direct SQL inspection in integration tests; individual raw-record bytes are returned exactly by raw-record GET. No complete-request HTTP endpoint exists. |
| P2-AC-07 | Receipt is explicitly `RECEIVED` and does not imply transaction validation/acceptance. |
| P2-AC-08 | Malformed transport requests produce stable documented errors. |
| P2-AC-09 | Oversized requests are safely rejected within the approved limit. |
| P2-AC-10 | Byte-identical repeated submissions return the original receipt without new inserts. |
| P2-AC-11 | Conflicting reuse of a source/batch identity returns 409 and never overwrites. |
| P2-AC-12 | Batch and raw-record persistence is atomic. |
| P2-AC-13 | Receipt metadata and SHA-256 fingerprints are traceable and correct. |
| P2-AC-14 | Synthetic fixtures are deterministic and repeatable. |
| P2-AC-15 | Exact 1 MiB and 500-record limits are accepted; one byte/record above is rejected. |
| P2-AC-16 | Invalid UTF-8, BOM, duplicate envelope keys, malformed roots, UUIDs and timestamps are rejected. |
| P2-AC-17 | Intake and raw inspection remain loopback-only despite host URL overrides; a real Kestrel test uses a non-loopback network address and expects 403 local_only_access_denied. |
| P2-AC-18 | Route-table and Infrastructure SQL checks prove no application update/delete path for source/batch/raw-record evidence; normal restarts preserve the database volume and reset is explicitly destructive. |
| P2-AC-19 | Unexpected faults return generic 500 internal_error without exception or SQL details. |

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


## 17. Review resolution and implementation-level design detail

This section records the resolution of the independent review blockers. It is design documentation only and does not authorise implementation.

Section 17 is the controlling refinement of earlier sections in this document. Where an earlier summary or preliminary statement is less precise or differs from Sections 17.1–17.8, the detailed contract in Section 17 prevails.

### 17.1 PD-1 — complete-request retrieval

APPROVED — Option A. No fourth HTTP endpoint will be added. The complete original request remains in ingest.ingestion_batch.raw_payload and is verified byte-for-byte by integration tests using direct SQL against the isolated test database. The HTTP API remains the three endpoints in §6.1–§6.3. Raw-record GET returns exact individual record bytes only.

### 17.2 Exact raw-record byte boundaries

For each object in the top-level records array, preserve the byte interval beginning at its opening { token and ending immediately after its matching closing } token. Include internal whitespace, escapes, nested values and multibyte UTF-8; exclude whitespace before/after the object and the comma separator. Use UTF-8 byte offsets from Utf8JsonReader, never character offsets or parsed-and-reserialised JSON.

Validate the entire request as well-formed UTF-8 before tokenisation and reject a BOM. Require RFC 8259 JSON: comments and trailing commas are invalid; trailing JSON whitespace is permitted and remains in the complete request bytes. Require exactly one root object. Reject trailing non-whitespace, a second root and duplicate envelope-level property names. Record-object interiors remain opaque at Phase 2; their property names are not interpreted or deduplicated.

### 17.3 Exact transport boundaries

- Stream and count bytes; accept 1,048,576 bytes and reject byte 1,048,577. Do not unbounded-buffer before checking.
- Configure Kestrel's server request-body limit above the application limit as a safety ceiling so the application counter can return stable 413 ProblemDetails. Verify with real Kestrel, including chunked transfer; TestServer alone is insufficient.
- Accept 1–500 record objects; reject zero and 501.
- MaxDepth 32 counts the root envelope object as depth 1.
- UUID values must use canonical hyphenated 8-4-4-4-12 hexadecimal form; reject braces, whitespace and unhyphenated forms.
- schemaVersion must exactly equal the string 1.0.
- submittedAt must be an ISO-8601 date-time with explicit Z or numeric +/-hh:mm offset. Reject date-only and offset-less timestamps. Store the parsed instant in PostgreSQL TIMESTAMPTZ at microsecond precision; the complete original request bytes remain authoritative evidence of the exact submitted representation and precision.
- Unknown top-level envelope properties are tolerated, ignored by the Phase 2 parser and retained in the complete original request bytes.

### 17.4 HTTP retrieval and error contracts

POST 201 and 200 responses return the same JSON receipt representation as receipt GET. The receipt fields are ingestionBatchId, sourceCode, sourceBatchId, schemaVersion, submittedAt, receivedAt, recordCount, receiptStatus and payloadSha256. receiptStatus is always RECEIVED. payloadSha256 is the lowercase 64-character hexadecimal SHA-256 digest of the complete original request bytes. The 200 repeat response returns the original receipt, including its original receivedAt and digest. Raw-record GET returns stored bytes unchanged with Content-Type application/json and X-Payload-SHA256 containing 64 lowercase hexadecimal characters for that individual record. Do not add a newline or reserialise the body.

Retrieval errors: malformed GUID, non-integer ordinal or negative ordinal is 400 invalid_request; absent batch is 404 batch_not_found; absent ordinal within an existing batch is 404 record_not_found.

POST error precedence: (1) loopback-only route guard (403 local_only_access_denied); (2) media type/charset 415; (3) streamed size 413; (4) source lookup 404/409; (5) UTF-8/JSON/envelope 400; (6) changed bytes for an existing batch identity 409; (7) persistence unavailable 503; (8) unexpected fault 500 internal_error. Accept application/json with no charset parameter or with charset=utf-8 (case-insensitive charset token/value); reject every other charset with 415 unsupported_media_type. Depth overflow, an empty records array and more than 500 records return 400 invalid_request. Inactive source is rejected before repeat comparison, including an otherwise byte-identical repeat. Correlation response header is X-Correlation-ID. Accept a supplied value only if 1–64 ASCII characters match [A-Za-z0-9._-]; otherwise generate a server UUID. Never return exception messages, stack traces, SQL text, parameter values, PostgresException.Detail or connection details. Npgsql parameter logging remains disabled.

### 17.5 Proposed Phase 2 data dictionary

UUID primary keys are generated by the application; no PostgreSQL UUID extension is required. Timestamp columns use TIMESTAMPTZ and application timestamps are UTC.

ref.source_system:
- source_system_id UUID NOT NULL PRIMARY KEY, application-supplied.
- source_code VARCHAR(64) NOT NULL UNIQUE; CHECK regex ^[a-z0-9][a-z0-9_-]{0,63}$; exact-match routing with no case folding or trimming.
- display_name VARCHAR(128) NOT NULL.
- status VARCHAR(8) NOT NULL; CHECK ACTIVE or INACTIVE.
- created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP.

ingest.ingestion_batch:
- ingestion_batch_id UUID NOT NULL PRIMARY KEY, application-supplied.
- source_system_id UUID NOT NULL REFERENCES ref.source_system ON DELETE RESTRICT.
- source_batch_id UUID NOT NULL, source-provided.
- schema_version VARCHAR(32) NOT NULL; exact supported value 1.0 in Phase 2.
- submitted_at TIMESTAMPTZ NOT NULL.
- received_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP.
- record_count INTEGER NOT NULL CHECK BETWEEN 1 AND 500.
- receipt_status VARCHAR(8) NOT NULL DEFAULT RECEIVED CHECK equals RECEIVED.
- raw_payload BYTEA NOT NULL; complete original request.
- payload_sha256 BYTEA NOT NULL; exactly 32 bytes and CHECK equals SHA-256(raw_payload).
- UNIQUE(source_system_id, source_batch_id).

ingest.raw_record:
- raw_record_id UUID NOT NULL PRIMARY KEY, application-supplied.
- ingestion_batch_id UUID NOT NULL REFERENCES ingest.ingestion_batch ON DELETE RESTRICT.
- record_ordinal INTEGER NOT NULL CHECK BETWEEN 0 AND 499; zero-based.
- raw_payload BYTEA NOT NULL; exact record-object byte interval.
- payload_sha256 BYTEA NOT NULL; exactly 32 bytes and CHECK equals SHA-256(raw_payload).
- UNIQUE(ingestion_batch_id, record_ordinal).

Only primary-key and the two unique-constraint indexes are proposed. Do not add speculative indexes. Foreign keys use RESTRICT, never CASCADE. There is no source or batch deletion API. Application persistence exposes no update/delete operation for raw evidence. Database immutability triggers are not included unless targeted review identifies a concrete need and the Product Owner approves them.

Claude's targeted confirmation tested the proposed SQL on a conda-forge PostgreSQL 18.7 server build (not the repository's postgres:18.7 Docker image), applying the literal 0001 and proposed 0002 SQL with psql. It reported successful SHA-256 checks, constraints, seed, concurrency, limits and rollback. This is server-version evidence, not verification of the Docker image, DbUp, Npgsql, Dapper or AtlasBank application integration. Those integration checks remain implementation-stage acceptance evidence. If the pinned image or DbUp behaves differently, stop and report the exact error and compatible alternative; do not silently weaken the integrity requirement.

### 17.6 Migration and seed plan

- Preserve 0001_foundation_technical_probe.sql unchanged.
- Add ordered DbUp migration 0002_phase2_ingestion.sql after 0001.
- Create schemas ref and ingest if absent. Do not alter atlasbank_system or public.schema_versions.
- Create the three tables and all primary, unique, foreign-key and CHECK constraints in §17.5.
- Seed one deterministic local synthetic source through the migration: UUID 00000000-0000-0000-0000-000000000001, source code synthetic-demo, display name Synthetic Demo Source, status ACTIVE. No public registration endpoint.
- Tests needing other active/inactive sources create them with direct SQL in isolated test databases.
- Confirm migration, sha256(bytea), RESTRICT, uniqueness and rollback behaviour on the repository's PostgreSQL 18.7 container before treating the plan as verified.

### 17.7 Atomicity, concurrency and layer responsibilities

Use READ COMMITTED. Insert the batch first with INSERT ... ON CONFLICT (source_system_id, source_batch_id) DO NOTHING RETURNING. If inserted, insert all raw records and commit once. If no row is returned, select the winning row in the same transaction, compare digest and then exact bytes. The unique constraint is the concurrency authority. A failure inserting any raw record rolls back the batch and all records.

Api owns loopback route guard, media/charset checks, bounded streaming read, correlation header and ProblemDetails mapping. Application owns strict envelope parsing, byte extraction and one persistence port, using BCL System.Text.Json only. Infrastructure owns Npgsql/Dapper SQL, one explicit PostgreSQL transaction and migrations. Domain receives no new transaction model or financial validation concepts in Phase 2.

### 17.8 Additional acceptance evidence

- Prove exact 1,048,576/1,048,577-byte and 500/501-record boundaries through real Kestrel, including chunked requests.
- Prove depth 32 accepted and 33 rejected; root counts as depth 1.
- Prove invalid UTF-8, BOM, duplicate envelope keys, comments, trailing commas, multiple roots and trailing non-whitespace are rejected; prove depth overflow, empty records and 501 records return 400 invalid_request.
- Prove accepted media types are application/json with no charset or charset=utf-8; other charset values return 415 unsupported_media_type.
- Prove receipt POST 201/200 JSON bodies equal receipt GET representation and include the complete-request payloadSha256; prove raw-record GET exposes its own digest header.
- Prove submittedAt persistence uses TIMESTAMPTZ microsecond precision while raw_payload retains the exact original timestamp bytes.
- Prove record slices preserve whitespace, escaped characters, nested structures and multibyte UTF-8.
- Inject a failure on the Nth raw-record insert in the isolated test DB and verify zero batch and zero records remain.
- Prove local-only rejection using real Kestrel with a deliberate host URL override and a non-loopback network address available on the test machine; do not rely only on TestServer. The rejected request returns 403 local_only_access_denied.
- Prove AC-18 with a route-table assertion that no source/batch/raw-record update or delete HTTP routes exist, and a targeted Infrastructure SQL review/test that no UPDATE or DELETE statements target ref.source_system, ingest.ingestion_batch or ingest.raw_record. Normal restart/volume-preservation evidence remains separate.
- Prove normal stop/start and API restart preserve the database volume. Document destructive reset in README; never run it as part of ordinary tests.
- Prove no HTTP route retrieves the complete original request; integration tests use direct SQL only.


## 18. Product Owner design-freeze approval — 2026-12-24

**Decision: APPROVED — DESIGN FROZEN.** The Product Owner approved the Phase 2 Transaction Ingestion and Provenance design after verification that the two Markdown formatting defects had been corrected and the response, charset, loopback, validation and timestamp contract clarifications were incorporated in Sections 17.2–17.8. Claude's targeted independent confirmation found no remaining blockers or Product Owner decisions.

This approval freezes the documented Phase 2 design baseline. Any material change requires the established Product Owner decision/change procedure and corresponding documentation update. It does not authorise implementation. Phase 2 implementation remains NOT STARTED and NOT AUTHORISED until a separate, bounded implementation assignment is explicitly approved.
