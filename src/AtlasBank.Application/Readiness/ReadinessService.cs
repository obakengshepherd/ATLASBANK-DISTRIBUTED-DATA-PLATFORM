namespace AtlasBank.Application.Readiness;

/// <summary>
/// Use case: is the application ready to serve work? In Phase 1 readiness means the database is reachable.
/// </summary>
public sealed class ReadinessService(IDatabaseConnectivityProbe databaseProbe)
{
    public async Task<ReadinessReport> CheckAsync(CancellationToken cancellationToken)
    {
        var databaseReachable = await databaseProbe.CanConnectAsync(cancellationToken);
        return new ReadinessReport(databaseReachable);
    }
}
