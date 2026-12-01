using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;
using PayFlow.Application.Wallets;
using PayFlow.Domain.Entities;

namespace PayFlow.Application.Tests.Fakes;

internal sealed class InMemoryWalletRepository : IWalletRepository
{
    private readonly Dictionary<Guid, Wallet> _wallets = new();
    private readonly List<WalletStatementEntry> _entries = new();

    /// <summary>Every group of ids the handler asked to lock, so tests can check it asked for both at once.</summary>
    public List<IReadOnlyCollection<Guid>> LockRequests { get; } = new();

    public void Add(Wallet wallet) => _wallets[wallet.Id] = wallet;

    public void AddEntry(WalletStatementEntry entry) => _entries.Add(entry);

    public Task<Guid?> GetWalletIdByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(_wallets.Values.FirstOrDefault(wallet => wallet.UserId == userId)?.Id);

    public Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(_wallets.Values.FirstOrDefault(wallet => wallet.UserId == userId));

    public Task<Wallet?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_wallets.TryGetValue(id, out var wallet) ? wallet : null);

    public Task<Guid> GetOrCreateSystemWalletIdAsync(
        PayFlow.Domain.ValueObjects.Currency currency,
        PayFlow.Domain.ValueObjects.Money initialFunds,
        CancellationToken cancellationToken)
    {
        var existing = _wallets.Values.FirstOrDefault(w => w.IsSystem && w.Currency == currency);
        if (existing is not null)
        {
            return Task.FromResult(existing.Id);
        }

        var systemWallet = Wallet.CreateSystem(Guid.NewGuid(), initialFunds);
        _wallets[systemWallet.Id] = systemWallet;
        return Task.FromResult(systemWallet.Id);
    }

    public Task AddAsync(Wallet wallet, CancellationToken cancellationToken)
    {
        _wallets[wallet.Id] = wallet;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Wallet>> GetByIdsForUpdateAsync(IReadOnlyCollection<Guid> walletIds, CancellationToken cancellationToken)
    {
        LockRequests.Add(walletIds);

        IReadOnlyList<Wallet> found = walletIds
            .Distinct()
            .OrderBy(id => id)
            .Where(id => _wallets.ContainsKey(id))
            .Select(id => _wallets[id])
            .ToList();

        return Task.FromResult(found);
    }

    public Task<PagedResult<WalletStatementEntry>> GetStatementAsync(
        Guid walletId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var matching = _entries
            .OrderByDescending(e => e.CreatedAt)
            .ToList();

        var totalCount = matching.Count;
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = matching
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return Task.FromResult(new PagedResult<WalletStatementEntry>(items, page, pageSize, totalCount, totalPages));
    }
}
