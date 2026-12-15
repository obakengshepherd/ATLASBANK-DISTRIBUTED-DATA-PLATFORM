using AtlasBank.Infrastructure.Database;
using AtlasBank.IntegrationTests.Support;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace AtlasBank.IntegrationTests.Database;

public sealed class DatabaseMigrationTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    private const string TechnicalMigration = "0001_foundation_technical_probe.sql";

    [Fact]
    public async Task Technical_migration_is_applied_once_and_a_second_run_is_a_noop()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var migrator = new DatabaseMigrator(database.ConnectionString, NullLogger<DatabaseMigrator>.Instance);

        var firstRun = migrator.Migrate();
        var secondRun = migrator.Migrate();

        Assert.Contains(firstRun.ExecutedScripts, script => script.EndsWith(TechnicalMigration, StringComparison.Ordinal));
        Assert.Empty(secondRun.ExecutedScripts);

        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        var probeRows = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*)::int FROM atlasbank_system.foundation_probe",
            cancellationToken: cancellationToken));
        var journalRows = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*)::int FROM public.schema_versions",
            cancellationToken: cancellationToken));

        Assert.Equal(1, probeRows);
        Assert.Equal(firstRun.ExecutedScripts.Count, journalRows);
    }
}
