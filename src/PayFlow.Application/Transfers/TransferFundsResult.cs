namespace PayFlow.Application.Transfers;

public sealed record TransferFundsResult(
    Guid TransferId,
    decimal Amount,
    string Currency,
    decimal SenderBalanceAfter,
    DateTimeOffset CreatedAt);