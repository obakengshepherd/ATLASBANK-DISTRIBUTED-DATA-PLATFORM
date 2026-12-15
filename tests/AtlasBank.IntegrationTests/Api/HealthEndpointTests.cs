using System.Net;
using AtlasBank.IntegrationTests.Support;
using Dapper;
using Npgsql;
using Xunit;

namespace AtlasBank.IntegrationTests.Api;

/// <summary>Health endpoints with a reachable PostgreSQL service (P1-AC-08, P1-AC-09).</summary>
public sealed class HealthEndpointTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    [Fact]
    public async Task Liveness_returns_200_healthy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new AtlasBankApiFactory(database.ConnectionString, applyMigrationsOnStartup: true);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live", cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    public async Task Readiness_returns_200_healthy_when_the_database_is_reachable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new AtlasBankApiFactory(database.ConnectionString, applyMigrationsOnStartup: true);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready", cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    public async Task Startup_applies_the_pending_migrations()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new AtlasBankApiFactory(database.ConnectionString, applyMigrationsOnStartup: true);
        using var client = factory.CreateClient(); // creating the client starts the application, which migrates first

        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        var journalRows = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*)::int FROM public.schema_versions",
            cancellationToken: cancellationToken));

        Assert.True(journalRows >= 1, "Expected the technical migration to be recorded in the DbUp journal.");
    }
}
