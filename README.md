# AtlasBank — Distributed Data Platform

**Status:** Phase 0 ACCEPTED; Phase 1 ACCEPTED - technical foundation; Phase 2 DESIGN FROZEN - implementation not authorised
**Project type:** Synthetic financial data engineering portfolio system  
**Primary specialisation:** Data Engineering

AtlasBank is a portfolio project for demonstrating a reliable financial-data engineering platform using synthetic data. It is designed to preserve and validate incoming records, apply controlled processing and idempotency rules, persist accepted transactions, support reconciliation, and produce currency-aware operational and analytical outputs.

AtlasBank is a synthetic-data engineering demonstrator, not a production banking system. It does not connect to real financial institutions or process real payments.

Phase 1 establishes only the technical foundation: a C#/.NET 10 ASP.NET Core application, a PostgreSQL-backed layered monolith, DbUp migrations, health diagnostics, and unit/integration test projects. It does not implement transaction ingestion, validation rules, idempotency, reconciliation, reporting, or business transaction processing.

## Technology and architecture

- C# and .NET 10.0
- ASP.NET Core
- PostgreSQL 18.x
- Npgsql for PostgreSQL access
- Dapper for explicit SQL
- DbUp with the PostgreSQL provider for migrations
- xUnit unit and integration test projects
- Docker Compose for the local PostgreSQL service

The approved solution is a layered monolith:

```text
src/
  AtlasBank.Api/
  AtlasBank.Application/
  AtlasBank.Domain/
  AtlasBank.Infrastructure/
tests/
  AtlasBank.UnitTests/
  AtlasBank.IntegrationTests/
database/
  migrations/
```

The API is the composition root. Application depends on Domain; Infrastructure implements application-facing database concerns and depends on Application and Domain. Domain remains independent of ASP.NET Core and infrastructure packages.

## Why this project exists

The project demonstrates practical data engineering and backend engineering capability through a coherent financial-data workflow. Its emphasis is on correctness, traceability, data integrity, recoverability, and explainable engineering decisions—not on infrastructure complexity for its own sake.

## Intended capabilities

- Ingest synthetic financial transaction records and batches.
- Preserve incoming records and their source context.
- Validate and normalise transaction data.
- Distinguish repeat submissions, duplicate records, and conflicting identities.
- Apply idempotent processing and reliable persistence.
- Record rejection reasons, processing attempts, and lifecycle history.
- Reconcile platform records against synthetic source records.
- Produce reports that keep currencies separate unless an explicit conversion basis is defined.
- Expose useful operational status, failure, and audit information.

These are intended capabilities, not claims that the functionality has already been implemented.

## Domain guardrails

- Ingestion is not settlement.
- Validation is not authorisation.
- Persistence is not reconciliation.
- Duplicate detection is not the same as idempotency.
- A technically successful processing attempt does not necessarily mean a business transaction succeeded.
- Monetary values use exact decimal representations; binary floating-point is not suitable for authoritative money amounts.
- Amounts in different currencies must not be summed as though they were one currency.
- Original input and the reasons for processing decisions must remain traceable.

## Prerequisites

- .NET SDK `10.0.100` or a compatible SDK selected by the repository `global.json`
- Docker Desktop with the Docker Engine running
- Docker Compose v2 or the current Docker Compose plugin

Verify the installed tools from a PowerShell prompt in the repository root:

```powershell
dotnet --list-sdks
dotnet --info
docker --version
docker compose version
```

The repository pins `10.0.100` in `global.json` and uses `rollForward: latestFeature`, so a compatible later .NET 10 SDK may be selected. PostgreSQL is pinned to the `postgres:18.7` Docker image.

## Initial setup

Clone or open the repository, then run commands from the repository root.

Copy the local environment example:

```powershell
Copy-Item .env.example .env
```

Edit `.env` and replace `POSTGRES_PASSWORD` with a password for local use only. `.env` is ignored by Git. `.env.example` is committed and contains placeholders only. Never publish real credentials.

The local Compose placeholders are:

```text
POSTGRES_DB=atlasbank
POSTGRES_USER=atlasbank
POSTGRES_PASSWORD=<local-only-placeholder>
POSTGRES_HOST_PORT=5433
```

The repository `.gitignore` excludes `.env`, other `.env.*` files except `.env.example`, secret JSON files, and local appsettings overrides.

The application connection string can be supplied through .NET User Secrets or the environment. The repository also defines a stable local API/User-Secrets ID for the API and integration-test projects.

Configure a connection string for the API and integration tests:

```powershell
dotnet user-secrets set "ConnectionStrings:AtlasBank" "Host=127.0.0.1;Port=5433;Database=atlasbank;Username=atlasbank;Password=<your-local-password>" --project src/AtlasBank.Api/AtlasBank.Api.csproj
```

Replace `<your-local-password>` with the value you set for `POSTGRES_PASSWORD` in `.env`. Do not put a real password in committed documentation or source files.

## PostgreSQL

Start only the PostgreSQL service:

```powershell
docker compose up -d postgres
```

Check status and health:

