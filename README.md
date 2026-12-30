# AtlasBank

AtlasBank is a small .NET financial data engineering platform for receiving synthetic transaction batches, validating and storing them in PostgreSQL, reconciling them against independent reference data, and reporting matched totals. It demonstrates core data integrity and reconciliation workflows without connecting to real financial institutions or executing payments.

## Core capabilities

- Accept and validate transaction batches over HTTP.
- Persist batches and transaction records atomically.
- Enforce source-scoped transaction identity and database integrity rules.
- Store independent reference transactions in PostgreSQL.
- Classify reconciliation outcomes and identify differing attributes.
- Return traceable reconciliation results and read-only reports with totals grouped by currency.
- Expose application health and database readiness checks.

## Technology stack

- C# and ASP.NET Core on .NET 10
- PostgreSQL with Npgsql and Dapper
- DbUp for embedded SQL migrations
- xUnit for automated tests
- Docker Compose for local PostgreSQL

## Architecture and workflow

AtlasBank is a single ASP.NET Core application organized into endpoint, contract, and database-migration folders. It has one API project and one test project.

```text
src/AtlasBank.Api/
  Contracts/
  Database/Migrations/
  Endpoints/
tests/AtlasBank.Api.Tests/
```

The workflow is **Receive -> Validate -> Store -> Reconcile -> Report**. Ingestion validates and atomically stores a batch. Reconciliation compares stored transactions with separately loaded reference records. Reporting summarizes the results of one reconciliation run. Reconciliation is not settlement.

DbUp applies pending embedded migrations when the API starts with a configured database connection.

## Prerequisites

- .NET 10 SDK
- Docker with Docker Compose, running locally
- PowerShell for the commands below

## Local setup

From the repository root, start PostgreSQL and confirm that it is healthy:

```powershell
docker compose up -d
docker compose ps
```

The local-only defaults are database `atlasbank`, user `atlasbank`, password `atlasbank_dev`, and host port `5432`. These development credentials are not for production. Compose also accepts `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, and `POSTGRES_PORT`; if you override them, use matching values in the API connection string and demonstration commands.

Configure the API connection and start the application:

```powershell
$env:ConnectionStrings__Postgres = "Host=127.0.0.1;Port=5432;Database=atlasbank;Username=atlasbank;Password=atlasbank_dev"
dotnet run --project src\AtlasBank.Api --urls http://127.0.0.1:5187
```

The connection string is read from the environment, not stored in `appsettings.json`. The repository `.gitignore` ignores `.env` and build output.

## API endpoints

| Method and path | Purpose and responses |
| --- | --- |
| `GET /health` | Liveness check; returns 200 while the API is responding. |
| `GET /health/ready` | Checks PostgreSQL connectivity; returns 200 when ready or 503 when unavailable or unconfigured. |
| `POST /transactions/batches` | Receives and stores a batch; returns 201, 400 for invalid input, 409 for duplicate source-scoped IDs, 500 for a PostgreSQL write error, or 503 when the database is unavailable. |
| `POST /reconciliations` | Runs reconciliation for a source and returns outcome counts; returns 400 for a missing/blank source, 500 for a PostgreSQL error, or 503 when the database is unavailable. |
| `GET /reconciliations/{runId}/results` | Returns traceable results and discrepancy attributes; returns 404 if the run does not exist, 500 for a PostgreSQL query error, or 503 when the database is unavailable. |
| `GET /reconciliations/{runId}/report` | Returns run counts and matched totals grouped by currency; returns 404 if the run does not exist, 500 for a PostgreSQL query error, or 503 when the database is unavailable. |

Database-unavailable responses use HTTP 503. Unexpected server errors return a generic HTTP 500 response without exception details.

## End-to-end demonstration

With the API running, check liveness and readiness:

```powershell
Invoke-RestMethod http://127.0.0.1:5187/health
Invoke-RestMethod http://127.0.0.1:5187/health/ready
```

Create unique synthetic identifiers and submit two matching candidates, one discrepancy, and one transaction that will be unmatched:

```powershell
$source = "demo-" + [guid]::NewGuid().ToString("N")
$matchedZar = "matched-zar-" + [guid]::NewGuid().ToString("N")
$matchedUsd = "matched-usd-" + [guid]::NewGuid().ToString("N")
$discrepant = "discrepant-" + [guid]::NewGuid().ToString("N")
$ingestedOnly = "ingested-only-" + [guid]::NewGuid().ToString("N")
$referenceOnly = "reference-only-" + [guid]::NewGuid().ToString("N")
$occurredAt = [DateTimeOffset]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fff'Z'")

