using AtlasBank.Api.Endpoints;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace AtlasBank.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class TransactionDatabaseIntegrityTests
{
    private const string DefaultTestConnectionString =
        "Host=127.0.0.1;Port=5432;Database=atlasbank;Username=atlasbank;Password=atlasbank_dev";

    [Fact]
    public async Task Database_constraints_reject_invalid_transaction_records()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ATLASBANK_TEST_CONNECTION") ?? DefaultTestConnectionString;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Postgres", connectionString));
        using var client = factory.CreateClient();
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var connection = await dataSource.OpenConnectionAsync();

        var source = $"integrity-test-{Guid.NewGuid():N}";
        var mismatchedSource = source + "-other";
        long? batchId = null;

        try
        {
            batchId = await connection.ExecuteScalarAsync<long>(
                """
                INSERT INTO transaction_batches (source, received_at, transaction_count)
                VALUES (@Source, @ReceivedAt, 0)
                RETURNING id;
                """,
                new { Source = source, ReceivedAt = DateTimeOffset.UtcNow });
            var occurredAt = DateTimeOffset.UtcNow;
            var validRecord = """
                INSERT INTO transaction_records
                    (batch_id, source, source_transaction_id, amount, currency, occurred_at)
                VALUES
                    (@BatchId, @Source, @SourceTransactionId, @Amount, @Currency, @OccurredAt);
                """;

            var missingSource = await ExpectDatabaseRejectionAsync(
                connection,
                """
                INSERT INTO transaction_records
                    (batch_id, source, source_transaction_id, amount, currency, occurred_at)
                VALUES
                    (@BatchId, NULL, 'missing-source', 1, 'ZAR', @OccurredAt);
                """,
                new { BatchId = batchId.Value, OccurredAt = occurredAt },
                PostgresErrorCodes.NotNullViolation);
            Assert.Equal("source", missingSource.ColumnName);

            var missingTransactionId = await ExpectDatabaseRejectionAsync(
                connection,
                """
                INSERT INTO transaction_records
                    (batch_id, source, source_transaction_id, amount, currency, occurred_at)
                VALUES
                    (@BatchId, @Source, NULL, 1, 'ZAR', @OccurredAt);
                """,
                new { BatchId = batchId.Value, Source = source, OccurredAt = occurredAt },
                PostgresErrorCodes.NotNullViolation);
            Assert.Equal("source_transaction_id", missingTransactionId.ColumnName);

            var missingAmount = await ExpectDatabaseRejectionAsync(
                connection,
                """
                INSERT INTO transaction_records
                    (batch_id, source, source_transaction_id, amount, currency, occurred_at)
                VALUES
                    (@BatchId, @Source, 'missing-amount', NULL, 'ZAR', @OccurredAt);
                """,
                new { BatchId = batchId.Value, Source = source, OccurredAt = occurredAt },
                PostgresErrorCodes.NotNullViolation);
            Assert.Equal("amount", missingAmount.ColumnName);

            var missingCurrency = await ExpectDatabaseRejectionAsync(
                connection,
                """
                INSERT INTO transaction_records
                    (batch_id, source, source_transaction_id, amount, currency, occurred_at)
                VALUES
                    (@BatchId, @Source, 'missing-currency', 1, NULL, @OccurredAt);
                """,
                new { BatchId = batchId.Value, Source = source, OccurredAt = occurredAt },
                PostgresErrorCodes.NotNullViolation);
            Assert.Equal("currency", missingCurrency.ColumnName);

            var missingTimestamp = await ExpectDatabaseRejectionAsync(
                connection,
                """
                INSERT INTO transaction_records
                    (batch_id, source, source_transaction_id, amount, currency, occurred_at)
                VALUES
                    (@BatchId, @Source, 'missing-time', 1, 'ZAR', NULL);
                """,
                new { BatchId = batchId.Value, Source = source },
                PostgresErrorCodes.NotNullViolation);
            Assert.Equal("occurred_at", missingTimestamp.ColumnName);

            var missingBatchId = await ExpectDatabaseRejectionAsync(
                connection,
                """
                INSERT INTO transaction_records
                    (batch_id, source, source_transaction_id, amount, currency, occurred_at)
                VALUES
                    (NULL, @Source, 'missing-batch', 1, 'ZAR', @OccurredAt);
                """,
                new { Source = source, OccurredAt = occurredAt },
                PostgresErrorCodes.NotNullViolation);
            Assert.Equal("batch_id", missingBatchId.ColumnName);

            var missingBatch = await ExpectDatabaseRejectionAsync(
                connection,
                validRecord,
                new
                {
                    BatchId = long.MaxValue,
                    Source = source,
                    SourceTransactionId = "missing-batch",
                    Amount = 1m,
                    Currency = "ZAR",
                    OccurredAt = occurredAt
                },
                PostgresErrorCodes.ForeignKeyViolation);
            Assert.Equal("fk_transaction_records_batch_source", missingBatch.ConstraintName);

            var sourceMismatch = await ExpectDatabaseRejectionAsync(
                connection,
                validRecord,
                new
                {
                    BatchId = batchId.Value,
                    Source = mismatchedSource,
                    SourceTransactionId = "source-mismatch",
                    Amount = 1m,
                    Currency = "ZAR",
                    OccurredAt = occurredAt
                },
                PostgresErrorCodes.ForeignKeyViolation);
            Assert.Equal("fk_transaction_records_batch_source", sourceMismatch.ConstraintName);

            await ExpectDatabaseRejectionAsync(
                connection,
                validRecord,
                new
                {
                    BatchId = batchId.Value,
                    Source = source,
                    SourceTransactionId = "out-of-range",
                    Amount = 10_000_000_000_000_000m,
                    Currency = "ZAR",
                    OccurredAt = occurredAt
                },
                PostgresErrorCodes.NumericValueOutOfRange);

            await connection.ExecuteAsync(
                validRecord,
                new
                {
                    BatchId = batchId.Value,
                    Source = source,
                    SourceTransactionId = "duplicate-id",
                    Amount = -12.5m,
                    Currency = "ZAR",
                    OccurredAt = occurredAt
                });
            var duplicate = await ExpectDatabaseRejectionAsync(
                connection,
                validRecord,
                new
                {
                    BatchId = batchId.Value,
                    Source = source,
                    SourceTransactionId = "duplicate-id",
                    Amount = 12.5m,
                    Currency = "ZAR",
                    OccurredAt = occurredAt
                },
                PostgresErrorCodes.UniqueViolation);
            Assert.Equal("uq_transaction_records_source_transaction_id", duplicate.ConstraintName);
        }
        finally
        {
            if (batchId is not null)
            {
                await connection.ExecuteAsync(
                    "DELETE FROM transaction_batches WHERE id = @BatchId;",
                    new { BatchId = batchId.Value });
            }
        }
    }

    private static async Task<PostgresException> ExpectDatabaseRejectionAsync(
        NpgsqlConnection connection,
        string sql,
        object parameters,
        string expectedSqlState)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        var exception = await Assert.ThrowsAsync<PostgresException>(
            async () => await connection.ExecuteAsync(
                new CommandDefinition(sql, parameters, transaction)));
        await transaction.RollbackAsync();

        Assert.Equal(expectedSqlState, exception.SqlState);
        return exception;
    }
}
