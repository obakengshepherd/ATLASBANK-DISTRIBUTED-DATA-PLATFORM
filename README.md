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

Submit a synthetic transaction batch:

```powershell
$body = @'
{
  "source": "synthetic-import",
  "transactions": [
    {
      "sourceTransactionId": "txn-001",
      "amount": 125.75,
      "currency": "ZAR",
      "occurredAt": "2026-12-30T12:00:00Z"
    }
  ]
}
'@
Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5187/transactions/batches -ContentType "application/json" -Body $body
```

The response contains `batchId`, `acceptedCount`, and `receivedAt`. Confirm persisted batch and transaction values directly:

```powershell
docker compose exec -T postgres psql -U atlasbank -d atlasbank -c "SELECT b.id, b.source, b.transaction_count, t.source_transaction_id, t.amount, t.currency, t.occurred_at FROM transaction_batches b JOIN transaction_records t ON t.batch_id = b.id ORDER BY b.id DESC;"
```

Amounts use PostgreSQL `numeric(20,4)`; transaction timestamps are stored in UTC.
Requests require a nonblank batch source and transaction IDs, a three-letter uppercase currency code, a timestamp, and an amount within `numeric(20,4)` precision and scale. Negative amounts are accepted. Invalid requests return HTTP 400 before persistence.
Repeated transaction IDs in one batch or previously accepted for the same source return HTTP 409 with the duplicate IDs. Identical IDs from different sources are allowed.
PostgreSQL enforces required columns, batch/source consistency, and source-scoped transaction ID uniqueness. The batch and all its records are persisted in one database transaction.

## Reconciliation foundation

Independent reference records are stored in `reference_transactions`, without a foreign key to ingested transactions so references can be loaded independently. Start a source-scoped reconciliation with `POST /reconciliations` and retrieve traceable result IDs with `GET /reconciliations/{runId}/results`. A candidate matches by the exact, case-sensitive `(source, source_transaction_id)` pair; amount, currency, and UTC occurrence time are compared exactly. The operation records matched, discrepant, unmatched-ingested, and unmatched-reference outcomes. Discrepant results identify differing attributes as `amount`, `currency`, and/or `occurred_at`; other outcomes return an empty discrepancy list. Reconciliation does not settle transactions.

Retrieve a read-only summary for a reconciliation run with `GET /reconciliations/{runId}/report`. It returns the run ID and source, total ingested transaction count, counts for all four outcomes, and matched transaction counts and amount totals grouped separately by currency. Only matched transactions contribute to the financial totals; discrepant and unmatched records are excluded. A nonexistent run returns HTTP 404.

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
