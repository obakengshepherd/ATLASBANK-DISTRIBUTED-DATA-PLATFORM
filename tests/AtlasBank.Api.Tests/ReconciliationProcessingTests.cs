using System.Net;
using System.Net.Http.Json;
using AtlasBank.Api.Contracts;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AtlasBank.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class ReconciliationProcessingTests
{
    private const string DefaultTestConnectionString =
        "Host=127.0.0.1;Port=5432;Database=atlasbank;Username=atlasbank;Password=atlasbank_dev";

    [Fact]
    public async Task Reconciliation_classifies_all_outcomes_and_returns_traceable_results()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ATLASBANK_TEST_CONNECTION") ?? DefaultTestConnectionString;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Postgres", connectionString));
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var connection = await dataSource.OpenConnectionAsync();

        var source = $"reconciliation-test-{Guid.NewGuid():N}";
        var matchedId = "matched-" + Guid.NewGuid().ToString("N");
        var usdMatchedId = "usd-matched-" + Guid.NewGuid().ToString("N");
        var amountDifferenceId = "amount-" + Guid.NewGuid().ToString("N");
        var currencyDifferenceId = "currency-" + Guid.NewGuid().ToString("N");
        var timestampDifferenceId = "timestamp-" + Guid.NewGuid().ToString("N");
        var combinedDifferenceId = "combined-" + Guid.NewGuid().ToString("N");
        var unmatchedIngestedId = "ingested-only-" + Guid.NewGuid().ToString("N");
        var unmatchedReferenceId = "reference-only-" + Guid.NewGuid().ToString("N");

        try
        {
            var ingestionRequest = new TransactionBatchRequest(
                source,
                [
                    new TransactionRequest(matchedId, 11.25m, "ZAR", DateTimeOffset.Parse("2026-12-30T12:00:00Z")),
                    new TransactionRequest(usdMatchedId, 7.5m, "USD", DateTimeOffset.Parse("2026-12-30T12:00:00Z")),
                    new TransactionRequest(amountDifferenceId, 20m, "ZAR", DateTimeOffset.Parse("2026-12-30T12:00:00Z")),
                    new TransactionRequest(currencyDifferenceId, 30m, "ZAR", DateTimeOffset.Parse("2026-12-30T12:00:00Z")),
                    new TransactionRequest(timestampDifferenceId, 40m, "ZAR", DateTimeOffset.Parse("2026-12-30T12:00:00Z")),
                    new TransactionRequest(combinedDifferenceId, 41m, "ZAR", DateTimeOffset.Parse("2026-12-30T12:00:00Z")),
                    new TransactionRequest(unmatchedIngestedId, 50m, "ZAR", DateTimeOffset.Parse("2026-12-30T12:00:00Z"))
                ]);
            var ingestionResponse = await client.PostAsJsonAsync("/transactions/batches", ingestionRequest);
            Assert.Equal(HttpStatusCode.Created, ingestionResponse.StatusCode);

            await InsertReferenceAsync(
                connection,
                source,
                matchedId,
                11.25m,
                "ZAR",
                DateTimeOffset.Parse("2026-12-30T14:00:00+02:00"));
            await InsertReferenceAsync(
                connection,
                source,
                usdMatchedId,
                7.5m,
                "USD",
                DateTimeOffset.Parse("2026-12-30T12:00:00Z"));
            await InsertReferenceAsync(
                connection,
                source,
                amountDifferenceId,
                21m,
                "ZAR",
                DateTimeOffset.Parse("2026-12-30T12:00:00Z"));
            await InsertReferenceAsync(
                connection,
                source,
                currencyDifferenceId,
                30m,
                "USD",
                DateTimeOffset.Parse("2026-12-30T12:00:00Z"));
            await InsertReferenceAsync(
                connection,
                source,
                timestampDifferenceId,
                40m,
                "ZAR",
                DateTimeOffset.Parse("2026-12-30T12:00:01Z"));
            await InsertReferenceAsync(
                connection,
                source,
                combinedDifferenceId,
                42m,
                "USD",
                DateTimeOffset.Parse("2026-12-30T12:00:02Z"));
            await InsertReferenceAsync(
                connection,
                source,
                unmatchedReferenceId,
                60m,
                "ZAR",
                DateTimeOffset.Parse("2026-12-30T12:00:00Z"));

            var runResponse = await client.PostAsJsonAsync(
                "/reconciliations",
                new ReconciliationRequest(source));
            Assert.Equal(HttpStatusCode.OK, runResponse.StatusCode);
            var run = await runResponse.Content.ReadFromJsonAsync<ReconciliationRunResponse>();
            Assert.NotNull(run);
            Assert.Equal(2, run.MatchedCount);
            Assert.Equal(4, run.DiscrepantCount);
            Assert.Equal(1, run.UnmatchedIngestedCount);
            Assert.Equal(1, run.UnmatchedReferenceCount);

            var resultsResponse = await client.GetAsync($"/reconciliations/{run.RunId}/results");
            Assert.Equal(HttpStatusCode.OK, resultsResponse.StatusCode);
            var resultSet = await resultsResponse.Content.ReadFromJsonAsync<ReconciliationResultsResponse>();
            Assert.NotNull(resultSet);
            Assert.Equal(source, resultSet.Source);
            Assert.Equal(8, resultSet.Results.Count);

            var resultsBySourceId = resultSet.Results.ToDictionary(result => result.SourceTransactionId);
            Assert.Equal("matched", resultsBySourceId[matchedId].Outcome);
            Assert.NotNull(resultsBySourceId[matchedId].TransactionRecordId);
            Assert.NotNull(resultsBySourceId[matchedId].ReferenceTransactionId);
            Assert.Empty(resultsBySourceId[matchedId].Discrepancies);
            Assert.Equal("matched", resultsBySourceId[usdMatchedId].Outcome);
            Assert.Empty(resultsBySourceId[usdMatchedId].Discrepancies);

            Assert.Equal("discrepant", resultsBySourceId[amountDifferenceId].Outcome);
            Assert.Equal("discrepant", resultsBySourceId[currencyDifferenceId].Outcome);
            Assert.Equal("discrepant", resultsBySourceId[timestampDifferenceId].Outcome);
            Assert.NotNull(resultsBySourceId[amountDifferenceId].TransactionRecordId);
            Assert.NotNull(resultsBySourceId[amountDifferenceId].ReferenceTransactionId);
            Assert.Equal(["amount"], resultsBySourceId[amountDifferenceId].Discrepancies);
            Assert.Equal(["currency"], resultsBySourceId[currencyDifferenceId].Discrepancies);
            Assert.Equal(["occurred_at"], resultsBySourceId[timestampDifferenceId].Discrepancies);
            Assert.Equal("discrepant", resultsBySourceId[combinedDifferenceId].Outcome);
            Assert.Equal(
                new[] { "amount", "currency", "occurred_at" },
                resultsBySourceId[combinedDifferenceId].Discrepancies);

            Assert.Equal("unmatched_ingested", resultsBySourceId[unmatchedIngestedId].Outcome);
            Assert.NotNull(resultsBySourceId[unmatchedIngestedId].TransactionRecordId);
            Assert.Null(resultsBySourceId[unmatchedIngestedId].ReferenceTransactionId);
            Assert.Empty(resultsBySourceId[unmatchedIngestedId].Discrepancies);

            Assert.Equal("unmatched_reference", resultsBySourceId[unmatchedReferenceId].Outcome);
            Assert.Null(resultsBySourceId[unmatchedReferenceId].TransactionRecordId);
            Assert.NotNull(resultsBySourceId[unmatchedReferenceId].ReferenceTransactionId);
            Assert.Empty(resultsBySourceId[unmatchedReferenceId].Discrepancies);

            var missingRunResponse = await client.GetAsync($"/reconciliations/{long.MaxValue}/results");
            Assert.Equal(HttpStatusCode.NotFound, missingRunResponse.StatusCode);

            var reportResponse = await client.GetAsync($"/reconciliations/{run.RunId}/report");
            Assert.Equal(HttpStatusCode.OK, reportResponse.StatusCode);
            var report = await reportResponse.Content.ReadFromJsonAsync<ReconciliationReportResponse>();
            Assert.NotNull(report);
            Assert.Equal(run.RunId, report.RunId);
            Assert.Equal(source, report.Source);
            Assert.Equal(7, report.TotalIngestedTransactions);
            Assert.Equal(2, report.MatchedTransactionCount);
            Assert.Equal(4, report.DiscrepantTransactionCount);
            Assert.Equal(1, report.UnmatchedIngestedTransactionCount);
            Assert.Equal(1, report.UnmatchedReferenceTransactionCount);

            var totalsByCurrency = report.MatchedTotalsByCurrency.ToDictionary(total => total.Currency);
            Assert.Equal(2, totalsByCurrency.Count);
            Assert.Equal(1, totalsByCurrency["ZAR"].TransactionCount);
            Assert.Equal(11.25m, totalsByCurrency["ZAR"].Amount);
            Assert.Equal(1, totalsByCurrency["USD"].TransactionCount);
            Assert.Equal(7.5m, totalsByCurrency["USD"].Amount);

            var missingReportResponse = await client.GetAsync($"/reconciliations/{long.MaxValue}/report");
            Assert.Equal(HttpStatusCode.NotFound, missingReportResponse.StatusCode);
        }
        finally
        {
            await connection.ExecuteAsync(
                "DELETE FROM reconciliation_runs WHERE source = @Source;",
                new { Source = source });
            await connection.ExecuteAsync(
                "DELETE FROM reference_transactions WHERE source = @Source;",
                new { Source = source });
            await connection.ExecuteAsync(
                "DELETE FROM transaction_batches WHERE source = @Source;",
                new { Source = source });
        }
    }

    [Fact]
    public async Task Missing_or_blank_reconciliation_source_returns_bad_request()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Postgres"] = string.Empty
                })));
        using var client = factory.CreateClient();

        var missingResponse = await client.PostAsJsonAsync(
            "/reconciliations",
            new ReconciliationRequest(null!));
        var blankResponse = await client.PostAsJsonAsync(
            "/reconciliations",
            new ReconciliationRequest("  "));

        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blankResponse.StatusCode);
    }

    [Fact]
    public async Task Reconciliation_endpoints_return_safe_service_unavailable_responses()
    {
        const string connectionString =
            "Host=127.0.0.1;Port=1;Database=atlasbank;Username=atlasbank;Password=do-not-disclose;Timeout=1;Pooling=false";
        var unavailableDataSource = NpgsqlDataSource.Create(connectionString);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(unavailableDataSource)));
        using var client = factory.CreateClient();

        var responses = new[]
        {
            await client.PostAsJsonAsync("/reconciliations", new ReconciliationRequest("unavailable-test")),
            await client.GetAsync("/reconciliations/1/results"),
            await client.GetAsync("/reconciliations/1/report")
        };

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("do-not-disclose", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("NpgsqlException", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Failed_reconciliation_does_not_leave_a_partial_run()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ATLASBANK_TEST_CONNECTION") ?? DefaultTestConnectionString;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Postgres", connectionString));
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var connection = await dataSource.OpenConnectionAsync();

        var source = $"reconciliation-failure-test-{Guid.NewGuid():N}";
        var triggerName = $"fail_reconciliation_{Guid.NewGuid():N}";
        var functionName = $"fail_reconciliation_{Guid.NewGuid():N}";

        try
        {
            await InsertReferenceAsync(
                connection,
                source,
                "failure-reference",
                10m,
                "ZAR",
                DateTimeOffset.UtcNow);
            await connection.ExecuteAsync(
                $"""
                CREATE FUNCTION {functionName}() RETURNS trigger
                LANGUAGE plpgsql AS $atlasbank_test$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM reconciliation_runs
                        WHERE id = NEW.reconciliation_run_id
                          AND source = '{source}') THEN
                        RAISE EXCEPTION 'synthetic reconciliation failure';
                    END IF;
                    RETURN NEW;
                END
                $atlasbank_test$;
                """);
            await connection.ExecuteAsync(
                $"CREATE TRIGGER {triggerName} BEFORE INSERT ON reconciliation_results " +
                $"FOR EACH ROW EXECUTE FUNCTION {functionName}();");

            var response = await client.PostAsJsonAsync(
                "/reconciliations",
                new ReconciliationRequest(source));
            var body = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.DoesNotContain("synthetic reconciliation failure", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("PostgresException", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);
            Assert.Equal(
                0,
                await connection.ExecuteScalarAsync<long>(
                    "SELECT COUNT(*) FROM reconciliation_runs WHERE source = @Source;",
                    new { Source = source }));
        }
        finally
        {
            await connection.ExecuteAsync(
                $"DROP TRIGGER IF EXISTS {triggerName} ON reconciliation_results; " +
                $"DROP FUNCTION IF EXISTS {functionName}();");
            await connection.ExecuteAsync(
                "DELETE FROM reconciliation_runs WHERE source = @Source;",
                new { Source = source });
            await connection.ExecuteAsync(
                "DELETE FROM reference_transactions WHERE source = @Source;",
                new { Source = source });
            await connection.ExecuteAsync(
                "DELETE FROM transaction_batches WHERE source = @Source;",
                new { Source = source });
        }
    }

    private static Task<int> InsertReferenceAsync(
        NpgsqlConnection connection,
        string source,
        string transactionId,
        decimal amount,
        string currency,
        DateTimeOffset occurredAt) =>
        connection.ExecuteAsync(
            """
            INSERT INTO reference_transactions
                (source, source_transaction_id, amount, currency, occurred_at)
            VALUES
                (@Source, @TransactionId, @Amount, @Currency, @OccurredAt);
            """,
            new
            {
                Source = source,
                TransactionId = transactionId,
                Amount = amount,
                Currency = currency,
                OccurredAt = occurredAt.ToUniversalTime()
            });
}
