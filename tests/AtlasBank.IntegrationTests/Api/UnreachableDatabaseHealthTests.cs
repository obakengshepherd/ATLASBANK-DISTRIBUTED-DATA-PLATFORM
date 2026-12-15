using System.Net;
using System.Net.Sockets;
using AtlasBank.IntegrationTests.Support;
using Npgsql;
using Xunit;

namespace AtlasBank.IntegrationTests.Api;

/// <summary>
/// Readiness must report 503 (without leaking details) while liveness stays 200 when PostgreSQL cannot be reached.
/// Needs no running database: the application is pointed at a loopback port on which nothing is listening.
/// </summary>
public sealed class UnreachableDatabaseHealthTests
{
    [Fact]
    public async Task Readiness_is_unavailable_and_liveness_stays_healthy_when_postgresql_is_unreachable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var closedPort = FindClosedLoopbackPort();
        var connectionString = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = closedPort,
            Database = "atlasbank_unreachable",
            Username = "atlasbank_unreachable",
            Password = "not-a-real-password",
            Timeout = 2,
            Pooling = false
        }.ConnectionString;

        // Migrations are disabled: the application must still start and report its state honestly.
        await using var factory = new AtlasBankApiFactory(connectionString, applyMigrationsOnStartup: false);
        using var client = factory.CreateClient();

        using var readiness = await client.GetAsync("/health/ready", cancellationToken);
        var readinessBody = await readiness.Content.ReadAsStringAsync(cancellationToken);
        using var liveness = await client.GetAsync("/health/live", cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, readiness.StatusCode);
        Assert.Equal("Unhealthy", readinessBody);
        Assert.Equal(HttpStatusCode.OK, liveness.StatusCode);
    }

    /// <summary>Binds an ephemeral loopback port and releases it immediately, leaving a port with no listener.</summary>
    private static int FindClosedLoopbackPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
