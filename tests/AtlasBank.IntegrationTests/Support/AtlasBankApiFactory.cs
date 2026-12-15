using AtlasBank.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace AtlasBank.IntegrationTests.Support;

/// <summary>Starts the real AtlasBank API in-process against the given PostgreSQL connection string.</summary>
internal sealed class AtlasBankApiFactory(string connectionString, bool applyMigrationsOnStartup)
    : WebApplicationFactory<ApiAssemblyMarker>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" (not "Development") so that developer User Secrets are never loaded into the application under test.
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:AtlasBank"] = connectionString,
                ["Database:ApplyMigrationsOnStartup"] = applyMigrationsOnStartup ? "true" : "false"
            });
        });
    }
}
