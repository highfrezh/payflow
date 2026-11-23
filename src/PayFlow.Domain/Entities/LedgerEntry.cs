using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Domain.Entities;

/// <summary>
/// One line in the books: money leaving or entering one wallet. Immutable once created.
/// Only <see cref="Transfer"/> can create entries.
/// </summary>
public sealed class LedgerEntry
{
    public Guid Id { get; }
    public Guid TransferId { get; }
    public Guid WalletId { get; }
    public LedgerEntryType Type { get; }
    public Money Amount { get; }

    /// <summary>The wallet balance immediately after this entry was applied.</summary>
    public Money BalanceAfter { get; }

    public DateTimeOffset CreatedAt { get; }

    internal LedgerEntry(
        Guid id,
        Guid transferId,
        Guid walletId,
        LedgerEntryType type,
        Money amount,
        Money balanceAfter,
        DateTimeOffset createdAt)
    {
        Id = id;
        TransferId = transferId;
        WalletId = walletId;
        Type = type;
        Amount = amount;
        BalanceAfter = balanceAfter;
        CreatedAt = createdAt;
    }
}