```powershell
docker compose ps
docker inspect atlasbank-postgres-1 --format "{{.State.Health.Status}}"
```

The verified local configuration is:

- Image: `postgres:18.7`
- Host: `127.0.0.1`
- Host port: `5433`
- Container port: `5432`
- Database: `atlasbank`
- User: `atlasbank`
- Named volume: `atlasbank_pgdata`

The named volume preserves database data across container restarts.

Stop PostgreSQL without deleting the named volume:

```powershell
docker compose stop postgres
```

Restart it later with:

```powershell
docker compose start postgres
```

### Explicit destructive local database reset (D8)

A reset permanently deletes all local AtlasBank database data, including synthetic raw payloads, records, receipts and the migration journal. It is not part of normal development, testing, troubleshooting or application restart.

Only when you deliberately intend to discard the entire local database:
1. Stop the API process and confirm you are in the AtlasBank repository root and using the intended Compose project.
2. Confirm that all data in the local atlasbank_pgdata volume may be destroyed.
3. Run the destructive command:

```powershell
docker compose down -v
```

4. Recreate PostgreSQL and its volume:

```powershell
docker compose up -d postgres
```

5. Start the API so DbUp migrations run again.

Do not run docker compose down -v as a routine stop command. Ordinary docker compose stop/start and API restarts preserve the named volume.

Do not use `docker compose down -v`, `docker volume rm`, or other volume-deletion commands for normal development.

## Restore and build

Restore the complete solution:

```powershell
dotnet restore
```

Build the restored solution:

```powershell
dotnet build --no-restore
```

A successful Phase 1 build is expected to restore and compile the four application projects and two test projects with warnings-as-errors enabled for normal compiler warnings.

## Database migrations

DbUp applies repository SQL scripts automatically when the API starts, before ASP.NET Core begins accepting requests. The startup behavior is controlled by `Database:ApplyMigrationsOnStartup`, which defaults to `true` in `appsettings.json`.

The migration implementation:

- Loads scripts embedded from `database/migrations/*.sql`
- Uses the PostgreSQL DbUp provider
- Orders scripts by their repository names
- Applies each script in its own transaction
- Records applied scripts in `public.schema_versions`
- Runs migration scripts again as a no-op when no new script is pending
- Exits startup with a migration error if migration or connectivity fails

The Phase 1 migration is [database/migrations/0001_foundation_technical_probe.sql](database/migrations/0001_foundation_technical_probe.sql). It contains only a technical probe schema/table and DbUp journal data; it does not create business tables.

Migrations run through API startup. There is no standalone migration command in this repository.

After PostgreSQL is running and the API has started once, verify migration state using:

```powershell
docker exec atlasbank-postgres-1 psql -U atlasbank -d atlasbank -tAc "SELECT count(*) FROM public.schema_versions; SELECT count(*) FROM atlasbank_system.foundation_probe;"
```

The expected result is `1` for each count with the current migration set. Restarting the API should leave the migration unchanged and report that no migrations are pending.

## Run the API

Start the API with the local database and User Secrets:

```powershell
dotnet run --project src/AtlasBank.Api/AtlasBank.Api.csproj
```

The launch profile uses `http://localhost:5080`. The API can also be started explicitly:

```powershell
dotnet run --project src/AtlasBank.Api/AtlasBank.Api.csproj --urls http://127.0.0.1:5080
```

Migration execution occurs during startup. Startup fails instead of serving traffic if the database is unreachable or migration execution fails.

Check liveness:

```powershell
curl.exe -i http://127.0.0.1:5080/health/live
```

Check readiness:

```powershell
curl.exe -i http://127.0.0.1:5080/health/ready
```

Liveness has no database dependency and returns HTTP `200 Healthy` while the ASP.NET Core process is running.

Readiness checks PostgreSQL connectivity:

- HTTP `200 Healthy` when PostgreSQL is reachable
- HTTP `503 Unhealthy` when PostgreSQL is unreachable

Health responses do not include connection strings, credentials or stack traces.

## Testing

Unit tests:

```powershell
dotnet test tests/AtlasBank.UnitTests/AtlasBank.UnitTests.csproj
```

Unit tests do not require Docker or PostgreSQL.

Integration tests require PostgreSQL to be running and require the server connection string. Configure it in PowerShell with the environment variable name used by .NET configuration:

```powershell
$env:ConnectionStrings__AtlasBank="Host=127.0.0.1;Port=5433;Database=atlasbank;Username=atlasbank;Password=<your-local-password>"
```

Replace `<your-local-password>` with the local password matching `.env`. This variable is not a committed secret.

Run integration tests:

```powershell
dotnet test tests/AtlasBank.IntegrationTests/AtlasBank.IntegrationTests.csproj
```

The integration-test fixture also supports the equivalent .NET User Secrets key `ConnectionStrings:AtlasBank`, shared through the integration-test User-Secrets ID. The environment variable takes precedence through the test configuration.

Integration tests create uniquely named temporary databases, run migration and connectivity checks against PostgreSQL 18, exercise the API health endpoints, and drop each temporary database afterward. They require PostgreSQL and its configured login to have database-creation permission.

