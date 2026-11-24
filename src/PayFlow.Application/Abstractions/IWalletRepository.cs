using PayFlow.Domain.Entities;

namespace PayFlow.Application.Abstractions;

/// <summary>How the application finds wallets. Implemented in Infrastructure.</summary>
public interface IWalletRepository
{
    /// <summary>Returns the id of the user's wallet, or null if the user has none. Loads no wallet data.</summary>
    Task<Guid?> GetWalletIdByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the requested wallets and locks them until the current transaction ends.
    /// Implementations must lock in ascending id order, so two opposite transfers can never deadlock.
    /// Wallets that do not exist are simply missing from the result.
    /// </summary>
    Task<IReadOnlyList<Wallet>> GetByIdsForUpdateAsync(IReadOnlyCollection<Guid> walletIds, CancellationToken cancellationToken);
}