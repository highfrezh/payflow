using PayFlow.Application.Abstractions;
using PayFlow.Application.Wallets;

namespace PayFlow.Application.Tests.Fakes;

internal sealed class FakeWalletBalanceCache : IWalletBalanceCache
{
    private readonly Dictionary<Guid, WalletBalanceResult> _store = new();

    public int Hits { get; private set; }
    public int Misses { get; private set; }
    public List<Guid> Invalidations { get; } = new();

    public Task<WalletBalanceResult?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (_store.TryGetValue(userId, out var cached))
        {
            Hits++;
            return Task.FromResult<WalletBalanceResult?>(cached with { FromCache = true });
        }

        Misses++;
        return Task.FromResult<WalletBalanceResult?>(null);
    }

    public Task SetAsync(WalletBalanceResult balance, CancellationToken cancellationToken)
    {
        _store[balance.UserId] = balance with { FromCache = false };
        return Task.CompletedTask;
    }

    public Task InvalidateAsync(Guid userId, CancellationToken cancellationToken)
    {
        Invalidations.Add(userId);
        _store.Remove(userId);
        return Task.CompletedTask;
    }
}
