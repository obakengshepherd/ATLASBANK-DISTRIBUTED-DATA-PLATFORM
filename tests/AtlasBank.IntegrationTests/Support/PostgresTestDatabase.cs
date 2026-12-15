using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace AtlasBank.IntegrationTests.Support;

/// <summary>
/// Creates a brand-new, uniquely named database on the real PostgreSQL service for one test class and drops it
/// afterwards, so tests never depend on (or modify) the developer's own "atlasbank" database or its state.
/// </summary>
/// <remarks>
/// The server is located through the same configuration key as the application, <c>ConnectionStrings:AtlasBank</c>,
/// read from the environment variable <c>ConnectionStrings__AtlasBank</c> (wins) or from .NET User Secrets.
/// The configured login must be allowed to create databases; the local Compose user is.
/// </remarks>
public sealed class PostgresTestDatabase : IAsyncLifetime
{
    // xUnit runs test classes in parallel; PostgreSQL can reject concurrent CREATE DATABASE calls that copy
    // the same template database, so creation is serialised within this test process.
    private static readonly SemaphoreSlim CreateDatabaseLock = new(1, 1);

    private NpgsqlConnectionStringBuilder? _serverConnection;

    // Generated internally (GUID hex), so interpolating it as a quoted identifier cannot carry untrusted input.
    public string DatabaseName { get; } = $"atlasbank_it_{Guid.NewGuid():N}";

    /// <summary>Connection string of the temporary database. Contains credentials: never print it.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        var configured = LoadConfiguredConnectionString();
        _serverConnection = new NpgsqlConnectionStringBuilder(configured) { Pooling = false };

        var cancellationToken = TestContext.Current.CancellationToken;

        await CreateDatabaseLock.WaitAsync(cancellationToken);
        try
        {
            await using var connection = new NpgsqlConnection(_serverConnection.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition(
                $"CREATE DATABASE \"{DatabaseName}\"",
                cancellationToken: cancellationToken));
        }
        finally
        {
            CreateDatabaseLock.Release();
        }

        ConnectionString = new NpgsqlConnectionStringBuilder(configured)
        {
            Database = DatabaseName,
            Pooling = false
        }.ConnectionString;
    }

    public async ValueTask DisposeAsync()
    {
        if (_serverConnection is null)
        {
            return;
        }

        await using var connection = new NpgsqlConnection(_serverConnection.ConnectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync($"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)");
    }

    private static string LoadConfiguredConnectionString()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets(typeof(PostgresTestDatabase).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("AtlasBank");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Integration tests need the local PostgreSQL service. Start it with Docker Compose and set " +
                "'ConnectionStrings:AtlasBank' (User Secrets) or the 'ConnectionStrings__AtlasBank' environment variable.");
        }

        return connectionString;
    }
}
