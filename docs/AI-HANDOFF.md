# AI Handoff — AtlasBank

**Last updated:** 2026-12-24  
**Maintainer:** ChatGPT — Primary AI  
**Repository:** https://github.com/obakengshepherd/ATLASBANK-DISTRIBUTED-DATA-PLATFORM  
**Branch:** `main`

This is the living coordination record. It reports verified repository state, active ownership, accepted evidence and the next authorised action. The latest verified GitHub `main` commit is authoritative.

## 1. Verified repository state

| Item | Status | Evidence |
|---|---|---|
| Branch | `main` | Verified repository branch |
| Current baseline before this documentation synchronisation | `3073cbf9072e712c3d1f61fb31198bdc99299c07` | GitHub main at start of this work |
| Phase 0 — Foundation and domain design | ACCEPTED | Product Owner acceptance recorded in project documentation |
| Phase 1 — Repository and technical foundation | ACCEPTED — IMPLEMENTED AND VERIFIED | Product Owner formally accepted all 13 Phase 1 acceptance criteria |
| Phase 2 — Transaction Ingestion | IN PROGRESS — DESIGN AND SPECIFICATION | D1–D8 and PD-1 approved; targeted independent confirmation and design-freeze gate remain |
| Phase 2 implementation | NOT STARTED / NOT AUTHORISED | No Phase 2 business schema, ingestion endpoint or raw-ingestion implementation is approved yet |

## 2. Phase 1 accepted technical baseline

- Four application projects: `AtlasBank.Api`, `AtlasBank.Application`, `AtlasBank.Domain`, and `AtlasBank.Infrastructure`.
- Two test projects: `AtlasBank.UnitTests` and `AtlasBank.IntegrationTests`.
- C# / .NET 10 and ASP.NET Core.
- PostgreSQL 18.7 local Docker Compose service with persistent named volume.
- Npgsql and Dapper with explicit parameterised SQL.
- DbUp SQL migrations and migration journal.
- xUnit unit and integration testing.
- Secret-safe local configuration.
- Liveness and database-readiness diagnostics.
- One four-project layered monolith; no microservices or broker dependencies.

## 3. Phase 1 acceptance evidence

- Restore succeeded.
- Build succeeded with zero warnings and zero errors.
- PostgreSQL 18.7 Compose service became healthy.
- DbUp technical migration applied successfully; a repeated run was a no-op.
- Liveness returned HTTP 200 independently of PostgreSQL.
- Readiness returned HTTP 200 when PostgreSQL was reachable and HTTP 503 when unavailable.
- Six unit tests and seven integration tests passed — thirteen total.
- README setup and operating instructions were completed.
- Product Owner audit accepted P1-AC-01 through P1-AC-13.
- Phase 1 was formally accepted and closed.

The Phase 1 acceptance commit was `15d48b060c455e49765fd6a2d4bbf993adada953`. The subsequent design-review baseline was `b721b45b9ab50da0f0ad51744f44796935089d80`.

## 4. Phase 2 objective and scope

Receive synthetic source batches and preserve exactly what arrived and its provenance. The authoritative specification is:

`docs/engineering/ATB-P2-INGESTION-DESIGN-001.md`

The Product Owner has approved all eight design decisions:

| Decision | Approved position |
|---|---|
| D1 — Source registration | Controlled seed/configuration; no public registration API |
| D2 — Receipt atomicity | Entire batch and raw records persist together or none persist |
| D3 — Repeat submission | Same source + source batch ID + identical complete request bytes returns original receipt; changed bytes return 409 |
| D4 — Raw preservation | Preserve complete request bytes and exact individual record bytes; SHA-256 fingerprints |
| D5 — Limits | UTF-8 JSON; 1 MiB; 500 records; nesting depth 32; non-empty batch |
| D6 — Execution | Synchronous transport checks and DB receipt; no background worker |
| D7 — Security | Source code identifies namespace but is not authentication; local-only intake |
| D8 — Retention | Indefinite local synthetic DB retention until explicit local DB reset; no automatic expiry or deletion API |

### Approved API and identity contract

- Submit: `POST /api/v1/sources/{sourceCode}/batches`.
- Receipt query: `GET /api/v1/ingestion/batches/{ingestionBatchId}`.
- Raw record query: `GET /api/v1/ingestion/batches/{ingestionBatchId}/records/{recordOrdinal}`.
- Source supplies a UUID source batch ID; AtlasBank generates its own ingestion batch UUID.
- Unique identity: `(source_system_id, source_batch_id)`.
- New receipt returns 201; byte-identical repeat returns 200 with the original receipt; conflicting reuse returns 409.
- Receipt means received/preserved only — never validated, accepted, authorised, settled or reconciled.
- Transaction-level identity/idempotency and domain validation are out of scope.

