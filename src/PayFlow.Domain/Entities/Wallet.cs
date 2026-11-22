using PayFlow.Domain.Common;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Domain.Entities;

/// <summary>
/// Holds a balance in one currency. The balance can only change through
/// <see cref="Credit"/> and <see cref="Debit"/>, so the rules below cannot be bypassed.
/// </summary>
public sealed class Wallet
{
    public Guid Id { get; }

    /// <summary>The owning user. Null only for the system funding wallet.</summary>
    public Guid? UserId { get; }

    public Currency Currency { get; }

    public Money Balance { get; private set; }

    public bool IsSystem { get; }

    private Wallet(Guid id, Guid? userId, Currency currency, Money balance, bool isSystem)
    {
        Id = id;
        UserId = userId;
        Currency = currency;
        Balance = balance;
        IsSystem = isSystem;
    }

    /// <summary>Creates an empty wallet for a user.</summary>
    public static Wallet Create(Guid id, Guid userId, Currency currency)
    {
        if (id == Guid.Empty)
        {
            throw new DomainException("Wallet id is required.");
        }

        if (userId == Guid.Empty)
        {
            throw new DomainException("User id is required.");
        }

        return new Wallet(id, userId, currency, Money.Zero(currency), isSystem: false);
    }

    /// <summary>
    /// Creates the system funding wallet, pre-loaded with funds. Simulated deposits
    /// are transfers out of this wallet, so every movement of money has two sides.
    /// </summary>
    public static Wallet CreateSystem(Guid id, Money initialFunds)
    {
        if (id == Guid.Empty)
        {
            throw new DomainException("Wallet id is required.");
        }

        return new Wallet(id, null, initialFunds.Currency, initialFunds, isSystem: true);
    }

    public bool IsOwnedBy(Guid userId) => UserId.HasValue && UserId.Value == userId;

    /// <summary>Adds money to the balance.</summary>
    public void Credit(Money amount)
    {
        EnsureValidAmount(amount);
        Balance = Balance.Add(amount);
    }

    /// <summary>Removes money from the balance. Throws if the wallet does not hold enough.</summary>
    public void Debit(Money amount)
    {
        EnsureValidAmount(amount);

        if (!Balance.IsGreaterThanOrEqualTo(amount))
        {
            throw new InsufficientFundsException($"Wallet {Id} has insufficient funds.");
        }

        Balance = Balance.Subtract(amount);
    }

    private void EnsureValidAmount(Money amount)
    {
        if (amount.Currency != Currency)
        {
            throw new DomainException($"Currency mismatch: wallet uses {Currency} but amount is {amount.Currency}.");
        }

        if (amount.IsZero)
        {
            throw new DomainException("Amount must be greater than zero.");
        }
    }
}