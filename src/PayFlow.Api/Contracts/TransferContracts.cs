namespace PayFlow.Api.Contracts;

public sealed record TransferRequest(
    Guid DestinationWalletId,
    decimal Amount,
    string Currency = "NGN");

public sealed record TransferResponse(
    Guid TransferId,
    decimal Amount,
    string Currency,
    decimal NewBalance,
    DateTimeOffset CreatedAt);