### Physical design proposal to be specified

- `ref.source_system`: registered source identity and active/inactive state.
- `ingest.ingestion_batch`: source relationship, source batch identity, schema version, timestamps, receipt status, original request bytes and fingerprint.
- `ingest.raw_record`: batch relationship, record ordinal, exact raw record bytes and fingerprint.
- Foreign keys, uniqueness, digest-length and receipt-status constraints.
- Atomic transaction across batch and raw-record persistence.

These are design targets, not implemented tables. Final physical details must be frozen in the design specification before implementation.

## 5. Phase 2 implementation exclusions

- Domain validation and normalisation.
- Transaction-level identity and idempotency.
- Accepted financial transaction persistence.
- Authorisation, settlement or payment execution.
- Processing lifecycle and retry engine.
- Reconciliation and reporting.
- Real bank integrations or customer data.
- Public source registration or non-local exposure without a separate security decision.

## 6. Retention and local data safeguards

Raw batch and raw-record payloads, fingerprints and receipt metadata are retained indefinitely in the local synthetic development database until explicit local database reset. No automatic expiry, scheduled cleanup, background deletion or API deletion is permitted. Routine development must preserve the existing PostgreSQL persistent volume. This decision does not authorise indefinite retention of real customer or production financial data.

## 7. FNEOS ownership and workflow

- Product Owner: final authority over scope, material decisions and acceptance.
- ChatGPT: Primary AI Architect, documentation owner, handoff owner, review and integration coordinator.
- Claude: Specialist reviewer/engineer, restricted to exact assigned code files during an authorised implementation assignment.
- Product Owner + VS Code: local assembly, execution and provision of actual verification evidence.
- One active implementation stream; no branch-based workflow unless explicitly authorised.
- Claude does not edit documentation, commit, push, merge or create branches.
- Mandatory return/alignment checkpoint after specialist work and local assembly, before the next assignment.
- No claim of implementation or test success without actual evidence.

## 8. Independent design review received

**Task:** ATB-P2-DESIGN-REVIEW-001  
**Reviewer:** Claude — Specialist AI  
**Reviewed baseline:** b721b45b9ab50da0f0ad51744f44796935089d80  
**Verdict:** NOT READY — three documentation blockers; D1–D8 remain coherent and do not need reopening.

Blocking findings:
- B-1 — Retrieval ambiguity: resolved by Product Owner decision AB-P2-PD-1, Option A. No full-request HTTP endpoint; integration tests compare database raw_payload directly with submitted bytes.
- B-2 — Byte-level evidence: strict UTF-8, BOM, JSON root, duplicate envelope property, record byte interval, UUID, timestamp and exact limit rules are now documented for targeted confirmation.
- B-3 — Data dictionary/migration plan: proposed physical dictionary, constraints, migration ordering, seed strategy and PostgreSQL 18.7 verification gate are documented for targeted confirmation.

Non-blocking N-1 through N-10 have been incorporated where appropriate, including exact boundary tests, error precedence, READ COMMITTED concurrency, privacy-safe errors, layer responsibilities, local-only enforcement, acceptance evidence and explicit reset documentation. Optional database immutability triggers have not been silently adopted.

## 9. Targeted confirmation received

Claude completed ATB-P2-DESIGN-CONFIRM-001 read-only against `285a822366b0dc7a377cd8ded44e9ed278d2837d`.

- B-1 retrieval ambiguity: RESOLVED.
- B-2 byte-level evidence: RESOLVED.
- B-3 data dictionary/migration plan: RESOLVED for design freeze.
- Remaining blockers: none.
- Remaining Product Owner decisions: none.
- Verdict: READY FOR PRODUCT OWNER DESIGN-FREEZE REVIEW.

Claude additionally tested the proposed SQL against a conda-forge PostgreSQL 18.7 server build using psql, including the transcribed 0001 and proposed 0002 SQL. It did not test the repository Docker image, DbUp, Npgsql, Dapper or AtlasBank application code. Those remain implementation-stage integration checks. Two Markdown formatting defects and minor contract clarifications were identified for correction before freeze review.

## 10. Alignment checkpoint and next authorised action

The targeted confirmation has been received and the two Markdown formatting defects have been corrected. The requested response, charset, loopback, validation and timestamp clarifications have been incorporated. The latest verified main commit is recorded in the repository state.

**Next action:** Present the complete Phase 2 specification to the Product Owner for explicit design-freeze review and approval. Phase 2 implementation remains NOT STARTED and NOT AUTHORISED until the Product Owner approves design freeze and separately authorises a bounded implementation assignment.
