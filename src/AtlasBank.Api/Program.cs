using AtlasBank.Api.Endpoints;
using DbUp;
using Microsoft.AspNetCore.Diagnostics;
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

app.UseExceptionHandler(errorApp =>
    errorApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        if (exception is BadHttpRequestException badRequestException)
        {
            app.Logger.LogInformation("The request could not be parsed.");
            await Results.Problem(
                title: "The request could not be processed.",
                statusCode: badRequestException.StatusCode).ExecuteAsync(context);
            return;
        }

        app.Logger.LogError(exception, "An unhandled exception occurred while processing the request.");
        await Results.Problem(
            title: "An unexpected error occurred.",
            statusCode: StatusCodes.Status500InternalServerError).ExecuteAsync(context);
    }));

app.MapHealthEndpoints();
app.MapTransactionEndpoints();
app.MapReconciliationEndpoints();

app.Run();

public partial class Program { }
