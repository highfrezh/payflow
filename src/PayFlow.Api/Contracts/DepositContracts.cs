namespace PayFlow.Api.Contracts;

public sealed record DepositRequest(
    Guid DestinationWalletId,
    decimal Amount,
    string Currency = "NGN");

public sealed record DepositResponse(
    Guid TransferId,
    Guid DestinationWalletId,
    decimal Amount,
    string Currency,
    decimal RecipientBalanceAfter,
    DateTimeOffset CreatedAt);
