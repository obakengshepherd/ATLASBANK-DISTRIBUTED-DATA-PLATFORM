namespace AtlasBank.Api.Contracts;

public sealed record TransactionBatchRequest(
    string Source,
    IReadOnlyList<TransactionRequest>? Transactions);

public sealed record TransactionRequest(
    string SourceTransactionId,
    decimal Amount,
    string Currency,
    DateTimeOffset OccurredAt);

public sealed record TransactionBatchResponse(
    long BatchId,
    int AcceptedCount,
    DateTimeOffset ReceivedAt);
