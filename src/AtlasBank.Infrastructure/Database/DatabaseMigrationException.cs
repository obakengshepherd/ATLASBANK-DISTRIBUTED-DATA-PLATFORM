namespace AtlasBank.Infrastructure.Database;

/// <summary>Raised when database migrations cannot be applied. Never contains connection strings or credentials.</summary>
public sealed class DatabaseMigrationException : Exception
{
    public DatabaseMigrationException(string message)
        : base(message)
    {
    }

    public DatabaseMigrationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
