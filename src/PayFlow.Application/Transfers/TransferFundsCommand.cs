namespace PayFlow.Application.Transfers;

/// <summary>A request to send money. The source wallet is NOT included: it is always the caller's own wallet.</summary>
/// <param name="UserId">The logged-in user sending the money.</param>
/// <param name="DestinationWalletId">The wallet receiving the money.</param>
/// <param name="Amount">The amount in naira, for example 2000 or 10.50.</param>
/// <param name="Currency">Must be NGN.</param>
/// <param name="IdempotencyKey">Chosen by the client. Sending the same key again never moves money twice.</param>
public sealed record TransferFundsCommand(
    Guid UserId,
    Guid DestinationWalletId,
    decimal Amount,
    string Currency,
    string IdempotencyKey);
