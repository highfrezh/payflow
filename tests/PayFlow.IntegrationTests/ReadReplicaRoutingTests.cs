using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;
using PayFlow.Infrastructure.Identity;
using PayFlow.Infrastructure.Persistence;
using PayFlow.Infrastructure.Persistence.Repositories;
using Xunit;

namespace PayFlow.IntegrationTests;

public sealed class ReadReplicaRoutingTests
{
    private const string DefaultServer = "Host=localhost;Port=5433;Username=payflow;Password=payflow_dev_password";

    [Fact]
    public async Task Statement_reads_route_to_replica_while_balance_reads_stay_on_primary()
    {
        var server = Environment.GetEnvironmentVariable("PAYFLOW_TEST_SERVER") ?? DefaultServer;
        var primaryConn = $"{server};Database=payflow_primary_{Guid.NewGuid():N}";
        var replicaConn = $"{server};Database=payflow_replica_{Guid.NewGuid():N}";

        await using var primaryDb = new PayFlowDbContext(
            new DbContextOptionsBuilder<PayFlowDbContext>().UseNpgsql(primaryConn).Options);
        await using var replicaDb = new PayFlowDbContext(
            new DbContextOptionsBuilder<PayFlowDbContext>().UseNpgsql(replicaConn).Options);

        try
        {
            await primaryDb.Database.MigrateAsync();
            await replicaDb.Database.MigrateAsync();

            var userId = Guid.NewGuid();
            var systemId = new Guid("00000000-0000-0000-0000-000000000001");

            // Seed identical user + system wallet + recipient wallet on both primary and replica.
            var user = CreateUser(userId);
            var primarySys = Wallet.CreateSystem(systemId, Money.FromNaira(1_000_000m));
            var primaryWallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
            var replicaSys = Wallet.CreateSystem(systemId, Money.FromNaira(1_000_000m));
            var replicaWallet = Wallet.Create(primaryWallet.Id, userId, Currency.NGN);

            var t1 = Transfer.Execute(Guid.NewGuid, primarySys, primaryWallet, Money.FromNaira(1000m), TransferType.Deposit, DateTimeOffset.UtcNow.AddMinutes(-5));
            var t1Copy = Transfer.Execute(Guid.NewGuid, replicaSys, replicaWallet, Money.FromNaira(1000m), TransferType.Deposit, t1.CreatedAt);

            // Simulate replication lag: primary has a 2nd deposit (total 3500), replica still only has t1 (total 1000).
            var t2 = Transfer.Execute(Guid.NewGuid, primarySys, primaryWallet, Money.FromNaira(2500m), TransferType.Deposit, DateTimeOffset.UtcNow);

            primaryDb.Users.Add(user);
            primaryDb.Wallets.AddRange(primarySys, primaryWallet);
            primaryDb.Transfers.AddRange(t1, t2);
            await primaryDb.SaveChangesAsync();

            replicaDb.Users.Add(CreateUser(userId, user.UserName!));
            replicaDb.Wallets.AddRange(replicaSys, replicaWallet);
            replicaDb.Transfers.Add(t1Copy);
            await replicaDb.SaveChangesAsync();

            await using var readReplicaContext = new PayFlowReadDbContext(
                new DbContextOptionsBuilder<PayFlowReadDbContext>()
                    .UseNpgsql(replicaConn)
                    .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
                    .Options);

            var repo = new WalletRepository(primaryDb, readReplicaContext);

            // Balance read MUST hit primary (returns 3500, never stale 1000 from replica).
            var loadedWallet = await repo.GetByUserIdAsync(userId, CancellationToken.None);
            Assert.NotNull(loadedWallet);
            Assert.Equal(Money.FromNaira(3500m), loadedWallet.Balance);

            // Paged history statement MUST route to read replica (sees 1 entry while lagged).
            var statement = await repo.GetStatementAsync(primaryWallet.Id, page: 1, pageSize: 10, CancellationToken.None);
            Assert.Equal(1, statement.TotalCount);
            Assert.Single(statement.Items);
            Assert.Equal(1000m, statement.Items[0].Amount);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await primaryDb.Database.EnsureDeletedAsync();
            await replicaDb.Database.EnsureDeletedAsync();
        }
    }

    private static ApplicationUser CreateUser(Guid id, string? existingName = null)
    {
        var name = existingName ?? $"user-{id:N}";
        return new ApplicationUser
        {
            Id = id,
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = $"{name}@example.test",
            NormalizedEmail = $"{name}@example.test".ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString(),
            ConcurrencyStamp = Guid.NewGuid().ToString()
        };
    }
}
