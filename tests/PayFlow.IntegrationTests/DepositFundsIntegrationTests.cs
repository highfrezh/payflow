using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Transfers;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;
using PayFlow.Infrastructure;
using PayFlow.Infrastructure.Authentication;
using PayFlow.Infrastructure.Identity;
using PayFlow.Infrastructure.Persistence;
using PayFlow.Infrastructure.Persistence.Repositories;
using PayFlow.Infrastructure.Services;
using Xunit;

namespace PayFlow.IntegrationTests;

public sealed class DepositFundsIntegrationTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static Money Naira(decimal amount) => Money.FromNaira(amount);

    private async Task<Guid> SeedUserWalletAsync()
    {
        var userId = await fixture.CreateUserAsync();
        var wallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);

        await using var db = fixture.CreateContext();
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();

        return wallet.Id;
    }

    private async Task<DepositFundsResult> DepositAsync(
        Guid adminUserId,
        Guid destinationWalletId,
        decimal amount,
        string? key = null)
    {
        await using var db = fixture.CreateContext();

        var handler = new DepositFundsHandler(
            new WalletRepository(db),
            new TransferRepository(db),
            new IdempotencyRepository(db),
            new UnitOfWork(db),
            new GuidV7IdGenerator(),
            TimeProvider.System);

        var command = new DepositFundsCommand(
            adminUserId,
            destinationWalletId,
            amount,
            "NGN",
            key ?? Guid.NewGuid().ToString("N"));

        return await handler.HandleAsync(command);
    }

    private async Task AssertLedgerReconcilesAsync(Guid walletId, Money openingBalance)
    {
        await using var db = fixture.CreateContext();

        var balance = (await db.Wallets.AsNoTracking().SingleAsync(w => w.Id == walletId)).Balance.Kobo;
        var entries = await db.LedgerEntries.AsNoTracking().Where(e => e.WalletId == walletId).ToListAsync();
        var net = entries.Sum(e => e.Type == LedgerEntryType.Credit ? e.Amount.Kobo : -e.Amount.Kobo);

        Assert.Equal(openingBalance.Kobo + net, balance);
    }

    [Fact]
    public async Task Concurrent_deposits_never_lose_updates_and_reconcile_system_ledger()
    {
        var adminUserId = await fixture.CreateUserAsync();

        // Ensure a clean slate for system wallet if another test ran first in this fixture.
        var wallet1 = await SeedUserWalletAsync();
        var wallet2 = await SeedUserWalletAsync();
        var wallet3 = await SeedUserWalletAsync();
        var wallet4 = await SeedUserWalletAsync();
        var targets = new[] { wallet1, wallet2, wallet3, wallet4 };

        await using var beforeDb = fixture.CreateContext();
        var systemBefore = await beforeDb.Wallets
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.IsSystem && w.Currency == Currency.NGN);
        var systemBalanceBefore = systemBefore?.Balance ?? DepositFundsHandler.DefaultSystemReserve;

        const int depositCount = 20;
        const decimal amountEach = 1000m;

        var tasks = Enumerable.Range(0, depositCount)
            .Select(i => DepositAsync(adminUserId, targets[i % targets.Length], amountEach))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        Assert.Equal(depositCount, results.Length);
        Assert.All(results, r => Assert.False(r.Replayed));

        await using var afterDb = fixture.CreateContext();
        var systemWallet = await afterDb.Wallets
            .AsNoTracking()
            .SingleAsync(w => w.IsSystem && w.Currency == Currency.NGN);

        var totalDeposited = depositCount * amountEach;
        Assert.Equal(
            Money.FromKobo(systemBalanceBefore.Kobo - Naira(totalDeposited).Kobo, Currency.NGN),
            systemWallet.Balance);

        // System wallet's opening balance + all ledger credits - all ledger debits must equal its stored balance.
        await AssertLedgerReconcilesAsync(systemWallet.Id, DepositFundsHandler.DefaultSystemReserve);

        foreach (var targetId in targets)
        {
            var wallet = await afterDb.Wallets.AsNoTracking().SingleAsync(w => w.Id == targetId);
            Assert.Equal(Naira(5000m), wallet.Balance); // 5 deposits * 1000 each
            await AssertLedgerReconcilesAsync(targetId, Money.Zero(Currency.NGN));
        }
    }

    [Fact]
    public async Task Concurrent_deposits_with_same_idempotency_key_credit_once()
    {
        var adminUserId = await fixture.CreateUserAsync();
        var targetWalletId = await SeedUserWalletAsync();
        var sharedKey = $"dep-idemp-{Guid.NewGuid():N}";

        var tasks = Enumerable.Range(0, 10)
            .Select(_ => DepositAsync(adminUserId, targetWalletId, 2500m, sharedKey))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        var distinctTransferIds = results.Select(r => r.TransferId).Distinct().ToList();
        Assert.Single(distinctTransferIds);

        await using var db = fixture.CreateContext();
        var wallet = await db.Wallets.AsNoTracking().SingleAsync(w => w.Id == targetWalletId);
        Assert.Equal(Naira(2500m), wallet.Balance);
    }

    [Fact]
    public async Task AdminSeeder_creates_admin_role_and_user_idempotently()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(
            fixture.ConnectionString,
            new JwtOptions
            {
                Issuer = "PayFlow",
                Audience = "PayFlow.Api",
                SigningKey = "integration-test-signing-key-with-at-least-32-chars",
                AccessTokenMinutes = 30
            });

        await using var provider = services.BuildServiceProvider();

        var adminEmail = $"admin-{Guid.NewGuid():N}@payflow.test";
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Admin:Email"] = adminEmail,
                ["Admin:Password"] = "AdminPass123"
            })
            .Build();

        // Run concurrently across two simulated API replicas to verify advisory lock + idempotency
        await Task.WhenAll(
            DatabaseInitializer.InitializeAsync(provider, config, applyMigrations: true),
            DatabaseInitializer.InitializeAsync(provider, config, applyMigrations: true));

        using var scope = provider.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var authUser = await identity.ValidateCredentialsAsync(adminEmail, "AdminPass123", CancellationToken.None);

        Assert.NotNull(authUser);
        Assert.Contains(AdminSeeder.AdminRole, authUser.Roles);
    }
}
