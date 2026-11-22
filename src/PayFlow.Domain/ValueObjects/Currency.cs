using PayFlow.Domain.Common;

namespace PayFlow.Domain.ValueObjects;

/// <summary>An ISO-4217 style currency code such as NGN. Compared by value.</summary>
public sealed record Currency
{
    public static readonly Currency NGN = FromCode("NGN");

    public string Code { get; }

    private Currency(string code) => Code = code;

    public static Currency FromCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
        {
            throw new DomainException("Currency code must be exactly 3 uppercase letters.");
        }

        return new Currency(code);
    }

    public override string ToString() => Code;
}