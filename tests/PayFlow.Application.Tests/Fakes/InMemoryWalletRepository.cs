using PayFlow.Application.Abstractions;
using PayFlow.Domain.Entities;

namespace PayFlow.Application.Tests.Fakes;

internal sealed class InMemoryWalletRepository : IWalletRepository
{
    private readonly Dictionary<Guid, Wallet> _wallets = new();

    /// <summary>Every group of ids the handler asked to lock, so tests can check it asked for both at once.</summary>
    public List<IReadOnlyCollection<Guid>> LockRequests { get; } = new();

    public void Add(Wallet wallet) => _wallets[wallet.Id] = wallet;

    public Task<Guid?> GetWalletIdByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(_wallets.Values.FirstOrDefault(wallet => wallet.UserId == userId)?.Id);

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
}