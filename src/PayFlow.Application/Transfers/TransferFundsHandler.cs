using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Application.Transfers;

/// <summary>The "send money" use case: coordinates the steps, while the business rules stay in the Domain.</summary>
public sealed class TransferFundsHandler(
    IWalletRepository wallets,
    ITransferRepository transfers,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
    TimeProvider clock)
{
    public async Task<TransferFundsResult> HandleAsync(
        TransferFundsCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(command.Currency, Currency.NGN.Code, StringComparison.Ordinal))
        {
            throw new InvalidRequestException("Only NGN is supported.");
        }

        var amount = Money.FromNaira(command.Amount);

        // The sender is whoever is logged in. The request never names a source wallet, so it cannot be forged.
        // We fetch only the id here (not the wallet), so we never keep a stale copy of the balance.
        var senderWalletId = await wallets.GetWalletIdByUserIdAsync(command.UserId, cancellationToken)
            ?? throw new NotFoundException("You do not have a wallet.");

        return await unitOfWork.ExecuteAsync(async ct =>
        {
            // One call for both wallets, so the repository can lock them together in a safe order.
            var locked = await wallets.GetByIdsForUpdateAsync(new[] { senderWalletId, command.DestinationWalletId }, ct);

            var source = locked.FirstOrDefault(wallet => wallet.Id == senderWalletId)
                ?? throw new NotFoundException("You do not have a wallet.");
            var destination = locked.FirstOrDefault(wallet => wallet.Id == command.DestinationWalletId)
                ?? throw new NotFoundException("Recipient wallet not found.");

            var transfer = Transfer.Execute(ids.NewId, source, destination, amount, TransferType.Transfer, clock.GetUtcNow());

            await transfers.AddAsync(transfer, ct);

            return new TransferFundsResult(
                transfer.Id,
                amount.ToNaira(),
                Currency.NGN.Code,
                source.Balance.ToNaira(),
                transfer.CreatedAt);
        }, cancellationToken);
    }
}