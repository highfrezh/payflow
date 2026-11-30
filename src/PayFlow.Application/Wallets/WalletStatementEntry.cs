namespace PayFlow.Application.Wallets;

/// <summary>One ledger transaction line in a wallet's account statement.</summary>
public sealed record WalletStatementEntry(
    Guid EntryId,
    Guid TransferId,
    string Direction,
    decimal Amount,
    string Currency,
    decimal BalanceAfter,
    DateTimeOffset CreatedAt);
