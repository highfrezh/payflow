using System.Globalization;
using PayFlow.Application.Common;
using PayFlow.Application.Tests.Fakes;
using PayFlow.Application.Transfers;
using PayFlow.Domain.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;
using Xunit;

namespace PayFlow.Application.Tests;

public class TransferFundsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);

    private readonly Guid _aliceUserId = Guid.NewGuid();
    private readonly Guid _bobUserId = Guid.NewGuid();
    private readonly InMemoryWalletRepository _wallets = new();
    private readonly InMemoryTransferRepository _transfers = new();
    private readonly InMemoryIdempotencyRepository _idempotency = new();
    private readonly TrackingUnitOfWork _unitOfWork = new();
    private readonly Wallet _alice;
    private readonly Wallet _bob;
    private readonly TransferFundsHandler _handler;

    public TransferFundsHandlerTests()
    {
        _alice = FundedWallet(_aliceUserId, "10000");
        _bob = FundedWallet(_bobUserId, "4000");
        _wallets.Add(_alice);
        _wallets.Add(_bob);

        _handler = new TransferFundsHandler(
            _wallets, _transfers, _idempotency, _unitOfWork, new TestIdGenerator(), new FixedTimeProvider(Now));
    }

    private static Money Naira(string amount) =>
        Money.FromNaira(decimal.Parse(amount, CultureInfo.InvariantCulture));

    private static Wallet FundedWallet(Guid userId, string amount)
    {
        var wallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
        wallet.Credit(Naira(amount));
        return wallet;
    }

    private static string NewKey() => Guid.NewGuid().ToString("N");

    private TransferFundsCommand Send(decimal amount, string currency = "NGN") =>
        new(_aliceUserId, _bob.Id, amount, currency, NewKey());

    [Fact]
    public async Task Sends_money_from_the_callers_wallet_to_the_recipient()
    {
        await _handler.HandleAsync(Send(2000m));

        Assert.Equal(Naira("8000"), _alice.Balance);
        Assert.Equal(Naira("6000"), _bob.Balance);
    }

    [Fact]
    public async Task Saves_the_transfer_and_commits_once()
    {
        var result = await _handler.HandleAsync(Send(2000m));

        Assert.Equal(1, _transfers.Saved.Count);
        Assert.Equal(_transfers.Saved[0].Id, result.TransferId);
        Assert.Equal(1, _unitOfWork.Committed);
        Assert.Equal(0, _unitOfWork.RolledBack);
    }

    [Fact]
    public async Task Returns_the_amount_the_new_balance_and_the_time()
    {
        var result = await _handler.HandleAsync(Send(2000m));

        Assert.Equal(2000m, result.Amount);
        Assert.Equal("NGN", result.Currency);
        Assert.Equal(8000m, result.SenderBalanceAfter);
        Assert.Equal(Now, result.CreatedAt);
        Assert.False(result.Replayed);
    }

    [Fact]
    public async Task Asks_to_lock_both_wallets_in_one_request()
    {
        await _handler.HandleAsync(Send(2000m));

        Assert.Equal(1, _wallets.LockRequests.Count);
        Assert.True(_wallets.LockRequests[0].Contains(_alice.Id));
        Assert.True(_wallets.LockRequests[0].Contains(_bob.Id));
    }

    [Fact]
    public async Task A_user_without_a_wallet_gets_not_found()
    {
        var stranger = new TransferFundsCommand(Guid.NewGuid(), _bob.Id, 100m, "NGN", NewKey());

        await Assert.ThrowsAsync<NotFoundException>(() => _handler.HandleAsync(stranger));

        Assert.Equal(0, _transfers.Saved.Count);
    }

    [Fact]
    public async Task An_unknown_recipient_gets_not_found_and_rolls_back()
    {
        var command = new TransferFundsCommand(_aliceUserId, Guid.NewGuid(), 100m, "NGN", NewKey());

        await Assert.ThrowsAsync<NotFoundException>(() => _handler.HandleAsync(command));

        Assert.Equal(Naira("10000"), _alice.Balance);
        Assert.Equal(1, _unitOfWork.RolledBack);
        Assert.Equal(0, _unitOfWork.Committed);
    }

    [Fact]
    public async Task Insufficient_funds_changes_nothing_and_rolls_back()
    {
        await Assert.ThrowsAsync<InsufficientFundsException>(() => _handler.HandleAsync(Send(10000.01m)));

        Assert.Equal(Naira("10000"), _alice.Balance);
        Assert.Equal(Naira("4000"), _bob.Balance);
        Assert.Equal(0, _transfers.Saved.Count);
        Assert.Equal(1, _unitOfWork.RolledBack);
        Assert.Equal(0, _unitOfWork.Committed);
    }

    [Fact]
    public async Task Rejects_any_currency_other_than_naira()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => _handler.HandleAsync(Send(10m, "USD")));
    }

    [Fact]
    public async Task Rejects_a_zero_amount()
    {
        await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(Send(0m)));

        Assert.Equal(Naira("10000"), _alice.Balance);
    }

    [Fact]
    public async Task Rejects_more_than_two_decimal_places()
    {
        await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(Send(10.005m)));
    }

    [Fact]
    public async Task Cannot_send_money_to_your_own_wallet()
    {
        var toSelf = new TransferFundsCommand(_aliceUserId, _alice.Id, 100m, "NGN", NewKey());

        await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(toSelf));

        Assert.Equal(Naira("10000"), _alice.Balance);
    }
}