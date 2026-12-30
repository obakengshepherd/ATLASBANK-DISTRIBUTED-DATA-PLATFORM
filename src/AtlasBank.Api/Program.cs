using AtlasBank.Api.Endpoints;
using DbUp;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Postgres");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));

    var upgradeResult = DeployChanges.To
        .PostgresqlDatabase(connectionString)
        .WithScriptsEmbeddedInAssembly(typeof(Program).Assembly)
        .LogToConsole()
        .Build()
        .PerformUpgrade();

    if (!upgradeResult.Successful)
    {
        throw new InvalidOperationException("Database migration failed.", upgradeResult.Error);
    }
}

var app = builder.Build();

app.MapHealthEndpoints();
app.MapTransactionEndpoints();
app.MapReconciliationEndpoints();

app.Run();

public partial class Program { }
