namespace AtlasBank.Api.Contracts;

public sealed record ReconciliationRequest(string Source);

public sealed record ReconciliationRunResponse(
    long RunId,
    string Source,
    DateTimeOffset CreatedAt,
    long MatchedCount,
    long DiscrepantCount,
    long UnmatchedIngestedCount,
    long UnmatchedReferenceCount);

public sealed record ReconciliationResultResponse(
    long ResultId,
    string Outcome,
    long? TransactionRecordId,
    long? ReferenceTransactionId,
    string SourceTransactionId,
    string[] Discrepancies);

public sealed record ReconciliationResultsResponse(
    long RunId,
    string Source,
    IReadOnlyList<ReconciliationResultResponse> Results);
