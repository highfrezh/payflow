using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Transfers;
using PayFlow.Domain.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;
using PayFlow.Infrastructure.Persistence;
using PayFlow.Infrastructure.Persistence.Repositories;
using PayFlow.Infrastructure.Services;
using Xunit;
using Xunit.Abstractions;

namespace PayFlow.IntegrationTests;

/// <summary>
/// Experiment E6: do many simultaneous requests ever overspend a wallet, deadlock, or move money twice?
/// Every scenario ends by checking the books, not just the balances.
/// </summary>
public sealed class TransferFundsStressTests(DatabaseFixture fixture, ITestOutputHelper output) : IClassFixture<DatabaseFixture>
{
    /// <summary>
    /// At most this many requests run at the same moment. PostgreSQL allows about 100 connections in total,
    /// and every waiting request holds one, so we stay well below that.
    /// </summary>
    private const int MaxInFlight = 24;

    private sealed record Outcome(TransferFundsResult? Result, Exception? Error);

    private static Money Naira(decimal amount) => Money.FromNaira(amount);

    // ---------- helpers ----------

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

    /// <summary>The books must agree with the balance: opening balance + credits - debits = current balance.</summary>
    private async Task AssertLedgerReconcilesAsync(Guid walletId, decimal openingNaira)
    {
        await using var db = fixture.CreateContext();

        var balance = (await db.Wallets.AsNoTracking().SingleAsync(w => w.Id == walletId)).Balance.Kobo;
        var entries = await db.LedgerEntries.AsNoTracking().Where(e => e.WalletId == walletId).ToListAsync();
        var net = entries.Sum(e => e.Type == LedgerEntryType.Credit ? e.Amount.Kobo : -e.Amount.Kobo);

        Assert.Equal(Naira(openingNaira).Kobo + net, balance);
    }

    /// <summary>Runs all the jobs as simultaneously as allowed and collects what each one ended with.</summary>
    private async Task<List<Outcome>> RunAsync(string name, IReadOnlyList<Func<Task<TransferFundsResult>>> jobs)
    {
        using var gate = new SemaphoreSlim(MaxInFlight);
        var stopwatch = Stopwatch.StartNew();

        var tasks = jobs.Select(async job =>
        {
            await gate.WaitAsync();
            try
            {
                return new Outcome(await job(), null);
            }
            catch (Exception exception)
            {
                return new Outcome(null, exception);
            }
            finally
            {
                gate.Release();
            }
        }).ToList();

        var outcomes = (await Task.WhenAll(tasks)).ToList();
        stopwatch.Stop();

        var perSecond = jobs.Count * 1000.0 / Math.Max(1, stopwatch.ElapsedMilliseconds);
        output.WriteLine($"[{name}] {jobs.Count} requests in {stopwatch.ElapsedMilliseconds} ms ({perSecond:F0} requests/s)");
        return outcomes;
    }

    // ---------- scenarios ----------

    [Fact]
    public async Task A_wallet_can_never_pay_out_more_than_it_holds()
    {
        var alice = await SeedWalletAsync(1000m); // enough for exactly ten payments of 100
        var bob = await SeedWalletAsync(0m);

        var jobs = Enumerable.Range(0, 100)
            .Select<int, Func<Task<TransferFundsResult>>>(_ => () => SendAsync(alice.UserId, bob.WalletId, 100m))
            .ToList();

        var outcomes = await RunAsync("overspend", jobs);

        Assert.Equal(10, outcomes.Count(o => o.Result is not null));
        Assert.Equal(90, outcomes.Count(o => o.Error is InsufficientFundsException));
        Assert.Equal(0, outcomes.Count(o => o.Error is not null and not InsufficientFundsException)); // no other failure, e.g. a deadlock

        Assert.Equal(Naira(0m), await BalanceOfAsync(alice.WalletId));
        Assert.Equal(Naira(1000m), await BalanceOfAsync(bob.WalletId));
        Assert.Equal(10, await TransferCountFromAsync(alice.WalletId));

        await AssertLedgerReconcilesAsync(alice.WalletId, 1000m);
        await AssertLedgerReconcilesAsync(bob.WalletId, 0m);
    }

