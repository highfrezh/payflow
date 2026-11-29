namespace PayFlow.Application.Transfers;

/// <param name="Replayed">True when this is the saved answer to an earlier request with the same key.</param>
public sealed record TransferFundsResult(
    Guid TransferId,
    decimal Amount,
    string Currency,
    decimal SenderBalanceAfter,
    DateTimeOffset CreatedAt,
    bool Replayed = false);
