using System.Globalization;
using PayFlow.Domain.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;
using Xunit;

namespace PayFlow.Domain.Tests;

public class WalletTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();

    private static Money Naira(string amount) =>
        Money.FromNaira(decimal.Parse(amount, CultureInfo.InvariantCulture));

    private static Wallet NewWallet() => Wallet.Create(Guid.NewGuid(), OwnerId, Currency.NGN);

    private static Wallet FundedWallet(string amount)
    {
        var wallet = NewWallet();
        wallet.Credit(Naira(amount));
        return wallet;
    }

    [Fact]
    public void New_wallet_starts_empty_in_its_currency()
    {
        var wallet = NewWallet();

        Assert.True(wallet.Balance.IsZero);
        Assert.Equal(Currency.NGN, wallet.Currency);
        Assert.False(wallet.IsSystem);
    }

    [Fact]
    public void Create_requires_a_wallet_id_and_a_user_id()
    {
        Assert.Throws<DomainException>(() => Wallet.Create(Guid.Empty, OwnerId, Currency.NGN));
        Assert.Throws<DomainException>(() => Wallet.Create(Guid.NewGuid(), Guid.Empty, Currency.NGN));
    }

    [Fact]
    public void Credit_increases_the_balance()
    {
        var wallet = FundedWallet("4000");

        wallet.Credit(Naira("2000"));

        Assert.Equal(Naira("6000"), wallet.Balance);
    }

    [Fact]
    public void Debit_decreases_the_balance()
    {
        var wallet = FundedWallet("10000");

        wallet.Debit(Naira("2000"));

        Assert.Equal(Naira("8000"), wallet.Balance);
    }

    [Fact]
    public void Debit_can_empty_the_wallet_exactly()
    {
        var wallet = FundedWallet("500");

        wallet.Debit(Naira("500"));

        Assert.True(wallet.Balance.IsZero);
    }

    [Fact]
    public void Debit_beyond_the_balance_throws_and_leaves_the_balance_unchanged()
    {
        var wallet = FundedWallet("100");

        Assert.Throws<InsufficientFundsException>(() => wallet.Debit(Naira("100.01")));

        Assert.Equal(Naira("100"), wallet.Balance);
    }

    [Fact]
    public void Credit_and_debit_reject_a_zero_amount()
    {
        var wallet = FundedWallet("100");

        Assert.Throws<DomainException>(() => wallet.Credit(Money.Zero(Currency.NGN)));
        Assert.Throws<DomainException>(() => wallet.Debit(Money.Zero(Currency.NGN)));
    }

    [Fact]
    public void Credit_and_debit_reject_a_different_currency()
    {
        var wallet = FundedWallet("100");
        var dollars = Money.FromKobo(100, Currency.FromCode("USD"));

        Assert.Throws<DomainException>(() => wallet.Credit(dollars));
        Assert.Throws<DomainException>(() => wallet.Debit(dollars));
        Assert.Equal(Naira("100"), wallet.Balance);
    }

    [Fact]
    public void System_wallet_is_pre_funded_and_has_no_user()
    {
        var wallet = Wallet.CreateSystem(Guid.NewGuid(), Naira("1000000"));

        Assert.True(wallet.IsSystem);
        Assert.Null(wallet.UserId);
        Assert.Equal(Naira("1000000"), wallet.Balance);
    }

    [Fact]
    public void IsOwnedBy_is_true_only_for_the_owner()
    {
        var wallet = NewWallet();

        Assert.True(wallet.IsOwnedBy(OwnerId));
        Assert.False(wallet.IsOwnedBy(Guid.NewGuid()));
        Assert.False(Wallet.CreateSystem(Guid.NewGuid(), Naira("1")).IsOwnedBy(OwnerId));
    }
}