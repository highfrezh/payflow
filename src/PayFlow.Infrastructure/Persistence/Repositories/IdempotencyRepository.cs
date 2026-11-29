using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Idempotency;

namespace PayFlow.Infrastructure.Persistence.Repositories;

public sealed class IdempotencyRepository(PayFlowDbContext db) : IIdempotencyRepository
{
    public Task<IdempotencyRecord?> GetAsync(Guid userId, string key, CancellationToken cancellationToken)
    {
        return db.IdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(record => record.UserId == userId && record.Key == key, cancellationToken);
    }

    /// <remarks>Must be called inside <see cref="UnitOfWork"/>.</remarks>
    public async Task<bool> TryReserveAsync(IdempotencyRecord record, CancellationToken cancellationToken)
    {
        // Plain SQL on purpose: "ON CONFLICT DO NOTHING" is the safe way to say "insert unless it already exists".
        // If another transaction is inserting the same key right now, PostgreSQL makes this statement wait
        // until that transaction commits (we then insert nothing) or rolls back (we then insert normally).
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO idempotency_records (id, user_id, idempotency_key, request_hash, created_at)
            VALUES ({record.Id}, {record.UserId}, {record.Key}, {record.RequestHash}, {record.CreatedAt})
            ON CONFLICT (user_id, idempotency_key) DO NOTHING",
            cancellationToken);

        return inserted == 1;
    }

    public async Task CompleteAsync(Guid userId, string key, Guid transferId, string responseBody, CancellationToken cancellationToken)
    {
        // Loaded and changed in memory. It is written when the unit of work saves, right after the transfer row,
        // so the link to the transfer is valid.
        var record = await db.IdempotencyRecords
            .SingleAsync(r => r.UserId == userId && r.Key == key, cancellationToken);

        record.TransferId = transferId;
        record.ResponseBody = responseBody;
    }
}