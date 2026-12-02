using PayFlow.Application.Wallets;

namespace PayFlow.Application.Abstractions;

/// <summary>
/// Cache-aside store for wallet balance reads.
/// Never used as a source of truth for transfers or deposits.
/// </summary>
public interface IWalletBalanceCache
{
    Task<WalletBalanceResult?> GetAsync(Guid userId, CancellationToken cancellationToken);
    Task SetAsync(WalletBalanceResult balance, CancellationToken cancellationToken);
    Task InvalidateAsync(Guid userId, CancellationToken cancellationToken);
}
