using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Common;
using PayFlow.Application.Transfers;
using PayFlow.Domain.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;
using PayFlow.Infrastructure.Persistence;
using PayFlow.Infrastructure.Persistence.Repositories;
using PayFlow.Infrastructure.Services;
using Xunit;

namespace PayFlow.IntegrationTests;

public sealed class TransferFundsIntegrationTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static Money Naira(decimal amount) => Money.FromNaira(amount);

    /// <summary>Puts a wallet with the given balance straight into the database (test setup only).</summary>
    private async Task<(Guid UserId, Guid WalletId)> SeedWalletAsync(decimal funds)
    {
        var userId = await fixture.CreateUserAsync();
        var wallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
        if (funds > 0)
        {
            wallet.Credit(Naira(funds));
        }

        await using var db = fixture.CreateContext();
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();

        return (userId, wallet.Id);
    }

    private async Task FundAsync(Guid walletId, decimal amount)
    {
        await using var db = fixture.CreateContext();
        var wallet = await db.Wallets.SingleAsync(w => w.Id == walletId);
        wallet.Credit(Naira(amount));
        await db.SaveChangesAsync();
    }

    /// <summary>Runs one transfer exactly like a real request would: its own DbContext, its own transaction.</summary>
    private async Task<TransferFundsResult> SendAsync(Guid fromUserId, Guid toWalletId, decimal amount, string? key = null)
    {
        await using var db = fixture.CreateContext();

        var handler = new TransferFundsHandler(
            new WalletRepository(db),
            new TransferRepository(db),
            new IdempotencyRepository(db),
            new UnitOfWork(db),
            new GuidV7IdGenerator(),
            TimeProvider.System);

        var command = new TransferFundsCommand(fromUserId, toWalletId, amount, "NGN", key ?? Guid.NewGuid().ToString("N"));
        return await handler.HandleAsync(command);
    }

    private async Task<Money> BalanceOfAsync(Guid walletId)
    {
        await using var db = fixture.CreateContext();
        var wallet = await db.Wallets.AsNoTracking().SingleAsync(w => w.Id == walletId);
        return wallet.Balance;
    }

    private async Task<int> TransferCountFromAsync(Guid walletId)
    {
        await using var db = fixture.CreateContext();
        return await db.Transfers.CountAsync(t => t.SourceWalletId == walletId);
    }

    [Fact]
    public async Task A_transfer_is_saved_with_new_balances_and_two_ledger_entries()
    {
        var alice = await SeedWalletAsync(10000m);
        var bob = await SeedWalletAsync(4000m);

        var result = await SendAsync(alice.UserId, bob.WalletId, 2000m);

        Assert.Equal(Naira(8000m), await BalanceOfAsync(alice.WalletId));
        Assert.Equal(Naira(6000m), await BalanceOfAsync(bob.WalletId));

        await using var db = fixture.CreateContext();
        var entries = await db.LedgerEntries.AsNoTracking()
            .Where(entry => entry.TransferId == result.TransferId)
            .ToListAsync();

        Assert.Equal(2, entries.Count);

        long credits = entries.Where(e => e.Type == LedgerEntryType.Credit).Sum(e => e.Amount.Kobo);
        long debits = entries.Where(e => e.Type == LedgerEntryType.Debit).Sum(e => e.Amount.Kobo);
        Assert.Equal(0L, credits - debits);
    }

    [Fact]
    public async Task Insufficient_funds_leaves_the_database_unchanged()
    {
        var alice = await SeedWalletAsync(100m);
        var bob = await SeedWalletAsync(4000m);

        await Assert.ThrowsAsync<InsufficientFundsException>(() => SendAsync(alice.UserId, bob.WalletId, 100.01m));

        Assert.Equal(Naira(100m), await BalanceOfAsync(alice.WalletId));
        Assert.Equal(Naira(4000m), await BalanceOfAsync(bob.WalletId));
        Assert.Equal(0, await TransferCountFromAsync(alice.WalletId));
    }

    [Fact]
    public async Task Opposite_transfers_at_the_same_time_do_not_deadlock()
    {
        var alice = await SeedWalletAsync(10000m);
        var bob = await SeedWalletAsync(10000m);

        var transfers = new List<Task>();
        for (var i = 0; i < 20; i++)
        {
            transfers.Add(SendAsync(alice.UserId, bob.WalletId, 10m)); // Alice to Bob
            transfers.Add(SendAsync(bob.UserId, alice.WalletId, 5m));  // Bob to Alice, at the same time
        }

        await Task.WhenAll(transfers); // a deadlock would make PostgreSQL throw here

        // Alice: 10,000 - (20 x 10) + (20 x 5) = 9,900.  Bob: 10,000 + 200 - 100 = 10,100.
        Assert.Equal(Naira(9900m), await BalanceOfAsync(alice.WalletId));
        Assert.Equal(Naira(10100m), await BalanceOfAsync(bob.WalletId));
    }

    [Fact]
    public async Task Retrying_with_the_same_key_returns_the_saved_result_and_moves_money_once()
    {
        var alice = await SeedWalletAsync(10000m);
        var bob = await SeedWalletAsync(4000m);

        var first = await SendAsync(alice.UserId, bob.WalletId, 2000m, "retry-me");
        var second = await SendAsync(alice.UserId, bob.WalletId, 2000m, "retry-me");

        Assert.False(first.Replayed);
        Assert.True(second.Replayed);
        Assert.Equal(first.TransferId, second.TransferId);
        Assert.Equal(Naira(8000m), await BalanceOfAsync(alice.WalletId));
        Assert.Equal(1, await TransferCountFromAsync(alice.WalletId));
    }

    [Fact]
    public async Task Ten_identical_requests_at_the_same_time_move_money_exactly_once()
    {
        var alice = await SeedWalletAsync(10000m);
        var bob = await SeedWalletAsync(4000m);

        var requests = Enumerable.Range(0, 10)
            .Select(_ => SendAsync(alice.UserId, bob.WalletId, 2000m, "same-key"))
            .ToList();

        var results = await Task.WhenAll(requests);

        Assert.Equal(1, results.Select(r => r.TransferId).Distinct().Count()); // everyone got the same transfer
        Assert.Equal(1, results.Count(r => !r.Replayed));                      // exactly one did the real work
        Assert.Equal(Naira(8000m), await BalanceOfAsync(alice.WalletId));
        Assert.Equal(Naira(6000m), await BalanceOfAsync(bob.WalletId));
        Assert.Equal(1, await TransferCountFromAsync(alice.WalletId));
    }

    [Fact]
    public async Task The_same_key_with_a_different_request_is_refused()
    {
        var alice = await SeedWalletAsync(10000m);
        var bob = await SeedWalletAsync(4000m);

        await SendAsync(alice.UserId, bob.WalletId, 100m, "reused");

        await Assert.ThrowsAsync<IdempotencyKeyConflictException>(() => SendAsync(alice.UserId, bob.WalletId, 200m, "reused"));

        Assert.Equal(Naira(9900m), await BalanceOfAsync(alice.WalletId));
    }

    [Fact]
    public async Task A_failed_transfer_does_not_use_up_its_key()
    {
        var alice = await SeedWalletAsync(100m);
        var bob = await SeedWalletAsync(4000m);

        await Assert.ThrowsAsync<InsufficientFundsException>(() => SendAsync(alice.UserId, bob.WalletId, 200m, "second-chance"));

        await FundAsync(alice.WalletId, 500m);
        var retry = await SendAsync(alice.UserId, bob.WalletId, 200m, "second-chance");

        Assert.False(retry.Replayed); // it ran for real this time, because the failed attempt left no trace
        Assert.Equal(Naira(400m), await BalanceOfAsync(alice.WalletId));
    }
}