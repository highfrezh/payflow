using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Infrastructure.Persistence.Converters;

/// <summary>Translates between the domain <see cref="Currency"/> and its 3-letter code in the database.</summary>
public sealed class CurrencyConverter : ValueConverter<Currency, string>
{
    public CurrencyConverter()
        : base(currency => currency.Code, code => Currency.FromCode(code))
    {
    }
}