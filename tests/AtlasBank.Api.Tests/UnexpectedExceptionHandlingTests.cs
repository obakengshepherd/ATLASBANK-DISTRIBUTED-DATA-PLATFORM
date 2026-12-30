using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AtlasBank.Api.Tests;

public sealed class UnexpectedExceptionHandlingTests
{
    [Fact]
    public async Task Unexpected_exception_returns_generic_problem_without_internal_details()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter, ExceptionInjectionStartupFilter>()));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/__test/unexpected");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(System.Net.HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("An unexpected error occurred.", body);
        Assert.DoesNotContain("test-only-secret-detail", body);
        Assert.DoesNotContain("InvalidOperationException", body);
        Assert.DoesNotContain(" at ", body);
    }

    private sealed class ExceptionInjectionStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.Use(async (context, nextMiddleware) =>
                {
                    if (context.Request.Path == "/__test/unexpected")
                    {
                        throw new InvalidOperationException("test-only-secret-detail");
                    }

                    await nextMiddleware();
                });
            };
    }
}
