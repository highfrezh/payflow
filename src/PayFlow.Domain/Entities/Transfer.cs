using PayFlow.Domain.Common;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Domain.Entities;

/// <summary>
/// A completed movement of money between two wallets, together with the two ledger
/// entries that record it (one debit, one credit, equal amounts).
/// </summary>
public sealed class Transfer
{
    private readonly List<LedgerEntry> _entries = new();

    public Guid Id { get; }
    public TransferType Type { get; }
    public Guid SourceWalletId { get; }
    public Guid DestinationWalletId { get; }
    public Money Amount { get; }
    public TransferStatus Status { get; }
    public DateTimeOffset CreatedAt { get; }
    public IReadOnlyList<LedgerEntry> Entries => _entries;

    private Transfer(Guid id, TransferType type, Guid sourceWalletId, Guid destinationWalletId, Money amount, DateTimeOffset createdAt)
    {
        Id = id;
        Type = type;
        SourceWalletId = sourceWalletId;
        DestinationWalletId = destinationWalletId;
        Amount = amount;
        Status = TransferStatus.Completed;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Moves <paramref name="amount"/> from <paramref name="source"/> to <paramref name="destination"/>
    /// and records the ledger entries. All checks run before any balance changes,
    /// so a failed call leaves both wallets exactly as they were.
    /// </summary>
    /// <param name="newId">Supplies new ids, so the domain never generates them itself.</param>
    /// <param name="now">The time to record, supplied by the caller.</param>
    public static Transfer Execute(
        Func<Guid> newId,
        Wallet source,
        Wallet destination,
        Money amount,
        TransferType type,
        DateTimeOffset now)
    {
        ValidateParticipants(source, destination, amount, type);

        // Check both sides BEFORE changing anything, so we never end up half-done.
        if (!source.Balance.IsGreaterThanOrEqualTo(amount))
        {
            throw new InsufficientFundsException($"Wallet {source.Id} has insufficient funds.");
        }

        _ = destination.Balance.Add(amount); // dry run: throws if the destination balance would overflow

        var transfer = new Transfer(newId(), type, source.Id, destination.Id, amount, now);

        source.Debit(amount);
        transfer._entries.Add(new LedgerEntry(
            newId(), transfer.Id, source.Id, LedgerEntryType.Debit, amount, source.Balance, now));

        destination.Credit(amount);
        transfer._entries.Add(new LedgerEntry(
            newId(), transfer.Id, destination.Id, LedgerEntryType.Credit, amount, destination.Balance, now));

        return transfer;
    }

    private static void ValidateParticipants(Wallet source, Wallet destination, Money amount, TransferType type)
    {
        if (source.Id == destination.Id)
        {
            throw new DomainException("Cannot transfer to the same wallet.");
        }

        if (amount.IsZero)
        {
            throw new DomainException("Transfer amount must be greater than zero.");
        }

        if (amount.Currency != source.Currency || amount.Currency != destination.Currency)
        {
            throw new DomainException("Currency mismatch between the amount and the wallets.");
        }

        if (type == TransferType.Deposit)
        {
            if (!source.IsSystem || destination.IsSystem)
            {
                throw new DomainException("A deposit must move money from the system wallet to a user wallet.");
            }
        }
        else if (source.IsSystem || destination.IsSystem)
        {
            throw new DomainException("A user transfer cannot involve the system wallet.");
        }
    }
}