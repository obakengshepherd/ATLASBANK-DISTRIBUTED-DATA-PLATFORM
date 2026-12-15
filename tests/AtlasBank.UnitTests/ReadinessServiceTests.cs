using AtlasBank.Application.Readiness;
using Xunit;

namespace AtlasBank.UnitTests;

public sealed class ReadinessServiceTests
{
    [Fact]
    public async Task Reports_ready_when_the_database_is_reachable()
    {
        var service = new ReadinessService(new FakeProbe(reachable: true));

        var report = await service.CheckAsync(TestContext.Current.CancellationToken);

        Assert.True(report.IsReady);
    }

    [Fact]
    public async Task Reports_not_ready_when_the_database_is_unreachable()
    {
        var service = new ReadinessService(new FakeProbe(reachable: false));

        var report = await service.CheckAsync(TestContext.Current.CancellationToken);

        Assert.False(report.IsReady);
    }

    private sealed class FakeProbe(bool reachable) : IDatabaseConnectivityProbe
    {
        public Task<bool> CanConnectAsync(CancellationToken cancellationToken) => Task.FromResult(reachable);
    }
}
