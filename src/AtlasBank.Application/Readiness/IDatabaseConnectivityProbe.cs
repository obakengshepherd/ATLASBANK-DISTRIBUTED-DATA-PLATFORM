namespace AtlasBank.Application.Readiness;

/// <summary>
/// Port through which the application asks whether the database can currently be reached.
/// Implemented by Infrastructure; the application never sees a concrete database type.
/// </summary>
public interface IDatabaseConnectivityProbe
{
    /// <summary>
    /// Returns <c>true</c> when the database accepted a connection and answered a trivial query,
    /// otherwise <c>false</c>. Implementations must not throw for an unreachable database and must not
    /// expose connection details.
    /// </summary>
    Task<bool> CanConnectAsync(CancellationToken cancellationToken);
}
