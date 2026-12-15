namespace AtlasBank.Infrastructure.Database;

/// <summary>Scripts applied by a single migration run. Empty when the database was already up to date.</summary>
public sealed record MigrationResult(IReadOnlyList<string> ExecutedScripts);
