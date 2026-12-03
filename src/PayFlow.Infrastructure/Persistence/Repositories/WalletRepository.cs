using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;
using PayFlow.Application.Wallets;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Infrastructure.Persistence.Repositories;

public sealed class WalletRepository(PayFlowDbContext db, PayFlowReadDbContext? readDb = null) : IWalletRepository
{
    public static readonly Guid SystemWalletNgnId = new("00000000-0000-0000-0000-000000000001");

    public async Task<Guid?> GetWalletIdByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Only the id is read, and nothing is tracked, so no stale copy of a wallet is ever kept.
        return await db.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => (Guid?)wallet.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await db.Wallets
            .AsNoTracking()
            .FirstOrDefaultAsync(wallet => wallet.UserId == userId, cancellationToken);
    }

    public async Task<Wallet?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await db.Wallets
            .AsNoTracking()
            .FirstOrDefaultAsync(wallet => wallet.Id == id, cancellationToken);
    }

    public async Task<Guid> GetOrCreateSystemWalletIdAsync(
        Money initialFunds,
        CancellationToken cancellationToken)
    {
        if (initialFunds.Currency != Currency.NGN)
        {
            throw new NotSupportedException("Only an NGN system funding wallet is supported.");
        }

        var existingId = await db.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.IsSystem && wallet.Currency == Currency.NGN)
            .Select(wallet => (Guid?)wallet.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingId.HasValue)
        {
            return existingId.Value;
        }

        // Atomic insert with ON CONFLICT DO NOTHING so simultaneous first deposits never collide,
        // and no Wallet entity is tracked before GetByIdsForUpdateAsync locks the row.
        Guid? noUser = null;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO wallets (id, user_id, currency, balance_kobo, is_system)
            VALUES ({SystemWalletNgnId}, {noUser}, {Currency.NGN.Code}, {initialFunds.Kobo}, {true})
            ON CONFLICT (id) DO NOTHING
            """,
            cancellationToken);

        return await db.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.IsSystem && wallet.Currency == Currency.NGN)
            .Select(wallet => wallet.Id)
            .FirstAsync(cancellationToken);
    }

    public async Task AddAsync(Wallet wallet, CancellationToken cancellationToken)
    {
        await db.Wallets.AddAsync(wallet, cancellationToken);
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

    public async Task<PagedResult<WalletStatementEntry>> GetStatementAsync(
        Guid walletId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        // Eligible read-only query: routed to the read replica when configured.
        var ledgerEntries = readDb?.LedgerEntries ?? db.LedgerEntries;
        var query = ledgerEntries
            .AsNoTracking()
            .Where(entry => entry.WalletId == walletId);

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        var rawEntries = await query
            .OrderByDescending(entry => entry.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rawEntries
            .Select(entry => new WalletStatementEntry(
                entry.Id,
                entry.TransferId,
                entry.Type.ToString(),
                entry.Amount.ToNaira(),
                entry.Amount.Currency.Code,
                entry.BalanceAfter.ToNaira(),
                entry.CreatedAt))
            .ToList();

        return new PagedResult<WalletStatementEntry>(items, page, pageSize, totalCount, totalPages);
    }
}
