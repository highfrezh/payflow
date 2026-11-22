using System.Globalization;
using PayFlow.Domain.Common;

namespace PayFlow.Domain.ValueObjects;

/// <summary>
/// An amount of money stored as whole kobo (1 NGN = 100 kobo) in a <see cref="long"/>.
/// Never uses floating point, so there are no rounding errors. Immutable and never negative.
/// </summary>
public sealed record Money
{
    public long Kobo { get; }
    public Currency Currency { get; }

    private Money(long kobo, Currency currency)
    {
        if (kobo < 0)
        {
            throw new DomainException("Money cannot be negative.");
        }

        Kobo = kobo;
        Currency = currency;
    }

    public static Money FromKobo(long kobo, Currency currency) => new(kobo, currency);

    public static Money Zero(Currency currency) => new(0, currency);

    /// <summary>Creates NGN money from a naira amount. Rejects more than 2 decimal places instead of rounding.</summary>
    public static Money FromNaira(decimal naira)
    {
        var kobo = naira * 100m;

        if (kobo < 0)
        {
            throw new DomainException("Money cannot be negative.");
        }

        if (kobo != decimal.Truncate(kobo))
        {
            throw new DomainException("NGN amounts support at most 2 decimal places.");
        }

        if (kobo > long.MaxValue)
        {
            throw new DomainException("Amount is too large.");
        }

        return new Money((long)kobo, Currency.NGN);
    }

    public bool IsZero => Kobo == 0;

    public decimal ToNaira() => Kobo / 100m;

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);

        try
        {
            return new Money(checked(Kobo + other.Kobo), Currency);
        }
        catch (OverflowException)
        {
            throw new DomainException("Amount is too large.");
        }
    }

    /// <summary>Subtracts another amount. Throws if the result would be negative.</summary>
    public Money Subtract(Money other)
    {
        EnsureSameCurrency(other);

        if (other.Kobo > Kobo)
        {
            throw new DomainException("Subtraction would result in a negative amount.");
        }

        return new Money(Kobo - other.Kobo, Currency);
    }

    public bool IsGreaterThanOrEqualTo(Money other)
    {
        EnsureSameCurrency(other);
        return Kobo >= other.Kobo;
    }

    private void EnsureSameCurrency(Money other)
    {
        if (Currency != other.Currency)
        {
            throw new DomainException($"Currency mismatch: {Currency} and {other.Currency}.");
        }
    }

    public override string ToString() => $"{Currency} {ToNaira().ToString("N2", CultureInfo.InvariantCulture)}";
}