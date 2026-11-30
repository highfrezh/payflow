namespace PayFlow.Application.Transfers;

public sealed record DepositFundsResult(
    Guid TransferId,
    Guid DestinationWalletId,
    decimal Amount,
    string Currency,
    decimal RecipientBalanceAfter,
    DateTimeOffset CreatedAt,
    bool Replayed = false);
