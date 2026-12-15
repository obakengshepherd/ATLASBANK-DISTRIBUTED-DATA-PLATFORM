using AtlasBank.Application.Readiness;
using AtlasBank.Infrastructure.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AtlasBank.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Name of the connection string: configuration key <c>ConnectionStrings:AtlasBank</c>.</summary>
    public const string ConnectionStringName = "AtlasBank";

    /// <summary>
    /// Registers Infrastructure services. The connection string is read lazily from <see cref="IConfiguration"/>
    /// when a service is first resolved, so the final configuration (environment variables, User Secrets,
    /// test overrides) is always the one that applies.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton(provider => NpgsqlDataSource.Create(ResolveConnectionString(provider)));

        services.AddSingleton<IDatabaseConnectivityProbe, NpgsqlDatabaseConnectivityProbe>();

        services.AddSingleton(provider => new DatabaseMigrator(
            ResolveConnectionString(provider),
            provider.GetRequiredService<ILogger<DatabaseMigrator>>()));

        return services;
    }

    private static string ResolveConnectionString(IServiceProvider provider)
    {
        var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // The message names the setting only; it never contains a value.
            throw new InvalidOperationException(
                $"The connection string '{ConnectionStringName}' is not configured. " +
                $"Set 'ConnectionStrings:{ConnectionStringName}' with .NET User Secrets, " +
                $"or the 'ConnectionStrings__{ConnectionStringName}' environment variable.");
        }

        return connectionString;
    }
}
