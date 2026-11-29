using System.Globalization;
using PayFlow.Application.Common;
using PayFlow.Application.Tests.Fakes;
using PayFlow.Application.Transfers;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;
using Xunit;

namespace PayFlow.Application.Tests;

public class TransferFundsIdempotencyTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);

    private readonly Guid _aliceUserId = Guid.NewGuid();
    private readonly Guid _bobUserId = Guid.NewGuid();
    private readonly InMemoryWalletRepository _wallets = new();
    private readonly InMemoryTransferRepository _transfers = new();
    private readonly InMemoryIdempotencyRepository _idempotency = new();
    private readonly Wallet _alice;
    private readonly Wallet _bob;
    private readonly TransferFundsHandler _handler;

    public TransferFundsIdempotencyTests()
    {
        _alice = FundedWallet(_aliceUserId, "10000");
        _bob = FundedWallet(_bobUserId, "4000");
        _wallets.Add(_alice);
        _wallets.Add(_bob);

        _handler = new TransferFundsHandler(
            _wallets, _transfers, _idempotency, new TrackingUnitOfWork(), new TestIdGenerator(), new FixedTimeProvider(Now));
    }

    private static Money Naira(string amount) =>
        Money.FromNaira(decimal.Parse(amount, CultureInfo.InvariantCulture));

    private static Wallet FundedWallet(Guid userId, string amount)
    {
        var wallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
        wallet.Credit(Naira(amount));
        return wallet;
    }

    private TransferFundsCommand AliceSends(decimal amount, string key) =>
        new(_aliceUserId, _bob.Id, amount, "NGN", key);

    [Fact]
    public async Task Retrying_with_the_same_key_returns_the_original_result()
    {
        var first = await _handler.HandleAsync(AliceSends(2000m, "key-1"));
        var second = await _handler.HandleAsync(AliceSends(2000m, "key-1"));

        Assert.False(first.Replayed);
        Assert.True(second.Replayed);
        Assert.Equal(first.TransferId, second.TransferId);
        Assert.Equal(first.Amount, second.Amount);
        Assert.Equal(first.SenderBalanceAfter, second.SenderBalanceAfter);
        Assert.Equal(first.CreatedAt, second.CreatedAt);
    }

    [Fact]
    public async Task Retrying_moves_money_only_once()
    {
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));

        Assert.Equal(Naira("8000"), _alice.Balance);
        Assert.Equal(Naira("6000"), _bob.Balance);
        Assert.Equal(1, _transfers.Saved.Count);
    }

    [Fact]
    public async Task A_replay_does_not_lock_or_touch_any_wallet()
    {
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));

        Assert.Equal(1, _wallets.LockRequests.Count); // only the first request locked wallets
    }

    [Fact]
    public async Task The_same_key_with_a_different_amount_is_a_conflict()
    {
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));

        await Assert.ThrowsAsync<IdempotencyKeyConflictException>(() => _handler.HandleAsync(AliceSends(3000m, "key-1")));

        Assert.Equal(Naira("8000"), _alice.Balance);
        Assert.Equal(1, _transfers.Saved.Count);
    }

    [Fact]
    public async Task The_same_key_with_a_different_recipient_is_a_conflict()
    {
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));
        var carol = FundedWallet(Guid.NewGuid(), "1");
        _wallets.Add(carol);

        var toCarol = new TransferFundsCommand(_aliceUserId, carol.Id, 2000m, "NGN", "key-1");

        await Assert.ThrowsAsync<IdempotencyKeyConflictException>(() => _handler.HandleAsync(toCarol));
    }

    [Fact]
    public async Task Different_users_can_use_the_same_key_text()
    {
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));

        var bobSends = new TransferFundsCommand(_bobUserId, _alice.Id, 500m, "NGN", "key-1");
        var result = await _handler.HandleAsync(bobSends);

        Assert.False(result.Replayed);
        Assert.Equal(2, _transfers.Saved.Count);
    }

    [Fact]
    public async Task Losing_a_race_for_the_same_key_returns_the_winners_result()
    {
        var first = await _handler.HandleAsync(AliceSends(2000m, "key-1"));

        // The duplicate looked BEFORE the first request committed, so it found nothing and went on to try to reserve.
        _idempotency.HideNextLookup = true;
        var duplicate = await _handler.HandleAsync(AliceSends(2000m, "key-1"));

        Assert.True(duplicate.Replayed);
        Assert.Equal(first.TransferId, duplicate.TransferId);
        Assert.Equal(Naira("8000"), _alice.Balance);
        Assert.Equal(1, _transfers.Saved.Count);
    }

    [Fact]
    public async Task Losing_a_race_with_a_different_request_is_a_conflict()
    {
        await _handler.HandleAsync(AliceSends(2000m, "key-1"));

        _idempotency.HideNextLookup = true;

        await Assert.ThrowsAsync<IdempotencyKeyConflictException>(() => _handler.HandleAsync(AliceSends(999m, "key-1")));
        Assert.Equal(Naira("8000"), _alice.Balance);
    }

    [Fact]
    public async Task A_missing_or_blank_key_is_rejected()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => _handler.HandleAsync(AliceSends(100m, "")));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _handler.HandleAsync(AliceSends(100m, "   ")));
        Assert.Equal(0, _transfers.Saved.Count);
    }

    [Fact]
    public async Task A_key_longer_than_100_characters_is_rejected()
    {
        var tooLong = new string('k', 101);

        await Assert.ThrowsAsync<InvalidRequestException>(() => _handler.HandleAsync(AliceSends(100m, tooLong)));
    }
}