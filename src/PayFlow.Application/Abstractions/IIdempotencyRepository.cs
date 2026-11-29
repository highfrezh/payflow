using PayFlow.Application.Idempotency;

namespace PayFlow.Application.Abstractions;

public interface IIdempotencyRepository
{
    /// <summary>Returns the saved record for this user and key, or null if there is none.</summary>
    Task<IdempotencyRecord?> GetAsync(Guid userId, string key, CancellationToken cancellationToken);

    /// <summary>
    /// Claims the key for the current transaction. Returns true if this caller now owns it,
    /// or false if another request already used it. If another transaction is claiming the same key at
    /// this moment, this call waits until that transaction finishes, so two requests can never both win.
    /// </summary>
    Task<bool> TryReserveAsync(IdempotencyRecord record, CancellationToken cancellationToken);

    /// <summary>Saves the outcome on a record this transaction reserved. Written together with the transfer.</summary>
    Task CompleteAsync(Guid userId, string key, Guid transferId, string responseBody, CancellationToken cancellationToken);
}