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
                if (request is null ||
                    string.IsNullOrWhiteSpace(request.Source) ||
                    request.Transactions is null ||
                    request.Transactions.Count == 0 ||
                    request.Transactions.Any(transaction =>
                        transaction is null ||
                        string.IsNullOrWhiteSpace(transaction.SourceTransactionId) ||
                        string.IsNullOrWhiteSpace(transaction.Currency) ||
                        transaction.Currency.Length != 3))
                {
                    return Results.BadRequest(new
                    {
                        error = "Provide a source and at least one transaction with an ID and a three-character currency."
                    });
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
                                TransactionCount = request.Transactions.Count
                            },
                            transaction,
                            cancellationToken: cancellationToken));

                    foreach (var record in request.Transactions)
                    {
                        await connection.ExecuteAsync(
                            new CommandDefinition(
                                """
                                INSERT INTO transaction_records
                                    (batch_id, source_transaction_id, amount, currency, occurred_at)
                                VALUES
                                    (@BatchId, @SourceTransactionId, @Amount, @Currency, @OccurredAt);
                                """,
                                new
                                {
                                    BatchId = batchId,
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
                        new TransactionBatchResponse(batchId, request.Transactions.Count, receivedAt),
                        statusCode: StatusCodes.Status201Created);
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
}
