namespace AtlasBank.Application.Readiness;

/// <summary>Outcome of a readiness check. Deliberately carries no diagnostic detail.</summary>
public sealed record ReadinessReport(bool IsReady);