$batch = @{
  source = $source
  transactions = @(
    @{ sourceTransactionId = $matchedZar; amount = 125.75; currency = "ZAR"; occurredAt = $occurredAt },
    @{ sourceTransactionId = $matchedUsd; amount = 10.00; currency = "USD"; occurredAt = $occurredAt },
    @{ sourceTransactionId = $discrepant; amount = 20.00; currency = "ZAR"; occurredAt = $occurredAt },
    @{ sourceTransactionId = $ingestedOnly; amount = 5.00; currency = "ZAR"; occurredAt = $occurredAt }
  )
} | ConvertTo-Json -Depth 4

$receipt = Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5187/transactions/batches -ContentType "application/json" -Body $batch
$receipt | Format-List
```

The receipt contains `batchId`, `acceptedCount`, and `receivedAt`. Verify persistence directly:

```powershell
docker compose exec -T postgres psql -U atlasbank -d atlasbank -c "SELECT source_transaction_id, amount, currency, occurred_at FROM transaction_records WHERE source = '$source' ORDER BY source_transaction_id;"
```

Reference transactions are stored independently. There is no HTTP reference-loading endpoint; load synthetic reference rows directly into PostgreSQL:

```powershell
$referenceSql = @"
INSERT INTO reference_transactions
    (source, source_transaction_id, amount, currency, occurred_at)
VALUES
    ('$source', '$matchedZar', 125.75, 'ZAR', '$occurredAt'),
    ('$source', '$matchedUsd', 10.00, 'USD', '$occurredAt'),
    ('$source', '$discrepant', 21.00, 'ZAR', '$occurredAt'),
    ('$source', '$referenceOnly', 9.00, 'USD', '$occurredAt');
"@
docker compose exec -T postgres psql -v ON_ERROR_STOP=1 -U atlasbank -d atlasbank -c $referenceSql
```

Run reconciliation and retrieve the detailed results and report:

```powershell
$run = Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5187/reconciliations -ContentType "application/json" -Body (@{ source = $source } | ConvertTo-Json)
$run | Format-List
Invoke-RestMethod "http://127.0.0.1:5187/reconciliations/$($run.runId)/results" | ConvertTo-Json -Depth 5
Invoke-RestMethod "http://127.0.0.1:5187/reconciliations/$($run.runId)/report" | ConvertTo-Json -Depth 5
```

Expected outcomes: two matched, one discrepant, one unmatched ingested, and one unmatched reference. The report totals are ZAR 125.75 and USD 10.00; discrepant and unmatched transactions are excluded. The demo uses unique IDs and leaves its synthetic records in the local database.

## Validation, integrity and reconciliation rules

- A batch needs a nonblank source and at least one transaction. Each transaction needs an ID, a three-letter uppercase currency, a timestamp, and an amount that fits PostgreSQL `numeric(20,4)`. Negative amounts are allowed.
- Duplicate IDs within a batch or previously accepted for the same source return 409. The same ID from another source is allowed.
- PostgreSQL enforces required fields, batch/source consistency, and source-scoped transaction uniqueness. Batch and transaction persistence is atomic.
- Reference transactions are independent of ingested records and unique by `(source, source_transaction_id)`.
- Reconciliation uses the exact, case-sensitive `(source, source_transaction_id)` key. Amount, currency, and occurrence time are compared exactly.
- Outcomes are `matched`, `discrepant`, `unmatched_ingested`, and `unmatched_reference`. Discrepancies identify `amount`, `currency`, and/or `occurred_at`.
- Reports are scoped to a reconciliation run. Matched totals are grouped by currency; discrepant and unmatched records do not contribute.

## Build and test

With PostgreSQL running, run from the repository root:

```powershell
dotnet restore
dotnet build
dotnet test
```

Database-backed tests use the local Compose connection by default. Set `ATLASBANK_TEST_CONNECTION` to explicitly configure it or point tests at an existing isolated database:

```powershell
$env:ATLASBANK_TEST_CONNECTION = "Host=127.0.0.1;Port=5432;Database=atlasbank;Username=atlasbank;Password=atlasbank_dev"
dotnet test
```

Use an existing isolated test database when available; DbUp applies its migrations at test startup. Tests use synthetic data and clean up their test records.

## Scope and limitations

AtlasBank is a synthetic-data portfolio project, not a production banking system. It has no real banking integrations, authentication, payment execution, settlement, HTTP reference-data ingestion, dashboards, exports, or scheduled reporting. Financial reports are limited to summaries of persisted reconciliation results.

## Project status

All four planned phases are complete:

1. Foundation and transaction ingestion.
2. Transaction validation, duplicate handling, and database integrity.
3. Independent reference data, reconciliation, and financial reporting.
4. Test coverage, reliability, and delivery readiness.

Final verification completed with 21 passing tests and a successful build with zero warnings and errors.
