using AtlasBank.Api.Contracts;
using Dapper;
using Npgsql;

namespace AtlasBank.Api.Endpoints;

public static class TransactionEndpoints
{
    public static IEndpointRouteBuilder MapTransactionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
            "/transactions/batches",
            async (
                TransactionBatchRequest? request,
                IServiceProvider services,
                ILogger<Program> logger,
                CancellationToken cancellationToken) =>
            {
                if (request is null)
                {
                    return Results.BadRequest(new
                    {
                        error = "A transaction batch request is required."
                    });
                }

                if (string.IsNullOrWhiteSpace(request.Source))
                {
                    return Results.BadRequest(new { error = "Source is required." });
                }

                var transactions = request.Transactions;
                if (transactions is null || transactions.Count == 0)
                {
                    return Results.BadRequest(new { error = "At least one transaction is required." });
                }

                var validationError = TransactionBatchRequest.ValidateTransactions(transactions);
                if (validationError is not null)
                {
                    return Results.BadRequest(new { error = validationError });
                }

                var duplicateIdsInBatch = transactions
                    .GroupBy(record => record.SourceTransactionId, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1)
                    .Select(group => group.Key)
                    .ToArray();
                if (duplicateIdsInBatch.Length > 0)
                {
                    return DuplicateTransactions(duplicateIdsInBatch);
                }

                var dataSource = services.GetService<NpgsqlDataSource>();
                if (dataSource is null)
                {
                    return Results.Problem(
                        "Database connection is not configured.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }

                var receivedAt = DateTimeOffset.UtcNow;

                try
                {
                    await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
                    await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

                    var existingDuplicateIds = await FindExistingDuplicateIdsAsync(
                        connection,
                        transaction,
                        request.Source,
                        transactions,
                        cancellationToken);
                    if (existingDuplicateIds.Length > 0)
                    {
                        return DuplicateTransactions(existingDuplicateIds);
                    }

                    var batchId = await connection.ExecuteScalarAsync<long>(
                        new CommandDefinition(
                            """
                            INSERT INTO transaction_batches (source, received_at, transaction_count)
                            VALUES (@Source, @ReceivedAt, @TransactionCount)
                            RETURNING id;
                            """,
                            new
                            {
                                request.Source,
                                ReceivedAt = receivedAt,
                                TransactionCount = transactions.Count
                            },
                            transaction,
                            cancellationToken: cancellationToken));

                    foreach (var record in transactions)
                    {
                        await connection.ExecuteAsync(
                            new CommandDefinition(
                                """
                                INSERT INTO transaction_records
                                    (batch_id, source, source_transaction_id, amount, currency, occurred_at)
                                VALUES
                                    (@BatchId, @Source, @SourceTransactionId, @Amount, @Currency, @OccurredAt);
                                """,
                                new
                                {
                                    BatchId = batchId,
                                    request.Source,
                                    record.SourceTransactionId,
                                    record.Amount,
                                    record.Currency,
                                    OccurredAt = record.OccurredAt.ToUniversalTime()
                                },
                                transaction,
                                cancellationToken: cancellationToken));
                    }

                    await transaction.CommitAsync(cancellationToken);

                    return Results.Json(
                        new TransactionBatchResponse(batchId, transactions.Count, receivedAt),
                        statusCode: StatusCodes.Status201Created);
                }
                catch (PostgresException exception)
                    when (exception.SqlState == PostgresErrorCodes.UniqueViolation &&
                          exception.ConstraintName == "uq_transaction_records_source_transaction_id")
                {
                    logger.LogInformation(exception, "A transaction ID was concurrently accepted for this source.");
                    var duplicateIds = await FindExistingDuplicateIdsAsync(
                        dataSource,
                        request.Source,
                        transactions,
                        cancellationToken);

                    return DuplicateTransactions(duplicateIds);
                }
                catch (PostgresException exception)
                {
                    logger.LogError(exception, "PostgreSQL rejected transaction batch ingestion.");
                    return Results.Problem(
                        "The transaction batch could not be stored.",
                        statusCode: StatusCodes.Status500InternalServerError);
                }
                catch (NpgsqlException exception)
                {
                    logger.LogError(exception, "Transaction batch ingestion failed.");
                    return Results.Problem(
                        "The transaction batch could not be persisted.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }
            });

        return endpoints;
    }

    private static async Task<string[]> FindExistingDuplicateIdsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string source,
        IReadOnlyList<TransactionRequest> transactions,
        CancellationToken cancellationToken)
    {
        var transactionIds = transactions
            .Select(record => record.SourceTransactionId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var duplicateIds = await connection.QueryAsync<string>(
            new CommandDefinition(
                """
                SELECT source_transaction_id
                FROM transaction_records
                WHERE source = @Source
                  AND source_transaction_id = ANY(@TransactionIds);
                """,
                new { Source = source, TransactionIds = transactionIds },
                transaction,
                cancellationToken: cancellationToken));

        return duplicateIds.ToArray();
    }

    private static async Task<string[]> FindExistingDuplicateIdsAsync(
        NpgsqlDataSource dataSource,
        string source,
        IReadOnlyList<TransactionRequest> transactions,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await FindExistingDuplicateIdsAsync(
            connection,
            transaction: null,
            source,
            transactions,
            cancellationToken);
    }

    private static IResult DuplicateTransactions(string[] transactionIds) =>
        Results.Conflict(new
        {
            error = "One or more transaction IDs have already been submitted for this source.",
            duplicateTransactionIds = transactionIds
        });
}
