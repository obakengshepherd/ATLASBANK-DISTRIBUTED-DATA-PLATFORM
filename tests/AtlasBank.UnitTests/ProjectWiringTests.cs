using AtlasBank.Application.Readiness;
using AtlasBank.Domain;
using Xunit;

namespace AtlasBank.UnitTests;

public sealed class ProjectWiringTests
{
    [Fact]
    public void Unit_test_project_is_discoverable_and_references_the_layers_under_test()
    {
        Assert.Equal("AtlasBank.Domain", typeof(DomainAssemblyMarker).Assembly.GetName().Name);
        Assert.Equal("AtlasBank.Application", typeof(ReadinessService).Assembly.GetName().Name);
    }
}
