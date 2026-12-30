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
public sealed class TransactionIngestionTests
{
    private const string DefaultTestConnectionString =
        "Host=127.0.0.1;Port=5432;Database=atlasbank;Username=atlasbank;Password=atlasbank_dev";

    private static string TestConnectionString =>
        Environment.GetEnvironmentVariable("ATLASBANK_TEST_CONNECTION") ?? DefaultTestConnectionString;

    [Fact]
    public async Task Transaction_batch_is_persisted_with_its_source_and_records()
    {
        using var factory = CreateConfiguredFactory();
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(TestConnectionString);

        var source = $"ingestion-test-{Guid.NewGuid():N}";
        var request = new TransactionBatchRequest(
            source,
            [
                new TransactionRequest("source-001", 125.75m, "ZAR", DateTimeOffset.Parse("2026-12-30T12:00:00Z")),
                new TransactionRequest("source-002", -20.00m, "ZAR", DateTimeOffset.Parse("2026-12-30T14:15:00+02:00"))
            ]);
        long? batchId = null;

        try
        {
            var requestStartedAt = DateTimeOffset.UtcNow;
            var response = await client.PostAsJsonAsync("/transactions/batches", request);

            Assert.True(
                response.StatusCode == HttpStatusCode.Created,
                $"Expected 201 Created, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            Assert.Null(response.Headers.Location);
            var result = await response.Content.ReadFromJsonAsync<TransactionBatchResponse>();
            Assert.NotNull(result);
            Assert.True(result.BatchId > 0);
            Assert.Equal(2, result.AcceptedCount);
            Assert.InRange(result.ReceivedAt, requestStartedAt, DateTimeOffset.UtcNow);
            batchId = result.BatchId;

            await using var connection = await dataSource.OpenConnectionAsync();
            var batch = await connection.QuerySingleAsync<PersistedBatch>(
                """
                SELECT source AS Source, transaction_count AS TransactionCount
                FROM transaction_batches
                WHERE id = @BatchId;
                """,
                new { BatchId = result.BatchId });
            var records = (await connection.QueryAsync<PersistedTransaction>(
                """
                SELECT source_transaction_id AS SourceTransactionId,
                       amount AS Amount,
                       currency AS Currency,
                       occurred_at AS OccurredAt
                FROM transaction_records
                WHERE batch_id = @BatchId
                ORDER BY id;
                """,
                new { BatchId = result.BatchId })).ToArray();

            Assert.Equal(source, batch.Source);
            Assert.Equal(2, batch.TransactionCount);
            Assert.Collection(
                records,
                first =>
                {
                    Assert.Equal("source-001", first.SourceTransactionId);
                    Assert.Equal(125.75m, first.Amount);
                    Assert.Equal("ZAR", first.Currency);
                    Assert.Equal(
                        new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc),
                        first.OccurredAt);
                },
                second =>
                {
                    Assert.Equal("source-002", second.SourceTransactionId);
                    Assert.Equal(-20.00m, second.Amount);
                    Assert.Equal("ZAR", second.Currency);
                    Assert.Equal(
                        new DateTime(2026, 12, 30, 12, 15, 0, DateTimeKind.Utc),
                        second.OccurredAt);
                });
        }
        finally
        {
            if (batchId is not null)
            {
                await using var connection = await dataSource.OpenConnectionAsync();
                await connection.ExecuteAsync(
                    "DELETE FROM transaction_batches WHERE id = @BatchId;",
                    new { BatchId = batchId.Value });
            }
        }
    }