Run the complete solution test suite with the integration connection configured:

```powershell
$env:ConnectionStrings__AtlasBank="Host=127.0.0.1;Port=5433;Database=atlasbank;Username=atlasbank;Password=<your-local-password>"
dotnet test
```

The full-solution command runs both unit and integration test projects.

## Troubleshooting

### Missing .NET SDK

If `dotnet restore` reports that SDK `10.0.100` or a compatible .NET 10 SDK is unavailable, install the required .NET 10 SDK and rerun `dotnet --info`. `global.json` is located at the repository root.

### Docker Desktop is not running

If Compose reports that the Docker pipe or engine is unavailable:

1. Start Docker Desktop.
2. Wait until the Docker engine is ready.
3. Verify with `docker info`.
4. Retry `docker compose up -d postgres`.

### PostgreSQL is not healthy

Check:

```powershell
docker compose ps
docker compose logs postgres
docker inspect atlasbank-postgres-1 --format "{{.State.Health.Status}}"
```

Do not delete the named volume as a first response. Diagnose credentials, startup logs and port usage before changing local configuration.

### Missing connection-string configuration

API startup and integration tests require `ConnectionStrings:AtlasBank`. Supply it with either:

- .NET User Secrets for the API
- `ConnectionStrings__AtlasBank` in the environment for API/test processes

If integration tests report that configuration is missing, set the environment variable in the same PowerShell process that runs `dotnet test`.

### Port conflicts

PostgreSQL is configured to bind host port `5433` on `127.0.0.1`. If `5433` is occupied, change `POSTGRES_HOST_PORT` in the local `.env` and use the same host port in the `ConnectionStrings__AtlasBank` value. Do not publish PostgreSQL beyond the loopback address.

## Current implementation status

Phase 0 is ACCEPTED. Phase 1 is ACCEPTED as the technical foundation. Phase 2 design is ACCEPTED and FROZEN; implementation is NOT STARTED and NOT AUTHORISED.

Transaction ingestion and later-phase business functionality have not been implemented. Formal acceptance and implementation of later phases remain subject to their own authorisation gates.

## Documentation map

| Document | Purpose |
|---|---|
| [Project Charter](docs/PROJECT_CHARTER.md) | Purpose, stakeholders, scope, governance, and success |
| [Requirements](docs/REQUIREMENTS.md) | Business, functional, non-functional, and constraint requirements |
| [Domain Model](docs/DOMAIN_MODEL.md) | Domain language, conceptual entities, rules, and invariants |
| [Architecture](docs/ARCHITECTURE.md) | Approved technical foundation, boundaries, technology, and key decisions |
| [Implementation Roadmap](docs/IMPLEMENTATION_ROADMAP.md) | High-level phases, dependencies, and verification gates |
| [Phase Delivery Plan](docs/roadmap/PHASE-DELIVERY-PLAN.md) | Detailed delivery objectives, design gates, outputs, and acceptance evidence for Phases 0–8 |
| [Data Model Strategy](docs/database/DATA-MODEL-STRATEGY.md) | Conceptual relational relationships, integrity principles, and phase ownership |
| [Phase 1 Specification](docs/engineering/ATB-P1-FOUNDATION-001.md) | Accepted technical foundation specification |
| [Phase 2 Ingestion Design](docs/engineering/ATB-P2-INGESTION-DESIGN-001.md) | Phase 2 transport, raw-preservation, data dictionary and migration design; frozen, with implementation separately gated |
| [Implementation Log](docs/engineering/IMPLEMENTATION-LOG.md) | Evidence-based record of actual engineering activity and verification |
| [Acceptance Criteria](docs/ACCEPTANCE_CRITERIA.md) | Observable conditions for accepting project capabilities |
| [AI Collaboration](docs/AI-COLLABORATION.md) | FNEOS roles, three-stage workflow, ownership, and review rules |
| [Decision Register](docs/DECISIONS.md) | Accepted decisions, proposals, approvals, and superseded arrangements |
| [AI Handoff](docs/AI-HANDOFF.md) | Current verified coordination state, assignments, and next authorised action |

## Project status

Phase 0 is ACCEPTED. Phase 1 is ACCEPTED as the technical foundation. Phase 2 design is ACCEPTED and FROZEN. Transaction ingestion has not yet been implemented; implementation requires separate explicit authorisation.

See [docs/IMPLEMENTATION_ROADMAP.md](docs/IMPLEMENTATION_ROADMAP.md) for milestone status and [the detailed phase delivery plan](docs/roadmap/PHASE-DELIVERY-PLAN.md) for the complete Phase 0–8 execution baseline.

## Working principles

1. Prefer correctness and clarity over unnecessary complexity.
2. Preserve data provenance and make processing decisions explainable.
3. Design for failure, retries, and safe reprocessing.
4. Make important integrity rules enforceable and testable.
5. Keep documentation aligned with the actual repository state.
6. Never describe planned or unverified capabilities as implemented.
7. Follow the mandatory three-stage FNEOS workflow documented in [AI Collaboration](docs/AI-COLLABORATION.md).
