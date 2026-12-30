# AtlasBank

Minimal .NET 10 ASP.NET Core API with PostgreSQL, Npgsql, Dapper, and DbUp.

## Prerequisites

- .NET 10 SDK
- Docker with Docker Compose, running locally

## Start locally

From the repository root, start PostgreSQL:

```powershell
docker compose up -d
docker compose ps
```

Compose uses local-only defaults: database `atlasbank`, user `atlasbank`, and password `atlasbank_dev`. Set `POSTGRES_DB`, `POSTGRES_USER`, or `POSTGRES_PASSWORD` before starting Compose to override them.

These credentials are for local development only. The API reads its connection string from the `ConnectionStrings__Postgres` environment variable; no database credentials are stored in `appsettings.json`.

In a PowerShell terminal, configure the API connection and start the API. DbUp applies pending embedded migrations during startup:

```powershell
$env:ConnectionStrings__Postgres = "Host=127.0.0.1;Port=5432;Database=atlasbank;Username=atlasbank;Password=atlasbank_dev"
dotnet run --project src\AtlasBank.Api --urls http://127.0.0.1:5187
```

## Verify the API

In another PowerShell terminal, check liveness and database readiness:

```powershell
Invoke-RestMethod http://127.0.0.1:5187/health
Invoke-RestMethod http://127.0.0.1:5187/health/ready
```

Create a unique synthetic source and submit a batch with two matching candidates, one discrepancy, and one transaction that will be unmatched:

```powershell
$source = "demo-" + [guid]::NewGuid().ToString("N")
$matchedZar = "matched-zar-" + [guid]::NewGuid().ToString("N")
$matchedUsd = "matched-usd-" + [guid]::NewGuid().ToString("N")
$discrepant = "discrepant-" + [guid]::NewGuid().ToString("N")
$ingestedOnly = "ingested-only-" + [guid]::NewGuid().ToString("N")
$referenceOnly = "reference-only-" + [guid]::NewGuid().ToString("N")
$occurredAt = "2026-12-30T12:00:00Z"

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

The receipt contains `batchId`, `acceptedCount`, and `receivedAt`. Confirm the transaction records were persisted:

```powershell
docker compose exec -T postgres psql -U atlasbank -d atlasbank -c "SELECT t.source_transaction_id, t.amount, t.currency, t.occurred_at FROM transaction_records t WHERE t.source = '$source' ORDER BY t.source_transaction_id;"
```

Amounts use PostgreSQL `numeric(20,4)`; transaction timestamps are stored in UTC.
Requests require a nonblank batch source and transaction IDs, a three-letter uppercase currency code, a timestamp, and an amount within `numeric(20,4)` precision and scale. Negative amounts are accepted. Invalid requests return HTTP 400 before persistence.
Repeated transaction IDs in one batch or previously accepted for the same source return HTTP 409 with the duplicate IDs. Identical IDs from different sources are allowed.
PostgreSQL enforces required columns, batch/source consistency, and source-scoped transaction ID uniqueness. The batch and all its records are persisted in one database transaction.

Reference records are independent of ingestion. There is currently no HTTP reference-loading endpoint; for this synthetic demonstration, insert reference rows directly into PostgreSQL:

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

Run reconciliation for that source, then retrieve its results and report:

```powershell
$run = Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5187/reconciliations -ContentType "application/json" -Body (@{ source = $source } | ConvertTo-Json)
$run | Format-List
Invoke-RestMethod "http://127.0.0.1:5187/reconciliations/$($run.runId)/results" | ConvertTo-Json -Depth 5
Invoke-RestMethod "http://127.0.0.1:5187/reconciliations/$($run.runId)/report" | ConvertTo-Json -Depth 5
```

The run should contain two matches, one amount discrepancy, one unmatched ingested transaction, and one unmatched reference. The report includes matched totals of ZAR 125.75 and USD 10.00 separately; discrepant and unmatched records do not contribute.

## Reconciliation rules

Reference records are stored in `reference_transactions` without a foreign key to ingested transactions so they can be loaded independently. A candidate matches by the exact, case-sensitive `(source, source_transaction_id)` pair; amount, currency, and UTC occurrence time are compared exactly. Discrepant results identify differing attributes as `amount`, `currency`, and/or `occurred_at`; other outcomes return an empty discrepancy list. Reconciliation does not settle transactions.

`GET /reconciliations/{runId}/results` returns traceable result IDs and outcomes. `GET /reconciliations/{runId}/report` returns the run ID and source, total ingested transaction count, counts for all four outcomes, and matched transaction counts and amount totals grouped by currency. Only matched transactions contribute to financial totals. A nonexistent run returns HTTP 404.

### Phase 3 completion

**Status: Completed and verified**

Phase 3 provides independent synthetic reference storage, source-scoped transaction matching, matched/discrepant/unmatched classifications, attribute-level discrepancy details, traceable reconciliation results, and read-only financial summaries with totals grouped by currency.

Verification completed with 16 automated tests passing, a build with zero warnings and errors, and live HTTP/PostgreSQL checks. ZAR and USD totals remained separate, discrepant and unmatched transactions were excluded from matched totals, and existing database records were preserved.

This demonstrates reconciliation against independent reference data and useful financial summaries without treating reconciliation as settlement.

## Build and test

With PostgreSQL running, run:

```powershell
dotnet build
dotnet test
```

The integration tests use the local Compose database defaults. Set `ATLASBANK_TEST_CONNECTION` to override the test connection string.

## Stop

Stop the API with `Ctrl+C` in its terminal, then stop PostgreSQL:

```powershell
docker compose down
```

The named PostgreSQL volume is preserved by `docker compose down`.
