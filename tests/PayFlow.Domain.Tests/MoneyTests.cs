using System.Globalization;
using PayFlow.Domain.Common;
using PayFlow.Domain.ValueObjects;
using Xunit;

namespace PayFlow.Domain.Tests;

public class MoneyTests
{
    private static Money Naira(string amount) =>
        Money.FromNaira(decimal.Parse(amount, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("2000", 200000)]
    [InlineData("10.50", 1050)]
    [InlineData("0.01", 1)]
    [InlineData("0", 0)]
    public void FromNaira_converts_to_whole_kobo(string naira, long expectedKobo)
    {
        Assert.Equal(expectedKobo, Naira(naira).Kobo);
    }

    [Fact]
    public void FromNaira_rejects_more_than_two_decimal_places()
    {
        Assert.Throws<DomainException>(() => Naira("0.005"));
    }

    [Fact]
    public void FromNaira_rejects_negative_amounts()
    {
        Assert.Throws<DomainException>(() => Naira("-1"));
    }

    [Fact]
    public void FromKobo_rejects_negative_amounts()
    {
        Assert.Throws<DomainException>(() => Money.FromKobo(-1, Currency.NGN));
    }

    [Fact]
    public void Add_returns_the_sum()
    {
        var result = Naira("4000").Add(Naira("2000"));

        Assert.Equal(Naira("6000"), result);
    }

    [Fact]
    public void Add_throws_instead_of_overflowing()
    {
        var max = Money.FromKobo(long.MaxValue, Currency.NGN);

        Assert.Throws<DomainException>(() => max.Add(Money.FromKobo(1, Currency.NGN)));
    }

    [Fact]
    public void Subtract_returns_the_difference()
    {
        var result = Naira("10000").Subtract(Naira("2000"));

        Assert.Equal(Naira("8000"), result);
    }

    [Fact]
    public void Subtract_allows_a_result_of_exactly_zero()
    {
        Assert.True(Naira("500").Subtract(Naira("500")).IsZero);
    }

    [Fact]
    public void Subtract_throws_when_result_would_be_negative()
    {
        Assert.Throws<DomainException>(() => Naira("100").Subtract(Naira("100.01")));
    }

    [Fact]
    public void Operations_reject_mixed_currencies()
    {
        var usd = Money.FromKobo(100, Currency.FromCode("USD"));

        Assert.Throws<DomainException>(() => Naira("1").Add(usd));
        Assert.Throws<DomainException>(() => Naira("1").Subtract(usd));
        Assert.Throws<DomainException>(() => Naira("1").IsGreaterThanOrEqualTo(usd));
    }

    [Fact]
    public void IsGreaterThanOrEqualTo_compares_amounts()
    {
        Assert.True(Naira("10").IsGreaterThanOrEqualTo(Naira("10")));
        Assert.True(Naira("10").IsGreaterThanOrEqualTo(Naira("9.99")));
        Assert.False(Naira("9.99").IsGreaterThanOrEqualTo(Naira("10")));
    }

    [Fact]
    public void Money_with_the_same_amount_and_currency_is_equal()
    {
        Assert.Equal(Naira("2000"), Money.FromKobo(200000, Currency.NGN));
    }

    [Fact]
    public void Currency_code_must_be_three_uppercase_letters()
    {
        Assert.Throws<DomainException>(() => Currency.FromCode("ng"));
        Assert.Throws<DomainException>(() => Currency.FromCode("ngn"));
        Assert.Throws<DomainException>(() => Currency.FromCode(""));
    }

    [Fact]
    public void ToString_formats_as_naira()
    {
        Assert.Equal("NGN 2,000.00", Naira("2000").ToString());
    }
}