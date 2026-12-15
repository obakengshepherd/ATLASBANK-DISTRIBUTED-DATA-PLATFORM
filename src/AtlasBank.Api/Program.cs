using AtlasBank.Api.Diagnostics;
using AtlasBank.Application.Readiness;
using AtlasBank.Infrastructure;
using AtlasBank.Infrastructure.Database;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<ReadinessService>();
builder.Services.AddInfrastructure();

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseReadinessHealthCheck>("postgresql", tags: ["ready"]);

var app = builder.Build();

// Migrations run before the application starts accepting requests. A connectivity or script failure throws,
// so the process exits with a clear error instead of serving traffic with an unmigrated or unreachable database.
if (app.Configuration.GetValue("Database:ApplyMigrationsOnStartup", true))
{
    app.Services.GetRequiredService<DatabaseMigrator>().Migrate();
}
else
{
    app.Logger.LogWarning("Database migrations on startup are disabled (Database:ApplyMigrationsOnStartup=false).");
}

// Liveness: no checks are executed, so it never depends on PostgreSQL.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});

// Readiness: runs the checks tagged "ready" (PostgreSQL reachability). 200 = ready, 503 = not ready.
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});

app.Run();
