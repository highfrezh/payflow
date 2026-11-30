using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;

namespace PayFlow.Application.Wallets;

public sealed record GetWalletHistoryQuery(Guid UserId, int Page = 1, int PageSize = 20);

public sealed class GetWalletHistoryHandler(IWalletRepository wallets)
{
    private const int MaxPageSize = 100;

    public async Task<PagedResult<WalletStatementEntry>> HandleAsync(
        GetWalletHistoryQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.Page < 1)
        {
            throw new InvalidRequestException("Page must be greater than or equal to 1.");
        }

        if (query.PageSize < 1 || query.PageSize > MaxPageSize)
        {
            throw new InvalidRequestException($"PageSize must be between 1 and {MaxPageSize}.");
        }

        var walletId = await wallets.GetWalletIdByUserIdAsync(query.UserId, cancellationToken)
            ?? throw new NotFoundException("You do not have a wallet.");

        return await wallets.GetStatementAsync(walletId, query.Page, query.PageSize, cancellationToken);
    }
}
