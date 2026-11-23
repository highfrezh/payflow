using System.Globalization;
using PayFlow.Domain.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;
using Xunit;

namespace PayFlow.Domain.Tests;

public class TransferTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);

    private static Money Naira(string amount) =>
        Money.FromNaira(decimal.Parse(amount, CultureInfo.InvariantCulture));

    private static Wallet UserWallet(string funds)
    {
        var wallet = Wallet.Create(Guid.NewGuid(), Guid.NewGuid(), Currency.NGN);
        if (funds != "0")
        {
            wallet.Credit(Naira(funds));
        }

        return wallet;
    }

    private static Wallet SystemWallet() => Wallet.CreateSystem(Guid.NewGuid(), Naira("1000000"));

    private static Transfer Send(Wallet from, Wallet to, string amount) =>
        Transfer.Execute(Guid.NewGuid, from, to, Naira(amount), TransferType.Transfer, Now);

    [Fact]
    public void Transfer_moves_money_between_wallets()
    {
        var alice = UserWallet("10000");
        var bob = UserWallet("4000");

        Send(alice, bob, "2000");

        Assert.Equal(Naira("8000"), alice.Balance);
        Assert.Equal(Naira("6000"), bob.Balance);
    }

    [Fact]
    public void Transfer_records_one_debit_and_one_credit_entry()
    {
        var alice = UserWallet("10000");
        var bob = UserWallet("4000");

        var transfer = Send(alice, bob, "2000");

        Assert.Equal(2, transfer.Entries.Count);

        var debit = transfer.Entries.Single(e => e.Type == LedgerEntryType.Debit);
        var credit = transfer.Entries.Single(e => e.Type == LedgerEntryType.Credit);

        Assert.Equal(alice.Id, debit.WalletId);
        Assert.Equal(bob.Id, credit.WalletId);
        Assert.Equal(Naira("2000"), debit.Amount);
        Assert.Equal(Naira("2000"), credit.Amount);
        Assert.Equal(Naira("8000"), debit.BalanceAfter);
        Assert.Equal(Naira("6000"), credit.BalanceAfter);
        Assert.Equal(transfer.Id, debit.TransferId);
        Assert.Equal(transfer.Id, credit.TransferId);
    }

    [Fact]
    public void Ledger_entries_of_a_transfer_net_to_zero()
    {
        var transfer = Send(UserWallet("10000"), UserWallet("4000"), "2000");

        long credits = transfer.Entries.Where(e => e.Type == LedgerEntryType.Credit).Sum(e => e.Amount.Kobo);
        long debits = transfer.Entries.Where(e => e.Type == LedgerEntryType.Debit).Sum(e => e.Amount.Kobo);

        Assert.Equal(0L, credits - debits);
    }

    [Fact]
    public void Transfer_records_its_details()
    {
        var alice = UserWallet("10000");
        var bob = UserWallet("4000");

        var transfer = Send(alice, bob, "2000");

        Assert.Equal(TransferType.Transfer, transfer.Type);
        Assert.Equal(alice.Id, transfer.SourceWalletId);
        Assert.Equal(bob.Id, transfer.DestinationWalletId);
        Assert.Equal(Naira("2000"), transfer.Amount);
        Assert.Equal(TransferStatus.Completed, transfer.Status);
        Assert.Equal(Now, transfer.CreatedAt);
    }

    [Fact]
    public void Insufficient_funds_changes_neither_wallet()
    {
        var alice = UserWallet("100");
        var bob = UserWallet("4000");

        Assert.Throws<InsufficientFundsException>(() => Send(alice, bob, "100.01"));

        Assert.Equal(Naira("100"), alice.Balance);
        Assert.Equal(Naira("4000"), bob.Balance);
    }

    [Fact]
    public void Credit_overflow_changes_neither_wallet()
    {
        var alice = UserWallet("100");
        var bob = UserWallet("0");
        bob.Credit(Money.FromKobo(long.MaxValue, Currency.NGN));

        Assert.Throws<DomainException>(() => Send(alice, bob, "0.01"));

        Assert.Equal(Naira("100"), alice.Balance);
        Assert.Equal(Money.FromKobo(long.MaxValue, Currency.NGN), bob.Balance);
    }

    [Fact]
    public void Cannot_transfer_to_the_same_wallet()
    {
        var alice = UserWallet("100");

        Assert.Throws<DomainException>(() => Send(alice, alice, "10"));
        Assert.Equal(Naira("100"), alice.Balance);
    }

    [Fact]
    public void Cannot_transfer_a_zero_amount()
    {
        Assert.Throws<DomainException>(() =>
            Transfer.Execute(Guid.NewGuid, UserWallet("100"), UserWallet("0"), Money.Zero(Currency.NGN), TransferType.Transfer, Now));
    }

    [Fact]
    public void Cannot_transfer_in_a_currency_the_wallets_do_not_use()
    {
        var dollars = Money.FromKobo(100, Currency.FromCode("USD"));

        Assert.Throws<DomainException>(() =>
            Transfer.Execute(Guid.NewGuid, UserWallet("100"), UserWallet("0"), dollars, TransferType.Transfer, Now));
    }

    [Fact]
    public void Deposit_moves_money_from_the_system_wallet_to_a_user_wallet()
    {
        var system = SystemWallet();
        var alice = UserWallet("0");

        var deposit = Transfer.Execute(Guid.NewGuid, system, alice, Naira("5000"), TransferType.Deposit, Now);

        Assert.Equal(Naira("5000"), alice.Balance);
        Assert.Equal(Naira("995000"), system.Balance);
        Assert.Equal(TransferType.Deposit, deposit.Type);
        Assert.Equal(2, deposit.Entries.Count);
    }

    [Fact]
    public void Deposit_must_come_from_the_system_wallet()
    {
        Assert.Throws<DomainException>(() =>
            Transfer.Execute(Guid.NewGuid, UserWallet("100"), UserWallet("0"), Naira("10"), TransferType.Deposit, Now));
    }

    [Fact]
    public void User_transfers_cannot_involve_the_system_wallet()
    {
        var system = SystemWallet();
        var alice = UserWallet("100");

        Assert.Throws<DomainException>(() => Send(system, alice, "10"));
        Assert.Throws<DomainException>(() => Send(alice, system, "10"));
        Assert.Equal(Naira("100"), alice.Balance);
    }
}