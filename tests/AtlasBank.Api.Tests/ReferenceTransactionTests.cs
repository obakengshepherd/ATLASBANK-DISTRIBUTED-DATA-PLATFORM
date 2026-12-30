using AtlasBank.Api.Endpoints;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace AtlasBank.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class ReferenceTransactionTests
{
    private const string DefaultTestConnectionString =
        "Host=127.0.0.1;Port=5432;Database=atlasbank;Username=atlasbank;Password=atlasbank_dev";

    [Fact]
    public async Task Reference_records_are_independent_and_unique_per_source()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ATLASBANK_TEST_CONNECTION") ?? DefaultTestConnectionString;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Postgres", connectionString));
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var connection = await dataSource.OpenConnectionAsync();

        var source = $"reference-test-a-{Guid.NewGuid():N}";
        var otherSource = $"reference-test-b-{Guid.NewGuid():N}";
        var transactionId = $"reference-{Guid.NewGuid():N}";
        var sources = new[] { source, otherSource };

        try
        {
            await InsertReferenceAsync(connection, source, transactionId, 120.25m);
            await InsertReferenceAsync(connection, otherSource, transactionId, 120.25m);

            var duplicateException = await Assert.ThrowsAsync<PostgresException>(
                async () => await InsertReferenceAsync(connection, source, transactionId, 999m));

            Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateException.SqlState);
            Assert.Equal(
                "uq_reference_transactions_source_transaction_id",
                duplicateException.ConstraintName);

            var references = (await connection.QueryAsync<ReferenceRow>(
                """
                SELECT source AS Source,
                       source_transaction_id AS SourceTransactionId,
                       amount AS Amount,
                       currency AS Currency,
                       occurred_at AS OccurredAt
                FROM reference_transactions
                WHERE source = ANY(@Sources)
                  AND source_transaction_id = @TransactionId
                ORDER BY source;
                """,
                new { Sources = sources, TransactionId = transactionId })).ToArray();
            var ingestedRecordCount = await connection.ExecuteScalarAsync<long>(
                """
                SELECT COUNT(*)
                FROM transaction_records
                WHERE source = ANY(@Sources)
                  AND source_transaction_id = @TransactionId;
                """,
                new { Sources = sources, TransactionId = transactionId });

            Assert.Equal(2, references.Length);
            Assert.All(references, reference => Assert.Equal(120.25m, reference.Amount));
            Assert.All(references, reference => Assert.Equal("ZAR", reference.Currency));
            Assert.All(references, reference => Assert.NotEqual(default, reference.OccurredAt));
            Assert.Equal(0, ingestedRecordCount);
        }
        finally
        {
            await connection.ExecuteAsync(
                "DELETE FROM reference_transactions WHERE source = ANY(@Sources);",
                new { Sources = sources });
        }
    }

    private static Task<int> InsertReferenceAsync(
        NpgsqlConnection connection,
        string source,
        string transactionId,
        decimal amount) =>
        connection.ExecuteAsync(
            """
            INSERT INTO reference_transactions
                (source, source_transaction_id, amount, currency, occurred_at)
            VALUES
                (@Source, @TransactionId, @Amount, 'ZAR', @OccurredAt);
            """,
            new
            {
                Source = source,
                TransactionId = transactionId,
                Amount = amount,
                OccurredAt = DateTimeOffset.UtcNow
            });

    private sealed record ReferenceRow(
        string Source,
        string SourceTransactionId,
        decimal Amount,
        string Currency,
        DateTime OccurredAt);
}
