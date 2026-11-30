namespace PayFlow.Application.Transfers;

/// <summary>An administrative simulated deposit into a user wallet from the system reserve.</summary>
public sealed record DepositFundsCommand(
    Guid AdminUserId,
    Guid DestinationWalletId,
    decimal Amount,
    string Currency,
    string IdempotencyKey);
