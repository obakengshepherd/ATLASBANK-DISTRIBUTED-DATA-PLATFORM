# AI Handoff — AtlasBank

**Last updated:** 2026-12-15
**Maintainer:** ChatGPT — Primary AI
**Repository:** https://github.com/obakengshepherd/ATLASBANK-DISTRIBUTED-DATA-PLATFORM
**Branch:** `main`

This is the living coordination record. It reports the verified repository state, active ownership, accepted evidence and the next authorised action.

## 1. Verified repository state

| Item | Status | Evidence |
|---|---|---|
| Branch | `main` | Current repository branch |
| Phase 0 — Foundation and domain design | ACCEPTED | Product Owner accepted the foundation documentation |
| Phase 1 — Repository and Technical Foundation | ACCEPTED — TECHNICAL FOUNDATION | Product Owner formally accepted Phase 1 |
| Accepted Phase 1 commit | VERIFIED | `15d48b060c455e49765fd6a2d4bbf993adada953` — `feat(atlasbank): establish phase 1 technical foundation` |
| Phase 2 — Transaction Ingestion | IN PROGRESS — DESIGN AND SPECIFICATION | Current planning and design phase only |
| Phase 2 implementation | NOT STARTED | No application code, database schema, API endpoint or business functionality implemented |

## 2. Phase 1 technical baseline

- Four application projects: `AtlasBank.Api`, `AtlasBank.Application`, `AtlasBank.Domain` and `AtlasBank.Infrastructure`.
- Two test projects: `AtlasBank.UnitTests` and `AtlasBank.IntegrationTests`.
- C# and .NET 10.
- ASP.NET Core.
- PostgreSQL 18.7.
- Npgsql and Dapper for explicit SQL/database access.
- DbUp PostgreSQL migrations.
- Docker Compose for the local PostgreSQL service.
- xUnit unit and integration testing.
- Secret-safe local configuration using environment variables and .NET User Secrets.
- Liveness and database-readiness diagnostics.
- A four-project layered monolith with no microservices or broker dependencies.

## 3. Phase 1 evidence

- Restore succeeded.
- Build succeeded with zero warnings and zero errors.
- PostgreSQL 18.7 Docker Compose service became healthy.
- The DbUp technical migration applied successfully.
- A repeated migration execution was a no-op.
- Liveness returned HTTP 200 independently of PostgreSQL.
- Readiness returned HTTP 200 when PostgreSQL was reachable and HTTP 503 when unavailable.
- Six unit tests passed.
- Seven integration tests passed.
- Thirteen total tests passed.
- Repository and pre-commit security/audit review was completed.
- README setup and operating instructions were completed.
- Product Owner formally accepted Phase 1.

The accepted commit is:

`15d48b060c455e49765fd6a2d4bbf993adada953`

## 4. Preserved project foundation

- Synthetic financial transaction data engineering portfolio system; not a real banking or payment platform.
- Initial architecture: layered monolith.
- Ingestion is not settlement.
- Validation is not authorisation.
- Persistence is not reconciliation.
- Duplicate detection is not idempotency.
- Technical success is not necessarily business success.
- Monetary values require exact decimal representation and explicit currency.
- Different currencies must not be silently aggregated.
- Source provenance, original input, rejection reasons and material processing history must remain traceable.

## 5. Current Phase 2 objective

Receive synthetic source batches and preserve the original submitted records and provenance.

The design scope covers:

- Source registration and source namespace.
- Batch and request identity.
- Payload format and versioning.
- Request size and record-count limits.
- Atomic versus partial batch receipt semantics.
- Raw payload representation and preservation.
- Payload inspection and access policy.
- Repeated batch submission behaviour.

## 6. Phase 2 exclusions

- Domain validation and normalisation.
- Idempotency and transaction conflict resolution.
- Accepted financial transaction persistence.
- Processing lifecycle and retry engine.
- Reconciliation.
- Reporting.
- Real bank integrations or payment execution.

These remain excluded until their own authorised phase or bounded design gate.

## 7. FNEOS ownership

- ChatGPT owns architecture, documentation and repository integration.
- Claude receives bounded specialist engineering assignments only.
- Product Owner controls local assembly, execution and acceptance.
- One active implementation stream.
- No branch or pull-request workflow unless explicitly authorised.
- Claude does not commit or push to `main`.
- Product Owner acceptance is required for phase closure.

## 8. Next authorised action

Prepare `ATB-P2-INGESTION-DESIGN-001` — Phase 2 source, batch and raw-ingestion design specification.

This is a design-specification action only. Claude has not received an implementation assignment, and Phase 2 implementation has not begun.
