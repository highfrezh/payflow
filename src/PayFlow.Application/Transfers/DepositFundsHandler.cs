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

/// <summary>
/// Handles administrative simulated deposits by transferring funds from the system
/// reserve wallet to a user wallet, ensuring double-entry bookkeeping is preserved.
/// </summary>
public sealed class DepositFundsHandler(
    IWalletRepository wallets,
    ITransferRepository transfers,
    IIdempotencyRepository idempotency,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
    TimeProvider clock,
    IWalletBalanceCache? balanceCache = null)
{
    private const int MaxKeyLength = 100;
    public static readonly Money DefaultSystemReserve = Money.FromNaira(1_000_000_000m);

    public async Task<DepositFundsResult> HandleAsync(
        DepositFundsCommand command,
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

        // Fast path: replaying a previous identical request.
        var existing = await idempotency.GetAsync(command.AdminUserId, command.IdempotencyKey, cancellationToken);
        if (existing is not null)
        {
            return Replay(existing, requestHash);
        }

        // Resolve only the id (not a tracked entity) before entering the transaction so the system
        // wallet is never read stale before GetByIdsForUpdateAsync acquires its FOR UPDATE row lock.
        var systemWalletId = await wallets.GetOrCreateSystemWalletIdAsync(DefaultSystemReserve, cancellationToken);

        Guid? destinationUserId = null;

        var result = await unitOfWork.ExecuteAsync(async ct =>
        {
            var record = new IdempotencyRecord
            {
                Id = ids.NewId(),
                UserId = command.AdminUserId,
                Key = command.IdempotencyKey,
                RequestHash = requestHash,
                CreatedAt = clock.GetUtcNow()
            };

            if (!await idempotency.TryReserveAsync(record, ct))
            {
                var winner = await idempotency.GetAsync(command.AdminUserId, command.IdempotencyKey, ct)
                    ?? throw new InvalidOperationException("The idempotency record disappeared after a conflict.");
                return Replay(winner, requestHash);
            }

            var locked = await wallets.GetByIdsForUpdateAsync(new[] { systemWalletId, command.DestinationWalletId }, ct);

            var source = locked.FirstOrDefault(wallet => wallet.Id == systemWalletId)
                ?? throw new InvalidOperationException("System funding wallet not found.");
            var destination = locked.FirstOrDefault(wallet => wallet.Id == command.DestinationWalletId)
                ?? throw new NotFoundException("Destination wallet not found.");

            destinationUserId = destination.UserId;

            var transfer = Transfer.Execute(ids.NewId, source, destination, amount, TransferType.Deposit, clock.GetUtcNow());

            await transfers.AddAsync(transfer, ct);

            var depositResult = new DepositFundsResult(
                transfer.Id,
                destination.Id,
                amount.ToNaira(),
                Currency.NGN.Code,
                destination.Balance.ToNaira(),
                transfer.CreatedAt);

            await idempotency.CompleteAsync(command.AdminUserId, command.IdempotencyKey, transfer.Id, JsonSerializer.Serialize(depositResult), ct);

            return depositResult;
        }, cancellationToken);

        if (!result.Replayed && balanceCache is not null && destinationUserId.HasValue)
        {
            await balanceCache.InvalidateAsync(destinationUserId.Value, cancellationToken);
        }

        return result;
    }

    private static DepositFundsResult Replay(IdempotencyRecord record, string requestHash)
    {
        if (!string.Equals(record.RequestHash, requestHash, StringComparison.Ordinal))
        {
            throw new IdempotencyKeyConflictException("This Idempotency-Key was already used with a different request.");
        }

        var body = record.ResponseBody
            ?? throw new InvalidOperationException("A saved idempotency record has no response.");

        var saved = JsonSerializer.Deserialize<DepositFundsResult>(body)
            ?? throw new InvalidOperationException("A saved idempotency response could not be read.");

        return saved with { Replayed = true };
    }

    private static string ComputeRequestHash(Guid destinationWalletId, Money amount)
    {
        var payload = $"{destinationWalletId:N}|{amount.Kobo}|{amount.Currency.Code}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }
}
