using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Abstractions;
using PayFlow.Domain.Entities;

namespace PayFlow.Infrastructure.Persistence.Repositories;

public sealed class WalletRepository(PayFlowDbContext db) : IWalletRepository
{
    public async Task<Guid?> GetWalletIdByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Only the id is read, and nothing is tracked, so no stale copy of a wallet is ever kept.
        return await db.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => (Guid?)wallet.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <remarks>Must be called inside <see cref="UnitOfWork"/>: the locks last until the transaction ends.</remarks>
    public async Task<IReadOnlyList<Wallet>> GetByIdsForUpdateAsync(
        IReadOnlyCollection<Guid> walletIds,
        CancellationToken cancellationToken)
    {
        var ids = walletIds.Distinct().ToArray();

        // Step 1: lock the rows, always in ascending id order. Because every transfer locks in the
        // same order, two opposite transfers can never wait on each other forever (no deadlock).
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM wallets WHERE id = ANY({ids}) ORDER BY id FOR UPDATE",
            cancellationToken);

        // Step 2: we now hold the locks, so these are the latest committed values and nobody can change them.
        return await db.Wallets
            .Where(wallet => ids.Contains(wallet.Id))
            .OrderBy(wallet => wallet.Id)
            .ToListAsync(cancellationToken);
    }
}