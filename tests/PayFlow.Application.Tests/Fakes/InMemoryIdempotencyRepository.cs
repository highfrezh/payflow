using PayFlow.Application.Abstractions;
using PayFlow.Application.Idempotency;

namespace PayFlow.Application.Tests.Fakes;

internal sealed class InMemoryIdempotencyRepository : IIdempotencyRepository
{
    private readonly Dictionary<(Guid UserId, string Key), IdempotencyRecord> _records = new();

    /// <summary>
    /// When true, the next lookup pretends the key does not exist yet. This imitates a duplicate request that
    /// looked just BEFORE the first one committed, so tests can exercise the "lost the race" path.
    /// </summary>
    public bool HideNextLookup { get; set; }

    public Task<IdempotencyRecord?> GetAsync(Guid userId, string key, CancellationToken cancellationToken)
    {
        if (HideNextLookup)
        {
            HideNextLookup = false;
            return Task.FromResult<IdempotencyRecord?>(null);
        }

        return Task.FromResult<IdempotencyRecord?>(_records.TryGetValue((userId, key), out var record) ? record : null);
    }

    public Task<bool> TryReserveAsync(IdempotencyRecord record, CancellationToken cancellationToken)
    {
        if (_records.ContainsKey((record.UserId, record.Key)))
        {
            return Task.FromResult(false);
        }

        _records[(record.UserId, record.Key)] = record;
        return Task.FromResult(true);
    }

    public Task CompleteAsync(Guid userId, string key, Guid transferId, string responseBody, CancellationToken cancellationToken)
    {
        var record = _records[(userId, key)];
        record.TransferId = transferId;
        record.ResponseBody = responseBody;
        return Task.CompletedTask;
    }
}