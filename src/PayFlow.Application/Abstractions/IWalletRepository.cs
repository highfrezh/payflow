using PayFlow.Application.Common;
using PayFlow.Application.Wallets;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Application.Abstractions;

/// <summary>How the application finds wallets. Implemented in Infrastructure.</summary>
public interface IWalletRepository
{
    /// <summary>Returns the id of the user's wallet, or null if the user has none. Loads no wallet data.</summary>
    Task<Guid?> GetWalletIdByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Finds a wallet by user id, or null if not found.</summary>
    Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Finds a wallet by its id, or null if not found.</summary>
    Task<Wallet?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the id of the system funding wallet for <paramref name="currency"/>, creating it atomically if absent.
    /// Loads no tracked entity so callers must lock and load it via <see cref="GetByIdsForUpdateAsync"/>.
    /// </summary>
    Task<Guid> GetOrCreateSystemWalletIdAsync(Currency currency, Money initialFunds, CancellationToken cancellationToken);

    /// <summary>Adds a new wallet to the store.</summary>
    Task AddAsync(Wallet wallet, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the requested wallets and locks them until the current transaction ends.
    /// Implementations must lock in ascending id order, so two opposite transfers can never deadlock.
    /// Wallets that do not exist are simply missing from the result.
    /// </summary>
    Task<IReadOnlyList<Wallet>> GetByIdsForUpdateAsync(IReadOnlyCollection<Guid> walletIds, CancellationToken cancellationToken);

    /// <summary>Returns a paged list of ledger entries for the given wallet, ordered newest first.</summary>
    Task<PagedResult<WalletStatementEntry>> GetStatementAsync(Guid walletId, int page, int pageSize, CancellationToken cancellationToken);
}
