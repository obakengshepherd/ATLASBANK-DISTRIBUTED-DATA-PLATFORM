using System.Reflection;
using AtlasBank.Application.Readiness;
using AtlasBank.Domain;
using AtlasBank.Infrastructure.Database;
using Xunit;

namespace AtlasBank.UnitTests;

/// <summary>
/// Guards the approved layered-monolith dependency direction (P1-AC-02) by inspecting the compiled assemblies.
/// Domain and Application must stay free of ASP.NET Core and of concrete database/migration libraries.
/// </summary>
public sealed class ArchitectureBoundaryTests
{
    private static readonly string[] OuterLayers =
    [
        "AtlasBank.Infrastructure",
        "AtlasBank.Api"
    ];

    private static readonly string[] FrameworkAndDatabaseLibraries =
    [
        "Microsoft.AspNetCore",
        "Npgsql",
        "Dapper",
        "DbUp",
        "dbup"
    ];

    [Fact]
    public void Domain_depends_on_no_other_layer_and_no_web_or_database_library()
    {
        var references = ReferencedAssemblyNames(typeof(DomainAssemblyMarker).Assembly);

        AssertNoReferencesStartingWith(references, ["AtlasBank.Application", .. OuterLayers, .. FrameworkAndDatabaseLibraries]);
    }

    [Fact]
    public void Application_depends_on_no_outer_layer_and_no_web_or_database_library()
    {
        var references = ReferencedAssemblyNames(typeof(ReadinessService).Assembly);

        AssertNoReferencesStartingWith(references, [.. OuterLayers, .. FrameworkAndDatabaseLibraries]);
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_api()
    {
        var references = ReferencedAssemblyNames(typeof(DatabaseMigrator).Assembly);

        AssertNoReferencesStartingWith(references, ["AtlasBank.Api"]);
    }

    private static List<string> ReferencedAssemblyNames(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(name => name.Name ?? string.Empty).ToList();

    private static void AssertNoReferencesStartingWith(IEnumerable<string> references, IEnumerable<string> forbiddenPrefixes)
    {
        var violations = references
            .Where(reference => forbiddenPrefixes.Any(prefix => reference.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();

        Assert.Empty(violations);
    }
}
