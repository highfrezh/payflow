using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Infrastructure.Persistence.Converters;

/// <summary>
/// Translates between the domain <see cref="Money"/> and a plain whole number of kobo in the database.
/// PayFlow is NGN-only, so the currency is restored as NGN when reading.
/// If more currencies are ever supported, replace this with a mapping that also stores the currency.
/// </summary>
public sealed class MoneyConverter : ValueConverter<Money, long>
{
    public MoneyConverter()
        : base(money => money.Kobo, kobo => Money.FromKobo(kobo, Currency.NGN))
    {
    }
}