    [Fact]
    public async Task Empty_transaction_batch_returns_bad_request()
    {
        using var factory = CreateUnconfiguredFactory();
        using var client = factory.CreateClient();

        var emptyResponse = await client.PostAsJsonAsync(
            "/transactions/batches",
            new TransactionBatchRequest("test-source", []));
        var missingResponse = await client.PostAsJsonAsync(
            "/transactions/batches",
            new TransactionBatchRequest("test-source", null));

        Assert.Equal(HttpStatusCode.BadRequest, emptyResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
    }

    [Fact]
    public async Task Missing_or_blank_batch_source_returns_bad_request()
    {
        using var factory = CreateUnconfiguredFactory();
        using var client = factory.CreateClient();
        var transaction = new TransactionRequest("source-001", 10m, "ZAR", DateTimeOffset.UtcNow);

        foreach (var source in new string?[] { null, string.Empty, "  " })
        {
            var response = await client.PostAsJsonAsync(
                "/transactions/batches",
                new TransactionBatchRequest(source!, [transaction]));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task Missing_transaction_identifier_returns_bad_request()
    {
        using var factory = CreateUnconfiguredFactory();
        using var client = factory.CreateClient();
        var request = new TransactionBatchRequest(
            "identifier-test",
            [new TransactionRequest(null!, 10m, "ZAR", DateTimeOffset.UtcNow)]);

        var response = await client.PostAsJsonAsync("/transactions/batches", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_currency_returns_bad_request()
    {
        using var factory = CreateUnconfiguredFactory();
        using var client = factory.CreateClient();

        foreach (var currency in new[] { "zar", "ZA", "Z1R" })
        {
            var request = new TransactionBatchRequest(
                "currency-test",
                [new TransactionRequest("source-001", 10m, currency, DateTimeOffset.UtcNow)]);

            var response = await client.PostAsJsonAsync("/transactions/batches", request);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task Invalid_amount_precision_or_range_returns_bad_request()
    {
        using var factory = CreateUnconfiguredFactory();
        using var client = factory.CreateClient();

        foreach (var amount in new[] { 1.00001m, 10000000000000000m })
        {
            var request = new TransactionBatchRequest(
                "amount-test",
                [new TransactionRequest("source-001", amount, "ZAR", DateTimeOffset.UtcNow)]);

            var response = await client.PostAsJsonAsync("/transactions/batches", request);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task Missing_or_invalid_timestamp_returns_bad_request()
    {
        using var factory = CreateUnconfiguredFactory();
        using var client = factory.CreateClient();
        var missingTimestamp = new TransactionBatchRequest(
            "timestamp-test",
            [new TransactionRequest("source-001", 10m, "ZAR", default)]);
        var invalidTimestamp = new
        {
            source = "timestamp-test",
            transactions = new[]
            {
                new
                {
                    sourceTransactionId = "source-001",
                    amount = 10m,
                    currency = "ZAR",
                    occurredAt = "not-a-timestamp"
                }
            }
        };

        var missingResponse = await client.PostAsJsonAsync("/transactions/batches", missingTimestamp);
        var invalidResponse = await client.PostAsJsonAsync("/transactions/batches", invalidTimestamp);

        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
    }

    [Fact]
    public async Task Database_unavailability_returns_service_unavailable()
    {
        var unavailableDataSource = NpgsqlDataSource.Create(
            "Host=127.0.0.1;Port=1;Database=atlasbank;Username=atlasbank;Password=unused;Timeout=1;Pooling=false");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(unavailableDataSource)));
        using var client = factory.CreateClient();

        var readinessResponse = await client.GetAsync("/health/ready");
        var ingestionResponse = await client.PostAsJsonAsync(
            "/transactions/batches",
            new TransactionBatchRequest(
                "unavailable-database-test",
                [new TransactionRequest("source-001", 10m, "ZAR", DateTimeOffset.UtcNow)]));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, readinessResponse.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ingestionResponse.StatusCode);
        var readinessBody = await readinessResponse.Content.ReadAsStringAsync();
        var ingestionBody = await ingestionResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Password=unused", readinessBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password=unused", ingestionBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("NpgsqlException", readinessBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("NpgsqlException", ingestionBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" at ", readinessBody, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", ingestionBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_batch_does_not_leave_persisted_batch_or_records()
    {
        using var factory = CreateConfiguredFactory();
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(TestConnectionString);

        var source = $"atomicity-test-{Guid.NewGuid():N}";
        var request = new TransactionBatchRequest(
            source,
            [
                new TransactionRequest("source-001", 10m, "ZAR", DateTimeOffset.UtcNow),
                new TransactionRequest("source-002", 1.00001m, "ZAR", DateTimeOffset.UtcNow)
            ]);

        var response = await client.PostAsJsonAsync("/transactions/batches", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var connection = await dataSource.OpenConnectionAsync();
        var batchCount = await connection.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM transaction_batches WHERE source = @Source;",
            new { Source = source });
        var recordCount = await connection.ExecuteScalarAsync<long>(
            """
            SELECT COUNT(*)
            FROM transaction_records
            WHERE batch_id IN (SELECT id FROM transaction_batches WHERE source = @Source);
            """,
            new { Source = source });

        Assert.Equal(0, batchCount);
        Assert.Equal(0, recordCount);
    }

    [Fact]
    public async Task Duplicate_ids_within_a_batch_are_rejected_without_persistence()
    {
        using var factory = CreateConfiguredFactory();
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(TestConnectionString);

        var source = $"intra-batch-duplicate-{Guid.NewGuid():N}";
        var request = new TransactionBatchRequest(
            source,
            [
                new TransactionRequest("duplicate-id", 10m, "ZAR", DateTimeOffset.UtcNow),
                new TransactionRequest("duplicate-id", 20m, "ZAR", DateTimeOffset.UtcNow)
            ]);

        var response = await client.PostAsJsonAsync("/transactions/batches", request);
        var result = await response.Content.ReadFromJsonAsync<DuplicateTransactionResponse>();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.NotNull(result);
        Assert.Equal(new[] { "duplicate-id" }, result.DuplicateTransactionIds);

        await using var connection = await dataSource.OpenConnectionAsync();
        var batchCount = await connection.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM transaction_batches WHERE source = @Source;",
            new { Source = source });
        Assert.Equal(0, batchCount);
    }

    [Fact]
    public async Task Duplicate_id_from_the_same_source_is_rejected_and_original_is_preserved()
    {
        using var factory = CreateConfiguredFactory();
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(TestConnectionString);

        var source = $"same-source-duplicate-{Guid.NewGuid():N}";
        var originalRequest = new TransactionBatchRequest(
            source,
            [new TransactionRequest("shared-id", 10m, "ZAR", DateTimeOffset.UtcNow)]);
        var duplicateRequest = new TransactionBatchRequest(
            source,
            [new TransactionRequest("shared-id", 99m, "ZAR", DateTimeOffset.UtcNow)]);

        try
        {
            var originalResponse = await client.PostAsJsonAsync("/transactions/batches", originalRequest);
            Assert.Equal(HttpStatusCode.Created, originalResponse.StatusCode);

            var duplicateResponse = await client.PostAsJsonAsync("/transactions/batches", duplicateRequest);
            var duplicateResult =
                await duplicateResponse.Content.ReadFromJsonAsync<DuplicateTransactionResponse>();

            Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);
            Assert.NotNull(duplicateResult);
            Assert.Equal(new[] { "shared-id" }, duplicateResult.DuplicateTransactionIds);

            await using var connection = await dataSource.OpenConnectionAsync();
            var batchCount = await connection.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM transaction_batches WHERE source = @Source;",
                new { Source = source });
            var records = (await connection.QueryAsync<PersistedTransaction>(
                """
                SELECT source_transaction_id AS SourceTransactionId,
                       amount AS Amount,
                       currency AS Currency,
                       occurred_at AS OccurredAt
                FROM transaction_records
                WHERE source = @Source;
                """,
                new { Source = source })).ToArray();

            Assert.Equal(1, batchCount);
            Assert.Single(records);
            Assert.Equal("shared-id", records[0].SourceTransactionId);
            Assert.Equal(10m, records[0].Amount);
        }
        finally
        {
            await using var connection = await dataSource.OpenConnectionAsync();
            await connection.ExecuteAsync(
                "DELETE FROM transaction_batches WHERE source = @Source;",
                new { Source = source });
        }
    }

    [Fact]
    public async Task Identical_ids_from_different_sources_are_accepted()
    {
        using var factory = CreateConfiguredFactory();
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(TestConnectionString);

        var sources = new[]
        {
            $"different-source-a-{Guid.NewGuid():N}",
            $"different-source-b-{Guid.NewGuid():N}"
        };

        try
        {
            for (var index = 0; index < sources.Length; index++)
            {
                var request = new TransactionBatchRequest(
                    sources[index],
                    [new TransactionRequest("shared-id", 10m + index, "ZAR", DateTimeOffset.UtcNow)]);
                var response = await client.PostAsJsonAsync("/transactions/batches", request);

                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            }

            await using var connection = await dataSource.OpenConnectionAsync();
            var records = (await connection.QueryAsync<PersistedSourceTransaction>(
                """
                SELECT source AS Source, amount AS Amount
                FROM transaction_records
                WHERE source_transaction_id = @SourceTransactionId
                  AND source = ANY(@Sources);
                """,
                new { SourceTransactionId = "shared-id", Sources = sources })).ToArray();

            Assert.Equal(2, records.Length);
            Assert.Equal(sources.OrderBy(source => source), records.Select(record => record.Source).OrderBy(source => source));
        }
        finally
        {
            await using var connection = await dataSource.OpenConnectionAsync();
            await connection.ExecuteAsync(
                "DELETE FROM transaction_batches WHERE source = ANY(@Sources);",
                new { Sources = sources });
        }
    }

    private static WebApplicationFactory<Program> CreateConfiguredFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Postgres", TestConnectionString));

    private static WebApplicationFactory<Program> CreateUnconfiguredFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Postgres"] = string.Empty
                })));

    private sealed record PersistedBatch(string Source, int TransactionCount);

    private sealed record PersistedTransaction(
        string SourceTransactionId,
        decimal Amount,
        string Currency,
        DateTime OccurredAt);

    private sealed record PersistedSourceTransaction(string Source, decimal Amount);

    private sealed record DuplicateTransactionResponse(string Error, string[] DuplicateTransactionIds);
}
