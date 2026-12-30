using Dapper;
using Npgsql;

namespace AtlasBank.Api.Endpoints;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

        endpoints.MapGet(
            "/health/ready",
            async (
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
                    await connection.ExecuteScalarAsync<int>(
                        new CommandDefinition("SELECT 1", cancellationToken: cancellationToken));

                    return Results.Ok(new { status = "ready", database = "available" });
                }
                catch (NpgsqlException exception)
                {
                    logger.LogWarning(exception, "Database readiness check failed.");
                    return Results.Problem("Database is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
                }
            });

        return endpoints;
    }
}
