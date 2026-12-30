namespace AtlasBank.Api.Contracts;

public sealed record TransactionBatchRequest(
    string Source,
    IReadOnlyList<TransactionRequest>? Transactions)
{
    private const decimal MaximumAmount = 9_999_999_999_999_999.9999m;

    public static string? ValidateTransactions(IReadOnlyList<TransactionRequest> transactions)
    {
        foreach (var transaction in transactions)
        {
            if (transaction is null)
            {
                return "Transaction entries cannot be null.";
            }

            if (string.IsNullOrWhiteSpace(transaction.SourceTransactionId))
            {
                return "Each transaction requires a source transaction ID.";
            }

            if (transaction.Currency is null ||
                transaction.Currency.Length != 3 ||
                transaction.Currency.Any(character => character is < 'A' or > 'Z'))
            {
                return "Currency must be a three-letter uppercase code.";
            }

            if (transaction.Amount < -MaximumAmount || transaction.Amount > MaximumAmount)
            {
                return "Transaction amount must fit PostgreSQL numeric(20,4).";
            }

            if (decimal.Round(transaction.Amount, 4) != transaction.Amount)
            {
                return "Transaction amount cannot have more than four decimal places.";
            }

            if (transaction.OccurredAt == default)
            {
                return "Each transaction requires a valid occurrence timestamp.";
            }
        }

        return null;
    }
}

public sealed record TransactionRequest(
    string SourceTransactionId,
    decimal Amount,
    string Currency,
    DateTimeOffset OccurredAt);

public sealed record TransactionBatchResponse(
    long BatchId,
    int AcceptedCount,
    DateTimeOffset ReceivedAt);
