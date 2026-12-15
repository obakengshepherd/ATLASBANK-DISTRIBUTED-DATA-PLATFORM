namespace AtlasBank.Domain;

/// <summary>
/// Phase 1 deliberately contains no domain types: business entities, identity, idempotency and
/// reconciliation rules belong to later phases. This marker only anchors the assembly so that the
/// dependency-boundary tests can inspect it. Remove it when the first real domain type exists.
/// </summary>
public static class DomainAssemblyMarker;
