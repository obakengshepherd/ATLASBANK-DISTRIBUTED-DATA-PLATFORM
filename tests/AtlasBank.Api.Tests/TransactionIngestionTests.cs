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
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Postgres"] = string.Empty
                })));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/transactions/batches",
            new TransactionBatchRequest("test-source", []));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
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
    }

    [Fact]
    public async Task Failed_batch_does_not_leave_persisted_batch_or_records()
    {
        using var factory = CreateConfiguredFactory();
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(TestConnectionString);

        var source = $"atomicity-test-{Guid.NewGuid():N}";
        var request = new TransactionBatchRequest(
            source,
            [
                new TransactionRequest("source-001", 10m, "ZAR", DateTimeOffset.UtcNow),
                new TransactionRequest("source-002", 10000000000000000m, "ZAR", DateTimeOffset.UtcNow)
            ]);

        var response = await client.PostAsJsonAsync("/transactions/batches", request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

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

    private static WebApplicationFactory<Program> CreateConfiguredFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Postgres", TestConnectionString));

    private sealed record PersistedBatch(string Source, int TransactionCount);

    private sealed record PersistedTransaction(
        string SourceTransactionId,
        decimal Amount,
        string Currency,
        DateTime OccurredAt);
}
