using AtlasBank.IntegrationTests.Support;
using Dapper;
using Npgsql;
using Xunit;

namespace AtlasBank.IntegrationTests.Database;

public sealed class PostgresConnectivityTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    [Fact]
    public async Task Can_connect_to_the_local_postgresql_service_and_run_a_query()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        var result = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition("SELECT 1", cancellationToken: cancellationToken));

        Assert.Equal(1, result);
    }

    [Fact]
    public async Task Server_is_postgresql_18()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        // server_version_num is major * 10000 + minor, e.g. 180007 for PostgreSQL 18.7.
        var versionNumber = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition("SELECT current_setting('server_version_num')::int", cancellationToken: cancellationToken));

        Assert.InRange(versionNumber, 180000, 189999);
    }
}