    [Fact]
    public async Task Many_senders_paying_one_busy_recipient_lose_no_money()
    {
        var merchant = await SeedWalletAsync(0m);

        var senders = new List<(Guid UserId, Guid WalletId)>();
        for (var i = 0; i < 40; i++)
        {
            senders.Add(await SeedWalletAsync(100m));
        }

        var jobs = senders
            .Select<(Guid UserId, Guid WalletId), Func<Task<TransferFundsResult>>>(
                sender => () => SendAsync(sender.UserId, merchant.WalletId, 100m))
            .ToList();

        var outcomes = await RunAsync("busy recipient", jobs);

        Assert.Equal(40, outcomes.Count(o => o.Result is not null));
        Assert.Equal(0, outcomes.Count(o => o.Error is not null));

        Assert.Equal(Naira(4000m), await BalanceOfAsync(merchant.WalletId));
        await AssertLedgerReconcilesAsync(merchant.WalletId, 0m);

        foreach (var sender in senders)
        {
            Assert.Equal(Naira(0m), await BalanceOfAsync(sender.WalletId));
            await AssertLedgerReconcilesAsync(sender.WalletId, 100m);
        }
    }

    [Fact]
    public async Task A_ring_of_transfers_between_three_wallets_never_deadlocks()
    {
        var a = await SeedWalletAsync(1000m);
        var b = await SeedWalletAsync(1000m);
        var c = await SeedWalletAsync(1000m);

        var jobs = new List<Func<Task<TransferFundsResult>>>();
        for (var i = 0; i < 30; i++)
        {
            jobs.Add(() => SendAsync(a.UserId, b.WalletId, 10m)); // A to B
            jobs.Add(() => SendAsync(b.UserId, c.WalletId, 10m)); // B to C
            jobs.Add(() => SendAsync(c.UserId, a.WalletId, 10m)); // C to A, closing the circle
        }

        var outcomes = await RunAsync("ring", jobs);

        Assert.Equal(90, outcomes.Count(o => o.Result is not null));
        Assert.Equal(0, outcomes.Count(o => o.Error is not null));

        // Every wallet sent 300 and received 300.
        foreach (var wallet in new[] { a, b, c })
        {
            Assert.Equal(Naira(1000m), await BalanceOfAsync(wallet.WalletId));
            await AssertLedgerReconcilesAsync(wallet.WalletId, 1000m);
        }
    }

    [Fact]
    public async Task Repeated_requests_with_the_same_keys_move_money_once_per_key()
    {
        var alice = await SeedWalletAsync(10000m);
        var bob = await SeedWalletAsync(0m);

        // 10 different keys (each one asks for a slightly different amount), each sent 10 times at once.
        var jobs = new List<Func<Task<TransferFundsResult>>>();
        for (var key = 0; key < 10; key++)
        {
            var amount = 10m + key;
            var keyText = $"storm-{key}";

            for (var repeat = 0; repeat < 10; repeat++)
            {
                jobs.Add(() => SendAsync(alice.UserId, bob.WalletId, amount, keyText));
            }
        }

        var outcomes = await RunAsync("idempotency storm", jobs);

        Assert.Equal(0, outcomes.Count(o => o.Error is not null));
        Assert.Equal(10, outcomes.Count(o => o.Result is { Replayed: false })); // one real execution per key
        Assert.Equal(10, outcomes.Select(o => o.Result!.TransferId).Distinct().Count());

        // 10 + 11 + ... + 19 = 145
        Assert.Equal(Naira(9855m), await BalanceOfAsync(alice.WalletId));
        Assert.Equal(Naira(145m), await BalanceOfAsync(bob.WalletId));
        Assert.Equal(10, await TransferCountFromAsync(alice.WalletId));

        await AssertLedgerReconcilesAsync(alice.WalletId, 10000m);
        await AssertLedgerReconcilesAsync(bob.WalletId, 0m);
    }
}