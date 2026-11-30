using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Application.Wallets;

public sealed record CreateWalletCommand(Guid UserId, string Currency = "NGN");

public sealed record WalletResult(Guid WalletId, Guid UserId, string Currency, decimal Balance, DateTimeOffset CreatedAt);

public sealed class CreateWalletHandler(
    IWalletRepository wallets,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
    TimeProvider clock)
{
    public async Task<WalletResult> HandleAsync(CreateWalletCommand command, CancellationToken cancellationToken = default)
    {
        var existingWalletId = await wallets.GetWalletIdByUserIdAsync(command.UserId, cancellationToken);
        if (existingWalletId is not null)
        {
            throw new ConflictException("You already have an existing wallet.");
        }

        var currency = Currency.FromCode(command.Currency);

        return await unitOfWork.ExecuteAsync(async ct =>
        {
            var walletId = ids.NewId();
            var wallet = Wallet.Create(walletId, command.UserId, currency);

            await wallets.AddAsync(wallet, ct);

            return new WalletResult(
                wallet.Id,
                command.UserId,
                currency.Code,
                wallet.Balance.ToNaira(),
                clock.GetUtcNow());
        }, cancellationToken);
    }
}
