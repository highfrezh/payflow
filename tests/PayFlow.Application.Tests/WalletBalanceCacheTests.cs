using PayFlow.Application.Tests.Fakes;
using PayFlow.Application.Transfers;
using PayFlow.Application.Wallets;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;
using Xunit;

namespace PayFlow.Application.Tests;

public class WalletBalanceCacheTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryWalletRepository _wallets = new();
    private readonly InMemoryTransferRepository _transfers = new();
    private readonly InMemoryIdempotencyRepository _idempotency = new();
    private readonly TrackingUnitOfWork _unitOfWork = new();
    private readonly TestIdGenerator _ids = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private readonly FakeWalletBalanceCache _cache = new();

    [Fact]
    public async Task GetWalletBalance_populates_cache_on_miss_and_returns_hit_on_repeat()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
        wallet.Credit(Money.FromNaira(2500m));
        _wallets.Add(wallet);

        var handler = new GetWalletBalanceHandler(_wallets, _cache);

        var first = await handler.HandleAsync(new GetWalletBalanceQuery(userId));
        var second = await handler.HandleAsync(new GetWalletBalanceQuery(userId));

        Assert.False(first.FromCache);
        Assert.True(second.FromCache);
        Assert.Equal(2500m, second.Balance);
        Assert.Equal(1, _cache.Misses);
        Assert.Equal(1, _cache.Hits);
    }

    [Fact]
    public async Task Transfer_invalidates_both_sender_and_recipient_caches_after_commit()
    {
        var aliceId = Guid.NewGuid();
        var bobId = Guid.NewGuid();
        var aliceWallet = Wallet.Create(Guid.NewGuid(), aliceId, Currency.NGN);
        aliceWallet.Credit(Money.FromNaira(5000m));
        var bobWallet = Wallet.Create(Guid.NewGuid(), bobId, Currency.NGN);
        _wallets.Add(aliceWallet);
        _wallets.Add(bobWallet);

        var balanceHandler = new GetWalletBalanceHandler(_wallets, _cache);
        await balanceHandler.HandleAsync(new GetWalletBalanceQuery(aliceId));
        await balanceHandler.HandleAsync(new GetWalletBalanceQuery(bobId));

        var transferHandler = new TransferFundsHandler(
            _wallets, _transfers, _idempotency, _unitOfWork, _ids, _clock, _cache);

        await transferHandler.HandleAsync(
            new TransferFundsCommand(aliceId, bobWallet.Id, 1500m, "NGN", "cache-tx-1"));

        Assert.Contains(aliceId, _cache.Invalidations);
        Assert.Contains(bobId, _cache.Invalidations);

        var aliceAfter = await balanceHandler.HandleAsync(new GetWalletBalanceQuery(aliceId));
        var bobAfter = await balanceHandler.HandleAsync(new GetWalletBalanceQuery(bobId));

        Assert.False(aliceAfter.FromCache);
        Assert.False(bobAfter.FromCache);
        Assert.Equal(3500m, aliceAfter.Balance);
        Assert.Equal(1500m, bobAfter.Balance);
    }

    [Fact]
    public async Task Deposit_invalidates_recipient_cache_after_commit()
    {
        var adminId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
        _wallets.Add(wallet);

        var balanceHandler = new GetWalletBalanceHandler(_wallets, _cache);
        var before = await balanceHandler.HandleAsync(new GetWalletBalanceQuery(userId));
        Assert.Equal(0m, before.Balance);

        var depositHandler = new DepositFundsHandler(
            _wallets, _transfers, _idempotency, _unitOfWork, _ids, _clock, _cache);

        await depositHandler.HandleAsync(
            new DepositFundsCommand(adminId, wallet.Id, 4000m, "NGN", "cache-dep-1"));

        Assert.Contains(userId, _cache.Invalidations);

        var after = await balanceHandler.HandleAsync(new GetWalletBalanceQuery(userId));
        Assert.False(after.FromCache);
        Assert.Equal(4000m, after.Balance);
    }
}
