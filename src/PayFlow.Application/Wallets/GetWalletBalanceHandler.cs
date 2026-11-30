using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;

namespace PayFlow.Application.Wallets;

public sealed record GetWalletBalanceQuery(Guid UserId);

public sealed record WalletBalanceResult(Guid WalletId, Guid UserId, string Currency, decimal Balance, long BalanceKobo);

public sealed class GetWalletBalanceHandler(IWalletRepository wallets)
{
    public async Task<WalletBalanceResult> HandleAsync(GetWalletBalanceQuery query, CancellationToken cancellationToken = default)
    {
        var wallet = await wallets.GetByUserIdAsync(query.UserId, cancellationToken)
            ?? throw new NotFoundException("You do not have a wallet.");

        return new WalletBalanceResult(
            wallet.Id,
            query.UserId,
            wallet.Currency.Code,
            wallet.Balance.ToNaira(),
            wallet.Balance.Kobo);
    }
}
