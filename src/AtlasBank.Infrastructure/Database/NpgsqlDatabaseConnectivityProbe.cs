using AtlasBank.Application.Readiness;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AtlasBank.Infrastructure.Database;

/// <summary>Checks PostgreSQL reachability with a bounded, parameter-free <c>SELECT 1</c>.</summary>
internal sealed class NpgsqlDatabaseConnectivityProbe(
    NpgsqlDataSource dataSource,
    ILogger<NpgsqlDatabaseConnectivityProbe> logger) : IDatabaseConnectivityProbe
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);

    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProbeTimeout);

        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(timeout.Token);
            var result = await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("SELECT 1", cancellationToken: timeout.Token));

            return result == 1;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the exception type is logged: never the message, connection string or credentials.
            logger.LogWarning("PostgreSQL readiness probe failed ({ExceptionType}).", exception.GetType().Name);
            return false;
        }
    }
}
