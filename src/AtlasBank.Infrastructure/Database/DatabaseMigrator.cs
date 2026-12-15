using DbUp;
using DbUp.Engine;
using Microsoft.Extensions.Logging;

namespace AtlasBank.Infrastructure.Database;

/// <summary>
/// Applies the ordered SQL scripts from <c>database/migrations/</c> with DbUp. Each script runs in its own
/// transaction and is recorded in the DbUp journal, so running the migrator again is a no-op until a new script exists.
/// </summary>
public sealed class DatabaseMigrator(string connectionString, ILogger<DatabaseMigrator> logger)
{
    private const string ScriptResourcePrefix = "AtlasBank.Migrations.";
    private const string JournalSchema = "public";
    private const string JournalTable = "schema_versions";

    /// <exception cref="DatabaseMigrationException">PostgreSQL is unreachable or a script failed.</exception>
    public MigrationResult Migrate()
    {
        UpgradeEngine engine = DeployChanges.To
            .PostgresqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(
                typeof(DatabaseMigrator).Assembly,
                resourceName => resourceName.StartsWith(ScriptResourcePrefix, StringComparison.Ordinal))
            .JournalToPostgresqlTable(JournalSchema, JournalTable)
            .WithTransactionPerScript()
            .LogToNowhere()
            .Build();

        if (!engine.TryConnect(out var connectionError))
        {
            // The driver's message describes the failure (for example refused connection or failed authentication);
            // it does not include the connection string.
            logger.LogError("Database migration aborted: unable to connect to PostgreSQL. {Reason}", connectionError);
            throw new DatabaseMigrationException(
                "Unable to connect to PostgreSQL to apply database migrations. " +
                "Check that the database is running and that 'ConnectionStrings:AtlasBank' is correct.");
        }

        var pendingScripts = engine.GetScriptsToExecute();
        if (pendingScripts.Count == 0)
        {
            logger.LogInformation("Database schema is up to date; no migrations to apply.");
            return new MigrationResult([]);
        }

        logger.LogInformation("Applying {PendingCount} pending database migration script(s).", pendingScripts.Count);

        var result = engine.PerformUpgrade();
        if (!result.Successful)
        {
            var failedScript = result.ErrorScript?.Name ?? "(unknown script)";
            logger.LogError(result.Error, "Database migration failed in script {ScriptName}.", failedScript);
            throw new DatabaseMigrationException(
                $"Database migration failed in script '{failedScript}'. Earlier scripts in this run were applied; the failed script was rolled back.",
                result.Error);
        }

        var executedScripts = result.Scripts.Select(script => script.Name).ToList();
        foreach (var scriptName in executedScripts)
        {
            logger.LogInformation("Applied migration script {ScriptName}.", scriptName);
        }

        return new MigrationResult(executedScripts);
    }
}
