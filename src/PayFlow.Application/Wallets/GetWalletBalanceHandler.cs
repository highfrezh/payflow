using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;

namespace PayFlow.Application.Wallets;

public sealed record GetWalletBalanceQuery(Guid UserId);

public sealed record WalletBalanceResult(
    Guid WalletId,
    Guid UserId,
    string Currency,
    decimal Balance,
    long BalanceKobo,
    bool FromCache = false);

public sealed class GetWalletBalanceHandler(
    IWalletRepository wallets,
    IWalletBalanceCache? balanceCache = null)
{
    public async Task<WalletBalanceResult> HandleAsync(GetWalletBalanceQuery query, CancellationToken cancellationToken = default)
    {
        if (balanceCache is not null)
        {
            var cached = await balanceCache.GetAsync(query.UserId, cancellationToken);
            if (cached is not null)
            {
                return cached with { FromCache = true };
            }
        }

        var wallet = await wallets.GetByUserIdAsync(query.UserId, cancellationToken)
            ?? throw new NotFoundException("You do not have a wallet.");

        var result = new WalletBalanceResult(
            wallet.Id,
            query.UserId,
            wallet.Currency.Code,
            wallet.Balance.ToNaira(),
            wallet.Balance.Kobo,
            FromCache: false);

        if (balanceCache is not null)
        {
            await balanceCache.SetAsync(result, cancellationToken);
        }

        return result;
    }
}
