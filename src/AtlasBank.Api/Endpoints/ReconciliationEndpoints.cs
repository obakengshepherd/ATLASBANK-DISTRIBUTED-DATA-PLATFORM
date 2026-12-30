using AtlasBank.Api.Contracts;
using Dapper;
using Npgsql;

namespace AtlasBank.Api.Endpoints;

public static class ReconciliationEndpoints
{
    public static IEndpointRouteBuilder MapReconciliationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
            "/reconciliations",
            async (
                ReconciliationRequest? request,
                IServiceProvider services,
                ILogger<Program> logger,
                CancellationToken cancellationToken) =>
            {
                if (request is null || string.IsNullOrWhiteSpace(request.Source))
                {
                    return Results.BadRequest(new { error = "A source is required." });
                }

                var dataSource = services.GetService<NpgsqlDataSource>();
                if (dataSource is null)
                {
                    return Results.Problem(
                        "Database connection is not configured.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }

                var createdAt = DateTimeOffset.UtcNow;

                try
                {
                    await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
                    await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

                    var runId = await connection.ExecuteScalarAsync<long>(
                        new CommandDefinition(
                            """
                            INSERT INTO reconciliation_runs (source, created_at)
                            VALUES (@Source, @CreatedAt)
                            RETURNING id;
                            """,
                            new { request.Source, CreatedAt = createdAt },
                            transaction,
                            cancellationToken: cancellationToken));

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            """
                            INSERT INTO reconciliation_results
                                (reconciliation_run_id, transaction_record_id, reference_transaction_id, outcome)
                            SELECT
                                @RunId,
                                ingested.id,
                                reference.id,
                                CASE
                                    WHEN ingested.id IS NULL THEN 'unmatched_reference'
                                    WHEN reference.id IS NULL THEN 'unmatched_ingested'
                                    WHEN ingested.amount = reference.amount
                                     AND ingested.currency = reference.currency
                                     AND ingested.occurred_at = reference.occurred_at THEN 'matched'
                                    ELSE 'discrepant'
                                END
                            FROM
                                (SELECT * FROM transaction_records WHERE source = @Source) AS ingested
                            FULL OUTER JOIN
                                (SELECT * FROM reference_transactions WHERE source = @Source) AS reference
                                ON ingested.source = reference.source
                               AND ingested.source_transaction_id = reference.source_transaction_id;
                            """,
                            new { RunId = runId, request.Source },
                            transaction,
                            cancellationToken: cancellationToken));

                    var counts = await connection.QuerySingleAsync<ReconciliationCounts>(
                        new CommandDefinition(
                            """
                            SELECT
                                COUNT(*) FILTER (WHERE outcome = 'matched') AS MatchedCount,
                                COUNT(*) FILTER (WHERE outcome = 'discrepant') AS DiscrepantCount,
                                COUNT(*) FILTER (WHERE outcome = 'unmatched_ingested') AS UnmatchedIngestedCount,
                                COUNT(*) FILTER (WHERE outcome = 'unmatched_reference') AS UnmatchedReferenceCount
                            FROM reconciliation_results
                            WHERE reconciliation_run_id = @RunId;
                            """,
                            new { RunId = runId },
                            transaction,
                            cancellationToken: cancellationToken));

                    await transaction.CommitAsync(cancellationToken);

                    return Results.Ok(new ReconciliationRunResponse(
                        runId,
                        request.Source,
                        createdAt,
                        counts.MatchedCount,
                        counts.DiscrepantCount,
                        counts.UnmatchedIngestedCount,
                        counts.UnmatchedReferenceCount));
                }
                catch (PostgresException exception)
                {
                    logger.LogError(exception, "Reconciliation processing failed.");
                    return Results.Problem(
                        "Reconciliation could not be completed.",
                        statusCode: StatusCodes.Status500InternalServerError);
                }
                catch (NpgsqlException exception)
                {
                    logger.LogError(exception, "Reconciliation database operation failed.");
                    return Results.Problem(
                        "The database is unavailable.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }
            });

        endpoints.MapGet(
            "/reconciliations/{runId:long}/results",
            async (
                long runId,
                IServiceProvider services,
                ILogger<Program> logger,
                CancellationToken cancellationToken) =>
            {
                var dataSource = services.GetService<NpgsqlDataSource>();
                if (dataSource is null)
                {
                    return Results.Problem(
                        "Database connection is not configured.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }

                try
                {
                    await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
                    var source = await connection.QuerySingleOrDefaultAsync<string>(
                        new CommandDefinition(
                            "SELECT source FROM reconciliation_runs WHERE id = @RunId;",
                            new { RunId = runId },
                            cancellationToken: cancellationToken));
                    if (source is null)
                    {
                        return Results.NotFound();
                    }

                    var resultRows = await connection.QueryAsync<ReconciliationResultRow>(
                        new CommandDefinition(
                            """
                            SELECT
                                result.id AS ResultId,
                                result.outcome AS Outcome,
                                result.transaction_record_id AS TransactionRecordId,
                                result.reference_transaction_id AS ReferenceTransactionId,
                                COALESCE(ingested.source_transaction_id, reference.source_transaction_id)
                                    AS SourceTransactionId,
                                CASE
                                    WHEN result.outcome = 'discrepant' THEN
                                        ARRAY_REMOVE(
                                            ARRAY[
                                                CASE WHEN ingested.amount <> reference.amount THEN 'amount' END,
                                                CASE WHEN ingested.currency <> reference.currency THEN 'currency' END,
                                                CASE WHEN ingested.occurred_at <> reference.occurred_at THEN 'occurred_at' END
                                            ]::text[],
                                            NULL::text)
                                    ELSE ARRAY[]::text[]
                                END AS Discrepancies
                            FROM reconciliation_results AS result
                            LEFT JOIN transaction_records AS ingested
                                ON ingested.id = result.transaction_record_id
                            LEFT JOIN reference_transactions AS reference
                                ON reference.id = result.reference_transaction_id
                            WHERE result.reconciliation_run_id = @RunId
                            ORDER BY result.id;
                            """,
                            new { RunId = runId },
                            cancellationToken: cancellationToken));

                    var results = resultRows.Select(result => new ReconciliationResultResponse(
                        result.ResultId,
                        result.Outcome,
                        result.TransactionRecordId,
                        result.ReferenceTransactionId,
                        result.SourceTransactionId,
                        result.Discrepancies.Cast<string>().ToArray()));

                    return Results.Ok(new ReconciliationResultsResponse(runId, source, results.ToArray()));
                }
                catch (PostgresException exception)
                {
                    logger.LogError(exception, "Reconciliation results could not be read.");
                    return Results.Problem(
                        "Reconciliation results could not be read.",
                        statusCode: StatusCodes.Status500InternalServerError);
                }
                catch (NpgsqlException exception)
                {
                    logger.LogError(exception, "Reconciliation result database operation failed.");
                    return Results.Problem(
                        "The database is unavailable.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }
            });

        return endpoints;
    }

    private sealed record ReconciliationCounts(
        long MatchedCount,
        long DiscrepantCount,
        long UnmatchedIngestedCount,
        long UnmatchedReferenceCount);

    private sealed record ReconciliationResultRow(
        long ResultId,
        string Outcome,
        long? TransactionRecordId,
        long? ReferenceTransactionId,
        string SourceTransactionId,
        Array Discrepancies);
}
