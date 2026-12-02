using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Common;
using PayFlow.Application.Idempotency;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;

namespace PayFlow.Application.Transfers;

/// <summary>The "send money" use case: coordinates the steps, while the business rules stay in the Domain.</summary>
public sealed class TransferFundsHandler(
    IWalletRepository wallets,
    ITransferRepository transfers,
    IIdempotencyRepository idempotency,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
    TimeProvider clock,
    IWalletBalanceCache? balanceCache = null)
{
    private const int MaxKeyLength = 100;

    public async Task<TransferFundsResult> HandleAsync(
        TransferFundsCommand command,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.IdempotencyKey) || command.IdempotencyKey.Length > MaxKeyLength)
        {
            throw new InvalidRequestException($"Idempotency-Key is required and must be at most {MaxKeyLength} characters.");
        }

        if (!string.Equals(command.Currency, Currency.NGN.Code, StringComparison.Ordinal))
        {
            throw new InvalidRequestException("Only NGN is supported.");
        }

        var amount = Money.FromNaira(command.Amount);
        var requestHash = ComputeRequestHash(command.DestinationWalletId, amount);

        // Fast path: a retry of a request that already finished is answered without touching any wallet.
        var existing = await idempotency.GetAsync(command.UserId, command.IdempotencyKey, cancellationToken);
        if (existing is not null)
        {
            return Replay(existing, requestHash);
        }

        // The sender is whoever is logged in. The request never names a source wallet, so it cannot be forged.
        // We fetch only the id here (not the wallet), so we never keep a stale copy of the balance.
        var senderWalletId = await wallets.GetWalletIdByUserIdAsync(command.UserId, cancellationToken)
            ?? throw new NotFoundException("You do not have a wallet.");

        Guid? destinationUserId = null;

        var result = await unitOfWork.ExecuteAsync(async ct =>
        {
            // Claim the key FIRST. If an identical request is running at the same moment, this waits for it,
            // so only one of them can go on to move money.
            var record = new IdempotencyRecord
            {
                Id = ids.NewId(),
                UserId = command.UserId,
                Key = command.IdempotencyKey,
                RequestHash = requestHash,
                CreatedAt = clock.GetUtcNow()
            };

            if (!await idempotency.TryReserveAsync(record, ct))
            {
                // The other request finished first. Answer with its saved result.
                var winner = await idempotency.GetAsync(command.UserId, command.IdempotencyKey, ct)
                    ?? throw new InvalidOperationException("The idempotency record disappeared after a conflict.");
                return Replay(winner, requestHash);
            }

            var locked = await wallets.GetByIdsForUpdateAsync(new[] { senderWalletId, command.DestinationWalletId }, ct);

            var source = locked.FirstOrDefault(wallet => wallet.Id == senderWalletId)
                ?? throw new NotFoundException("You do not have a wallet.");
            var destination = locked.FirstOrDefault(wallet => wallet.Id == command.DestinationWalletId)
                ?? throw new NotFoundException("Recipient wallet not found.");

            destinationUserId = destination.UserId;

            var transfer = Transfer.Execute(ids.NewId, source, destination, amount, TransferType.Transfer, clock.GetUtcNow());

            await transfers.AddAsync(transfer, ct);

            var transferResult = new TransferFundsResult(
                transfer.Id,
                amount.ToNaira(),
                Currency.NGN.Code,
                source.Balance.ToNaira(),
                transfer.CreatedAt);

            // Saved in the same transaction as the transfer: both are committed together, or neither is.
            await idempotency.CompleteAsync(command.UserId, command.IdempotencyKey, transfer.Id, JsonSerializer.Serialize(transferResult), ct);

            return transferResult;
        }, cancellationToken);

        // Invalidate caches ONLY after commit so concurrent readers never re-cache pre-commit balances.
        if (!result.Replayed && balanceCache is not null)
        {
            await balanceCache.InvalidateAsync(command.UserId, cancellationToken);
            if (destinationUserId.HasValue)
            {
                await balanceCache.InvalidateAsync(destinationUserId.Value, cancellationToken);
            }
        }

        return result;
    }

    /// <summary>Same key and same request: return the saved answer. Same key but a different request: refuse.</summary>
    private static TransferFundsResult Replay(IdempotencyRecord record, string requestHash)
    {
        if (!string.Equals(record.RequestHash, requestHash, StringComparison.Ordinal))
        {
            throw new IdempotencyKeyConflictException("This Idempotency-Key was already used with a different request.");
        }

        var body = record.ResponseBody
            ?? throw new InvalidOperationException("A saved idempotency record has no response.");

        var saved = JsonSerializer.Deserialize<TransferFundsResult>(body)
            ?? throw new InvalidOperationException("A saved idempotency response could not be read.");

        return saved with { Replayed = true };
    }

    /// <summary>A fingerprint of what the request asks for (the key itself and the user are stored separately).</summary>
    private static string ComputeRequestHash(Guid destinationWalletId, Money amount)
    {
        var payload = $"{destinationWalletId:N}|{amount.Kobo}|{amount.Currency.Code}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }
}